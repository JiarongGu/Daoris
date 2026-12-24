using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

/// <summary>One session turns to another, and the person follows it from the conversation it began in: who was asked, what for, and what came of it.</summary>
public sealed class ExchangeTests
{
    readonly ViewService views;
    readonly Action<Message> fold;
    readonly Dictionary<string, (int Entries, int Turns)> said = [];
    long seq;

    public ExchangeTests()
    {
        (views, fold) = SnapshotTests.Watch();
        Talk("lead", "lead");
        Talk("there", "reader");
    }

    long Send(SessionFact fact) => Fold(fact.ToMessage());
    long Fold(Message message)
    {
        fold(message);
        return ++seq;
    }

    Entry Next(string id, string kind, string text)
    {
        var (entries, turns) = said.GetValueOrDefault(id);
        said[id] = (entries + 1, turns);
        return new(entries + 1, kind, text);
    }

    void Turn(string id)
    {
        var (entries, turns) = said[id];
        said[id] = (entries, turns + 1);
        Send(new TurnStarted(id, 1, turns + 1, entries));
        Send(new Became(id, SessionState.Working));
    }

    void Rest(string id)
    {
        Send(new TurnEnded(id, 1, said[id].Turns, null, "yielded"));
        Send(new Became(id, SessionState.WaitingOnPerson));
    }

    void Begin(string id)
    {
        Send(new Entered(id, Next(id, Entry.Instructions, "")));
        Send(new Entered(id, Next(id, Entry.Brief, id)));
        Send(new RunOpened(id, 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Turn(id);
    }

    // A conversation of the person's own, at work.
    void Talk(string id, string role)
    {
        Send(new Requested(id, role, new("lake"), "/desk/" + id, id, null) { From = RuntimeProtocol.Person, Own = true });
        Begin(id);
    }

    ActId Asks(string by, string name, object question)
    {
        var act = new ActId(1, said[by].Turns, name);
        Send(new ActIntended(by, act, ActClass.Door, Session.Ask, JsonSerializer.Serialize(question), Catch.Decided));
        return act;
    }

    // Asked of a role or a session that is there. It is the seq of the message that carries it, for whoever takes it.
    (long Question, long Carried) Ask(string by, string name, object question)
    {
        var act = Asks(by, name, question);
        var id = seq + 1;
        Send(new ActEnded(by, act, ActEnd.Done, Next(by, Entry.ActResult, "sent"), Question: id));
        return (id, Send(new QuestionSent(by, id, $"question/{id}")) + 1);
    }

    string Take(string id, long carried, string text)
    {
        var entry = Next(id, Entry.Question, text);
        Send(new Entered(id, entry, Work: new(carried, null)));
        Turn(id);
        return $"session/{id}/entry/{entry.N}";
    }

    string Answer(string by, long question, string text, string end = RuntimeProtocol.WorkAnswer)
    {
        var entry = Next(by, Entry.Answer, $"Answer to {question}\n{text}");
        Send(new Answered(by, question, end, entry));
        return $"session/{by}/entry/{entry.N}";
    }

    // Asked where nobody of the role was free, so someone is started for it.
    ActId Start(string by, string name, string id, string role, string text)
    {
        var act = Asks(by, name, new { role, text });
        Send(new Requested(id, role, new("lake"), "/desk/" + by, text, null, new(by, act)) { Colleague = true, Companion = "moss" });
        Begin(id);
        return act;
    }

    void Say(string id, string text) => Send(new Entered(id, Next(id, Entry.Said, text)));

    Dictionary<string, Row> Open(string id) => views.Open(new($"session/{id}")).Rows.ToDictionary(r => r.Id);
    static Row[] Turned(Dictionary<string, Row> rows) => rows.TryGetValue("exchanges", out var all) ? [.. all.Children.Select(id => rows[id])] : [];

    [Fact]
    public void An_enclosed_file_belongs_to_the_question_and_a_file_alone_can_answer_it()
    {
        var (question, carried) = Ask("lead", "map", new { role = "reader", text = "Mark the landing.", materials = new[] { "lake.jpg" } });
        KeptFile map = new("lake.jpg", "attachments/a/lake.jpg", 28), marked = new("lake.jpg", "results/4/1/lake.jpg", 32);
        var words = $"Mark the landing.\n\n[Material lake.jpg, version 1]\nOpen the file at {map.Place}\n[End of material lake.jpg]";
        Send(new Entered("there", Next("there", Entry.Question, words) with { Files = [map] }, Work: new(carried, null)));
        var taken = Assert.Single(Turned(Open("there")));
        Assert.Equal("Mark the landing.", taken.Text);
        Assert.Equal(new Enclosure(map.Name, map.Path, 1), Assert.Single(taken.Exchange!.Sent!));
        var there = Open("there")["session/there"];
        Assert.Equal((taken.Text, taken.Text), (there.Latest, Assert.Single(there.Queue!).Text));
        var answer = Next("lead", Entry.Answer, $"Answer to {question}\n") with { Files = [marked] };
        Send(new Answered("lead", question, RuntimeProtocol.WorkAnswer, answer));
        var back = Assert.Single(Turned(Open("lead")));
        Assert.Equal("views.exchange.answered", back.Detail?.Key);
        Assert.Equal(new Enclosure(marked.Name, marked.Path), Assert.Single(back.Exchange!.Returned!));
    }

    [Fact]
    public void The_asker_and_the_one_who_took_its_question_each_show_the_other_and_the_lines_it_passed_through()
    {
        var (question, carried) = Ask("lead", "q", new { role = "reader", text = "几点涨潮？" });
        var open = Assert.Single(Turned(Open("lead")));
        Assert.Equal(("几点涨潮？", "views.exchange.open", Signal.Rest, SessionSection.Active, null, "reader"),
            (open.Text, open.Detail?.Key, open.Signal, open.Section, open.Exchange!.To, open.Exchange.Role));
        Assert.Equal("session/lead/act/1/1/q", open.Exchange.Line);
        Assert.Empty(Turned(Open("there")));

        var heard = Take("there", carried, "几点涨潮？");
        var lead = Open("lead");
        var taken = Assert.Single(Turned(lead));
        Assert.Equal(("session/there", heard, "views.state.Working", Signal.Live), (taken.Exchange!.To, taken.Exchange.Entry, taken.Detail?.Key, taken.Signal));
        // Whoever was asked finds out who it is for, and only that of the other's.
        Ask("lead", "other", new { role = "guide", text = "哪一岸？" });
        var there = Open("there");
        Assert.Equal((taken.Id, "session/lead"), (Assert.Single(Turned(there)).Id, there[taken.Id].Exchange!.By));

        Say("there", "五点四十。");
        var before = Open("lead")[taken.Id].Version;
        Assert.DoesNotContain(views.Paint()?.Upsert ?? [], r => r.Id == taken.Id);
        var reply = Answer("lead", question, "五点四十。\n带上靴子。");
        Rest("there");
        var back = Open("lead")[taken.Id];
        Assert.Equal(("五点四十。\n带上靴子。", "views.exchange.answered", Signal.Ok, SessionSection.Earlier, reply), (back.Latest, back.Detail?.Key, back.Signal, back.Section, back.Exchange!.Reply));
        Assert.True(back.Version > before);
        Assert.NotNull(back.Ended);
        var asker = Open("lead")["session/lead"];
        Assert.Equal((back.Latest, back.Latest), (asker.Latest, Assert.Single(asker.Queue!).Text));
        // What the other goes on to do is no longer about it.
        Turn("there");
        Assert.Equal(back, Open("lead")[taken.Id]);
    }

    [Fact]
    public void What_a_colleague_asks_in_turn_and_what_it_is_asked_again_stand_under_the_question_that_brought_it()
    {
        var act = Start("lead", "q", "moss", "guide", "去哪一岸？");
        // It asks back, and it asks somebody else.
        var (which, back) = Ask("moss", "b", new { session = "session:lead", text = "几个人？" });
        var (tide, carried) = Ask("moss", "t", new { role = "reader", text = "几点涨潮？" });
        var rows = Turned(Open("lead"));
        Assert.Equal(["exchange/moss", $"exchange/{which}", $"exchange/{tide}"], rows.Select(r => r.Id));
        Assert.Equal([$"exchange/{which}", $"exchange/{tide}"], rows[0].Children);
        Assert.All(rows[1..], r => Assert.Equal("exchange/moss", r.Exchange!.In));
        Assert.Equal(("session/lead/act/1/1/q", "session/moss/entry/2", "moss"), (rows[0].Exchange!.Line, rows[0].Exchange!.Entry, rows[0].Exchange!.Companion));
        Assert.Equal(("session/lead", null, "views.exchange.busy"), (rows[1].Exchange!.To, rows[1].Exchange!.Entry, rows[1].Detail?.Key));
        Take("lead", back, "几个人？");
        Assert.Equal("views.state.Working", Open("lead")[$"exchange/{which}"].Detail?.Key);

        // The one that was asked for it needs the person, so everything above it says so, and so does the conversation in the list.
        Take("there", carried, "几点涨潮？");
        views.Card("there", true);
        var held = Open("lead");
        Assert.Equal((Signal.You, SessionSection.NeedsYou), (held["exchange/moss"].Signal, held["exchange/moss"].Section));
        views.Card("there", false);
        views.Card("moss", true);
        held = Open("lead");
        Assert.Equal((SessionSection.NeedsYou, "views.now.permission"), (held["session/lead"].Section, held["session/lead"].Detail?.Key));
        views.Card("moss", false);
        Assert.Equal(SessionSection.Active, Open("lead")["session/lead"].Section);

        Answer("moss", which, "四个人。");
        Answer("moss", tide, "五点四十。");
        Send(new Closed("moss", "北岸。"));
        Send(new ActEnded("lead", act, ActEnd.Done, Next("lead", Entry.Answer, "Answer to moss\n北岸。")));
        // Asked again, it goes on under the first.
        var (again, _) = Ask("lead", "a", new { session = "moss", text = "北岸哪里？" });
        held = Open("lead");
        Assert.Equal(("北岸。", "views.exchange.answered"), (held["exchange/moss"].Latest, held["exchange/moss"].Detail?.Key));
        Assert.Equal(("exchange/moss", null), (held[$"exchange/{again}"].Exchange!.After, held[$"exchange/{again}"].Exchange!.In));
        Assert.Equal($"exchange/{again}", held["exchange/moss"].Children[^1]);
    }

    [Fact]
    public void Following_a_finished_contact_keeps_the_new_recipient_but_groups_the_question_with_the_original()
    {
        var first = Start("lead", "a", "guide", "guide", "Which room?");
        Say("guide", "West.");
        Send(new Closed("guide", "West."));
        Send(new ActEnded("lead", first, ActEnd.Done, Next("lead", Entry.Answer, "Answer to guide\nWest.")));
        var more = Asks("lead", "b", new { session = "guide", text = "Until when?" });
        Send(new Requested("again", "guide", new("lake"), "/desk/lead", "Until when?", null, new("lead", more))
            { Colleague = true, Companion = "moss", Origin = new("guide", 3) });
        Send(new Branched("again", [new(2, 2, default), new(3, 3, default)]));
        Send(new Entered("again", new(4, Entry.Message, "Until when?", From: "session:lead")));
        Start("lead", "c", "fresh", "guide", "What do you think?");
        var rows = Open("lead");
        Assert.Equal(["exchange/again"], rows["exchange/guide"].Children);
        var follow = rows["exchange/again"].Exchange!;
        Assert.Equal(("session/again", "exchange/guide", "session/again/entry/4"), (follow.To, follow.After, follow.Entry));
        Assert.Null(rows["exchange/fresh"].Exchange!.After);
        // The parent supplied its own conversation folder. Its numeric directory is not a project.
        Assert.Null(rows["session/again"].Groups?.Repository);
    }

    [Fact]
    public void A_task_tells_what_its_agent_asked_and_leads_to_what_came_of_it()
    {
        Fold(TaskFacts.Open());
        Fold(new("task.staffing@1", "a") { Re = 7 });
        Send(new Requested("writer", "writer", new("lake"), "/desk/a", "composed", null) { Task = "a", Lease = "room" });
        Fold(new("task.claimed@1", "a") { Body = "writer" });
        Begin("writer");
        var (question, carried) = Ask("writer", "q", new { role = "reader", text = "几点涨潮？" });
        Take("there", carried, "几点涨潮？");
        Start("writer", "c", "moss", "guide", "去哪一岸？");
        var rows = views.Open(new("task/a")).Rows.ToDictionary(r => r.Id);
        Assert.Equal([("几点涨潮？", $"exchange/{question}"), ("去哪一岸？", "exchange/moss")],
            rows["place/task/a"].Children.Select(id => rows[id]).Where(r => r.Words.Key == "views.story.consulted").Select(r => (r.Text, r.Step!.Target)));
        Assert.Equal([$"exchange/{question}", "exchange/moss"], Turned(rows).Select(r => r.Id));
        // A conversation that only shows the task's name has none of it.
        Assert.Empty(Turned(Open("lead")));
    }

    [Theory]
    [InlineData(Kinds.TimedOut, "late", null)]
    [InlineData(Kinds.Interrupted, "gone", null)]
    [InlineData(Kinds.Refused, "failed", "no room")]
    [InlineData(RuntimeProtocol.WorkAnswer, "silent", null)]
    public void A_question_that_brought_no_answer_says_why_and_not_the_words_meant_for_the_agent(string end, string key, string? why)
    {
        var (question, carried) = Ask("lead", "q", new { role = "reader", text = "几点涨潮？" });
        if (key is "silent" or "gone") Take("there", carried, "几点涨潮？");
        Answer("lead", question, why ?? "Go on with what you know.", end);
        var row = Assert.Single(Turned(Open("lead")));
        Assert.Equal(($"views.exchange.{key}", why, Signal.Fail, SessionSection.Earlier), (row.Detail?.Key, row.Latest, row.Signal, row.Section));
        var asker = Open("lead")["session/lead"];
        Assert.Equal((null, ""), (asker.Latest, Assert.Single(asker.Queue!).Text));
    }

    [Fact]
    public void A_question_given_back_waits_for_the_next_to_take_it_and_one_whose_asker_is_gone_waits_for_nobody()
    {
        Talk("next", "reader");
        var (_, carried) = Ask("lead", "q", new { role = "reader", text = "几点涨潮？" });
        Take("there", carried, "几点涨潮？");
        Send(new Became("there", SessionState.Stopped));
        var row = Assert.Single(Turned(Open("lead")));
        Assert.Equal((null, null, "views.exchange.open"), (row.Exchange!.To, row.Exchange.Entry, row.Detail?.Key));
        Assert.Empty(Turned(Open("there")));
        Take("next", carried, "几点涨潮？");
        Assert.Equal("session/next", Assert.Single(Turned(Open("lead"))).Exchange!.To);
        Send(new Closed("lead", Failed: "gone"));
        row = Assert.Single(Turned(Open("lead")));
        Assert.Equal(("views.exchange.dropped", Signal.Rest), (row.Detail?.Key, row.Signal));
    }
}
