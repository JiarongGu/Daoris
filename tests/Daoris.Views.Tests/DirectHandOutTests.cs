using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Work;
using Xunit;
using static Daoris.Runtime.SessionFact;
using static Daoris.Views.Tests.TaskFacts;

namespace Daoris.Views.Tests;

/// <summary>A conversation as the person reads it once work has gone out from it: it stays the one entry, and everything handed out is reached there.</summary>
public sealed class DirectHandOutTests
{
    const string Talk = "session/talk";

    static Message Given(string id, string author = "session:talk", string? parent = null)
    {
        var opened = Open(id, parent, repository: "", brief: "几点到、在哪一岸？", title: id);
        var body = JsonNode.Parse(opened.Body)!.AsObject();
        if (parent is null) body["conversation"] = "talk";
        return opened with { Body = body.ToJsonString(), Attrs = Attrs.None.With("author", author) };
    }

    static void Send(Action<Message> fold, params SessionFact[] facts) { foreach (var fact in facts) fold(fact.ToMessage()); }

    // The person and the agent have each said something, and it is the person's turn.
    static (ViewService Views, Action<Message> Fold) Talking()
    {
        var watch = SnapshotTests.Watch();
        Send(watch.Fold, new Requested("talk", "writer", new("lake"), "/desk/talk", "周日去看水鸟。", null) { From = RuntimeProtocol.Person, Own = true },
            new Entered("talk", new(1, Entry.Brief, "周日去看水鸟。")), new RunOpened("talk", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new TurnStarted("talk", 1, 1, 1), new Became("talk", SessionState.Working), new Entered("talk", new(2, Entry.Said, "好，先定时间。")),
            new TurnEnded("talk", 1, 1, null, "yielded"), new Became("talk", SessionState.WaitingOnPerson));
        return watch;
    }

    static void Start(Action<Message> fold, string session, string task)
    {
        fold(new("task.staffing@1", task) { Re = 7 });
        Send(fold, new Requested(session, "guide", new(), "/room", "composed", null) { Task = task, Lease = "room" });
        fold(new("task.claimed@1", task) { Body = session });
        Send(fold, new Became(session, SessionState.Working));
    }

    static void Back(Action<Message> fold, string session, string task)
    {
        fold(Checking(7, id: task, text: "五点四十，北岸。") with { Body = session });
        fold(new("task.returning@1", task) { Body = "done" });
        fold(new("task.returned@1", task));
    }

    static IReadOnlyDictionary<string, Row> Rows(ViewService views, string place = "home") => views.Open(new(place)).Rows.ToDictionary(r => r.Id);
    static string? Split(ViewService views, string row = Talk) => views.Unavailable(new(row, 1, "split", null, "op"));

    [Fact]
    public void A_conversation_stays_one_entry_holds_what_it_handed_out_and_comes_forward_when_that_needs_the_person()
    {
        var (views, fold) = Talking();
        Assert.Equal(("views.state.Replied", true), (Rows(views)[Talk].Detail?.Key, Rows(views)[Talk].Acts.Contains("split")));
        fold(Given("one"));
        fold(Given("two", RuntimeProtocol.Person));
        Start(fold, "42", "one");
        fold(Given("under", "session:42", "one"));
        Start(fold, "43", "under");

        // From another place its parts are only names. With the conversation open they are whole, down to the last.
        Assert.Null(Rows(views, "settings")["task/under"].Task);
        var open = Rows(views, Talk);
        Assert.All(["task/one", "task/two", "task/under"], id => Assert.NotNull(open[id].Task));
        var home = Rows(views);
        var talk = home[Talk];
        Assert.Equal(["task/one", "task/two"], talk.Children);
        Assert.Equal(["session/42", "session/43"], talk.Sessions);
        Assert.Equal(("views.state.WaitingOnTeam", SessionSection.Active), (talk.Detail?.Key, talk.Section));
        Assert.Superset(new HashSet<string> { "send", "split" }, talk.Acts.ToHashSet());
        Assert.Equal([Talk], home["sessions"].Children);
        Assert.Equal((Talk, Talk, null), (home["task/one"].Answers, home["task/one"].Task!.Answers, home["task/one"].Voice));
        Assert.Equal((Voice.Person, "task/one"), (home["task/two"].Voice, home["task/under"].Answers));

        // Whoever asks, however far down, the conversation it all came from says so.
        Send(fold, new Entered("43", new(1, Entry.Said, "哪一岸？")), new Became("43", SessionState.WaitingOnPerson));
        home = Rows(views);
        Assert.Equal((SessionSection.NeedsYou, Signal.You, "views.now.asks"), (home[Talk].Section, home[Talk].Signal, home[Talk].Detail?.Key));
        Assert.Null(home[Talk].Question);
        Assert.Equal(["session/43"], home["attention"].Children);

        Send(fold, new Became("43", SessionState.Working));
        Back(fold, "43", "under");
        Back(fold, "42", "one");
        Assert.Equal("views.state.WaitingOnTeam", Rows(views)[Talk].Detail?.Key);
        Start(fold, "44", "two");
        Back(fold, "44", "two");
        home = Rows(views);
        // What came back stays there to be read.
        Assert.Equal(("views.state.Replied", 2), (home[Talk].Detail?.Key, home[Talk].Children.Count));
    }

    [Fact]
    public void A_file_taken_back_in_the_conversation_is_gone_from_the_part_it_was_handed_to()
    {
        KeptFile sheet = new("tide.xlsx", "attachments/1/tide.xlsx", 9), newer = new("tide.xlsx", "attachments/2/tide.xlsx", 9);
        var (views, fold) = Talking();
        Send(fold, new Entered("talk", new(3, Entry.Message, "按这张表。", From: RuntimeProtocol.Person) { Files = [sheet] }),
            new Entered("talk", new(4, Entry.Message, "用新的。", From: RuntimeProtocol.Person) { Files = [newer] }));
        var given = Given("one");
        var body = JsonNode.Parse(given.Body)!.AsObject();
        body["materials"] = JsonSerializer.SerializeToNode(new[] { new Material(newer.Name, "") { File = newer, Revision = 2 } }, Messages.Json);
        fold(given with { Body = body.ToJsonString() });
        fold(Given("two", RuntimeProtocol.Person));
        (string?, int)[] Shown(IReadOnlyDictionary<string, Row> rows, string id) => [.. rows[id].Task!.Materials.Select(m => (m.File?.Path, m.Revision))];
        Assert.Equal([(newer.Path, 2)], Shown(Rows(views), "task/one"));

        Send(fold, new Unsaid("talk", 4));
        var painted = views.Paint()!.Upsert.ToDictionary(r => r.Id);
        Assert.DoesNotContain("task/two", painted.Keys);
        Assert.Equal([sheet.Path], Shown(painted, "task/one").Select(m => m.Item1));
        // Nor are those words the last that were said. The ones before them are, as they now read.
        Assert.Equal("按这张表。", painted[Talk].Latest);
        Send(fold, new Revised("talk", 3, "就按这张表。"));
        Assert.Equal("就按这张表。", Rows(views)[Talk].Latest);
        // A file sent alone can still be given words, and the box has them to change again or to take back.
        Send(fold, new Entered("talk", new(5, Entry.Message, "", From: RuntimeProtocol.Person) { Files = [newer] }));
        (string?, string) Now() => (Rows(views)[Talk].Latest, Rows(views)[Talk].Queue![^1].Text);
        Assert.Equal(("就按这张表。", ""), Now());
        Send(fold, new Revised("talk", 5, "换成这张。"));
        Assert.Equal(("换成这张。", "换成这张。"), Now());
    }

    [Fact]
    public void Each_line_that_brings_an_answer_back_says_which_result_it_brought_even_where_two_parts_say_the_same()
    {
        var (views, talk) = Talking();
        // Talking told the first eight facts and two entries. Work names each call by the fact that made it.
        var (pos, entry, record) = (8L, 2, new List<Stored>());
        void Fold(Message message) { record.Add(new(++pos, null, default, message)); talk(message); }
        // A call that failed goes out again under the name of that fact.
        void Home(string part, bool fails = false)
        {
            Fold(new("task.offered@1", part) { Body = "talk", Text = "composed" });
            if (fails) Fold(new("task.retrying@1", part) { Re = pos, Text = "Not now." });
            Fold(new Entered("talk", new(++entry, Entry.Message, "composed", From: "service:work") { OperationId = $"work/{pos}" }).ToMessage());
        }
        string[] Told()
        {
            var open = Rows(views, Talk);
            return [.. open["place/" + Talk].Children.Select(id => open[id]).Where(r => r.Evidence.Entry?.From == "service:work")
                .Select(r => r.Returned is { } result ? $"{result.Task} by {result.Writer}" : "nothing")];
        }

        Fold(Given("one"));
        Fold(Given("two"));
        Start(Fold, "42", "one");
        Start(Fold, "43", "two");
        Back(Fold, "42", "one");
        Back(Fold, "43", "two");
        Home("two");
        Home("one");
        Assert.Equal(["task/two by 43", "task/one by 42"], Told());

        // Sent on again, it has a new result before that is brought here, and the earlier line stays with what it brought.
        Fold(new("task.noted@1", "one") { Body = """{"author":"session:talk","text":"再核对一次。","action":"redirect"}""" });
        Start(Fold, "44", "one");
        Back(Fold, "44", "one");
        Assert.Equal(["task/two by 43", "task/one by 42"], Told());
        Home("one", fails: true);
        Assert.Equal(["task/two by 43", "task/one by 42", "task/one by 44"], Told());

        // One that ends without a result brings none.
        Start(Fold, "45", "two");
        Fold(new("task.returning@1", "two") { Body = "abandoned" });
        Fold(new("task.returned@1", "two"));
        Home("two");
        Assert.Equal("nothing", Told()[^1]);

        // The list and the box show what came back. Work's words around it are for the agent, as are its thoughts and what its tools returned.
        const string result = "五点四十，北岸。", sum = "两边都是五点四十。";
        void Shown(string latest, params string[] waits)
        {
            var row = Rows(views)[Talk];
            Assert.Equal([latest, .. waits], [row.Latest!, .. row.Queue!.Select(q => q.Text)]);
        }
        void Tell(params SessionFact[] facts) { foreach (var fact in facts) Fold(fact.ToMessage()); }
        Shown(result, result, result, result, "two");
        var act = new ActId(1, 2, "read");
        Tell(new TurnStarted("talk", 1, 2, 3), new Entered("talk", new(++entry, Entry.Thought, "想一想")), new ActIntended("talk", act, ActClass.Read, null, "tide.md", Catch.Seen),
            new ActEnded("talk", act, ActEnd.Done, new(++entry, Entry.ActResult, "raw")));
        Shown(result, result, result, "two");
        Tell(new Entered("talk", new(++entry, Entry.Said, sum)), new Entered("talk", new(++entry, Entry.Message, "Look at it with status.", From: "service:work")),
            new Entered("talk", new(++entry, Entry.Continue, "continue")));
        Shown(sum, "", result, result, "two", "");

        // What Work passes on for somebody is theirs. What it puts beside their words is for the agent, and so is how a writer hands back.
        Fold(new("task.noted@1", "one") { Body = """{"author":"session:talk","text":"问停车。","action":"redirect"}""" });
        Start(Fold, "47", "one");
        Tell(new Entered("47", new(1, Entry.Brief, "composed")));
        Fold(Given("under", "session:47", "one"));
        var team = new Team();
        record.ForEach(at => team.Take(at, SessionFact.Watched.Contains(at.Message.Kind) ? SessionFact.Read(at.Message) : null));
        foreach (var message in team.Following([new("task.noted@1", "one") { Body = """{"author":"person","text":"也问问厕所。"}""" }], _ => true).Messages) Fold(message);
        var sent = record[^1].Message;
        Assert.Equal(("47", true), (sent.Body, sent.Text!.Contains("[Still out]", StringComparison.Ordinal)));
        Fold(new("task.retrying@1", "one") { Re = pos, Text = "Not now." });
        Tell(new Entered("47", new(2, Entry.Message, sent.Text!, From: "service:work") { Author = RuntimeProtocol.Person, OperationId = $"work/{pos}" }));
        var writer = Rows(views)["session/47"];
        Assert.Equal(["也问问厕所。", "one", "也问问厕所。"], [writer.Latest!, .. writer.Queue!.Select(q => q.Text)]);
        // Someone called into the chat spoke last, whoever is at work since.
        Tell(new Requested("beside", "guide", new("lake"), "/desk/talk", "", null) { From = RuntimeProtocol.Person, Circle = "talk" }, new Entered("beside", new(1, Entry.Said, "带上靴子。")),
            new ActIntended("talk", act with { Id = "again" }, ActClass.Read, null, "tide.md", Catch.Seen));
        Assert.Equal("带上靴子。", Rows(views)[Talk].Latest);
    }

    [Fact]
    public void A_part_names_the_line_it_went_out_after_and_the_one_that_brought_its_result_until_it_goes_out_again()
    {
        var (views, talk) = Talking();
        var (pos, entry, record) = (8L, 2, new List<Message>());
        void Fold(Message message) { pos++; record.Add(message); talk(message); }
        void Home(string part)
        {
            Fold(new("task.offered@1", part) { Body = "talk", Text = "composed" });
            Fold(new Entered("talk", new(++entry, Entry.Message, "composed", From: "service:work") { OperationId = $"work/{pos}" }).ToMessage());
        }
        // Read from elsewhere, where the rest of the task is left out: the list leads there as well.
        HandedAt? At(string part) => Rows(views, "settings")[$"task/{part}"].HandedAt;

        Fold(Given("one"));
        Assert.Equal(new(Talk + "/entry/2"), At("one"));
        Start(Fold, "42", "one");
        Fold(Given("under", "session:42", "one"));
        Start(Fold, "43", "under");
        var asked = At("under")!;
        Assert.Equal(("under", "views.story.gave"), (Rows(views, "task/one")[asked.Given!].Text, Rows(views, "task/one")[asked.Given!].Words.Key));
        Assert.Null(asked.Back);
        Back(Fold, "43", "under");
        Assert.Equal("views.story.returned", Rows(views, "task/one")[At("under")!.Back!].Words.Key);

        // Work has the result before the words that tell of it reach the conversation.
        Back(Fold, "42", "one");
        Assert.Null(At("one")!.Back);
        Home("one");
        Assert.Equal(new(Talk + "/entry/2", Talk + "/entry/3"), At("one"));
        Assert.Equal("task/one", Rows(views, Talk)[At("one")!.Back!].Returned?.Task);

        Fold(new("task.noted@1", "one") { Body = """{"author":"session:talk","text":"再核对一次。","action":"redirect"}""" });
        Assert.Equal(new(Talk + "/entry/2"), At("one"));
        Start(Fold, "44", "one");
        Back(Fold, "44", "one");
        Home("one");
        Assert.Equal(Talk + "/entry/4", At("one")!.Back);
        // What the answer went by has changed since. The agent is told, and nothing new came back.
        Fold(new Entered("talk", new(++entry, Entry.Said, "定了北岸。")).ToMessage());
        Home("one");
        Assert.Equal(Talk + "/entry/4", At("one")!.Back);
        var (row, told) = (Rows(views)[Talk], Rows(views, Talk)[$"{Talk}/entry/{entry}"]);
        Assert.Equal(("定了北岸。", "", "", null), (row.Latest, row.Queue![^1].Text, told.Text, told.Returned));
        Assert.Equal((told.Words.Key, "views.entry.corrected"), (row.Queue[^1].Author.Key, told.Words.Key));

        // A host that starts again reads the same record at one go.
        var (again, replay) = Talking();
        record.ForEach(replay);
        var fresh = Rows(again, "settings");
        Assert.All(["one", "under"], part => Assert.Equal(At(part), fresh[$"task/{part}"].HandedAt));
    }

    [Fact]
    public void What_comes_back_to_a_conversation_that_can_say_nothing_marks_it_unread_and_one_that_is_over_hands_nothing_out()
    {
        var (views, fold) = Talking();
        fold(Given("one"));
        fold(Given("two"));
        Start(fold, "42", "one");
        Start(fold, "43", "two");
        Assert.Null(Split(views));
        // Whoever works on a part has a task to hand on from.
        Assert.NotNull(Split(views, "session/42"));
        Send(fold, new Became("talk", SessionState.Stopped));
        void Seen() => fold(views.Navigation(new(Talk, Rows(views)[Talk].Navigation!.Position, "seen", null, "seen" + Rows(views)[Talk].Navigation!.Position))!);
        Seen();
        Assert.Equal((false, null), (Rows(views)[Talk].Navigation!.Unread, Split(views)));
        Back(fold, "42", "one");
        Assert.True(Rows(views)[Talk].Navigation!.Unread);

        Send(fold, new Closed("talk", "聊完了。"), new Became("talk", SessionState.Done));
        Seen();
        Assert.NotNull(Split(views));
        Back(fold, "43", "two");
        var home = Rows(views);
        Assert.Equal((true, 2), (home[Talk].Navigation!.Unread, home[Talk].Children.Count));
        Assert.Equal([Talk], home["sessions"].Children);
    }
}
