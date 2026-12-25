using Daoris.Runtime.Tests;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Several companions in one chat (note 152): each hears the person alone and answers alone, and whoever is called next hears what the others said.</summary>
public sealed class CircleTests : WorkFixture
{
    const string Question = "周末的来访，先顾哪一头？", Aside = "那场地留给谁看？", Next = "你听了她的，还这么想吗？", Both = "那就定下来，各自说一句。";
    const string Slow = "先听完再说，说话慢一点。", Brisk = "先给结论，说话爽快。", Plain = "只说亲眼见过的。";
    const string First = "先顾来宾，名单我见过。";
    // A correction at the end of a long answer still reaches the colleague who missed it.
    static readonly string Late = new string('x', 4200) + "先顾更正，日期错过一次。";

    const string Settings = $$"""
        { "version": 1,
          "companions": { "c-1": { "name": "海棠", "instructions": "{{Slow}}" }, "c-2": { "name": "石榴", "instructions": "{{Brisk}}" },
            "c-3": { "name": "白露", "instructions": "{{Plain}}" } },
          "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] }, "doors": { "hand_back": false } },
          "roles": { "writer": { "instructions": "写周刊。" }, "guest": { "instructions": "接待来访的人。", "cast": { "provider": "beta" } } } }
        """;

    static object Who(string companion, string role = "guest") => new { companion, role };

    // All an agent has of this chat once a turn of its is on the way: what it was started with, and the words of that turn.
    static string Given(Scripted agent) => agent.Starts.Last().Plain + "\n" + string.Join("\n", agent.Starts.Last().Window.Select(e => e.Text)) + "\n" + agent.Turns.Last().Input.Text;

    static void Holds(string given, string[] has, string[] lacks)
    {
        Assert.All(has, text => Assert.Contains(text, given));
        Assert.All(lacks, text => Assert.DoesNotContain(text, given));
    }

    static Row[] Lines(IReadOnlyList<Row> rows, string place) =>
        [.. rows.Single(r => r.Id == "place/" + place).Children.Select(id => rows.Single(r => r.Id == id)).Where(r => r.Voice is Voice.Person or Voice.Agent)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Each_answers_alone_and_whoever_is_called_next_hears_what_the_others_said(bool project)
    {
        TaskCompletionSource late = new();
        var window = await TwoMakers(late.Task, Settings, handsBack: false);
        alpha.Saying = (_, turn) => turn == 1 ? First : "留给先到的人。";
        beta.Saying = (_, _) => Late;
        var asked = await Press(window, "home", "start", project
            ? (object)new { role = "writer", companion = "c-1", text = Question, others = new[] { Who("c-2") }, repository = "lib", folder = "/work" }
            : new { role = "writer", companion = "c-1", text = Question, others = new[] { Who("c-2") } });
        Assert.True(asked.Refusal is null, asked.Refusal?.Text);
        var chat = "session/" + asked.Session;

        // Both have the same words at once, as who they are and in one folder, and neither has anything of the other's.
        await Until(window, () => !beta.Turns.IsEmpty && !alpha.Turns.IsEmpty);
        Holds(Given(alpha), [Question, "写周刊。", "海棠", Slow], [Brisk, Late]);
        Holds(Given(beta), [Question, "接待来访的人。", "石榴", Brisk], [Slow, First]);
        Assert.Equal(alpha.Starts.Single().Folder, beta.Starts.Single().Folder);
        Assert.Equal(project, alpha.Starts.Single().Folder == "/work");

        // One chat in the list, and nothing of it became a task.
        var first = await Observe(window, rows => Lines(rows, chat) is [_, { Voice: Voice.Agent }] lines && rows.Single(r => r.Id == chat).Seats is { Count: 2 } ? lines : null, chat);
        Assert.Equal(Question, first[0].Text);
        Assert.Equal((First, chat), (first[1].Text, first[1].Seat));
        var list = window.Open(new("home")).Snapshot!.Rows;
        Assert.Equal([chat], list.Single(r => r.Id == "sessions").Children);
        Assert.DoesNotContain(list, r => r.Kind == "task");
        var seats = list.Single(r => r.Id == chat).Seats!;
        Assert.Equal(["海棠", "石榴"], seats.Select(s => s.Named));
        var seat = seats[1].Row;

        // The person goes on with one of them while the other is still thinking. The late answer says whose it is and which words it answers.
        Assert.Null((await Press(window, chat, "send", new { text = Aside, to = new[] { asked.Session } })).Refusal);
        await Until(window, () => alpha.Turns.Count == 2);
        await Observe(window, rows => Lines(rows, chat) is { Length: 4 } lines ? lines : null, chat);
        Assert.Single(beta.Turns);
        late.SetResult();
        var said = await Observe(window, rows => Lines(rows, chat) is { Length: 5 } lines ? lines : null, chat);
        Assert.Equal([Question, First, Aside, "留给先到的人。", Late], said.Select(r => r.Text));
        Assert.Equal((seat, said[0].Id), (said[4].Seat, said[4].Replies));
        Assert.Equal([chat, seat], said[0].To!);
        Assert.Equal([chat], said[2].To!);

        // Daoris is closed and opened again. The one who is called hears what passed meanwhile, told apart by who said it. Nobody else is started.
        await Observe(window, rows => rows.Single(r => r.Id == chat).Seats!.All(s => s.Detail?.Key == "views.state.Replied") ? rows : null);
        await Quit();
        window = await Open();
        var turns = alpha.Turns.Count;
        var again = await Press(window, chat, "send", new { text = Next, to = new[] { seat["session/".Length..] } });
        Assert.True(again.Refusal is null, string.Join("; ", window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == chat).Seats!.Select(s => $"{s.Row} {s.Detail} {string.Join(',', s.Acts)} {s.Why}")));
        await Until(window, () => beta.Turns.LastOrDefault().Input?.Text.Contains(Next) == true);
        var heard = beta.Turns.Last().Input.Text;
        Holds(heard, [First, Aside, "留给先到的人。", "海棠"], [Question, Late]);
        Assert.True(heard.IndexOf(First, StringComparison.Ordinal) < heard.IndexOf(Next, StringComparison.Ordinal), "what was said comes ahead of the words it is asked");
        await Observe(window, rows => Lines(rows, chat) is { Length: 7 } lines ? lines : null, chat);
        Assert.Equal(turns, alpha.Turns.Count);

        // Asked together again, each has what it missed and neither has the other's answer to these words. Nothing is told twice.
        beta.Saying = (_, _) => "石榴定下的话。";
        alpha.Saying = (_, _) => "海棠定下的话。";
        Assert.Null((await Press(window, chat, "send", new { text = Both, to = new[] { asked.Session, seat["session/".Length..] } })).Refusal);
        await Until(window, () => alpha.Turns.Last().Input.Text.Contains(Both) && beta.Turns.Last().Input.Text.Contains(Both));
        Holds(alpha.Turns.Last().Input.Text, [Late, Next, "石榴"], ["石榴定下的话。"]);
        Holds(beta.Turns.Last().Input.Text, [Both, "海棠"], [First, Next, "海棠定下的话。"]);
        var end = await Observe(window, rows => Lines(rows, chat) is { Length: 10 } lines ? lines : null, chat);
        Assert.Single(end, r => r.Text == Both);
        Assert.Equal([chat, seat], end.Single(r => r.Text == Both).To!);
    }

    [Fact]
    public async Task A_quit_right_after_the_words_were_sent_loses_nobody()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false);
        // Exit as soon as the first session and its invitations commit. Open the next day, past the window's deadline.
        committed = m => { if (m.Kind == Daoris.Runtime.Protocol.RuntimeProtocol.Requested) quit.Cancel(); };
        var opening = Press(window, "home", "start", new { role = "writer", companion = "c-1", text = Question, others = new[] { Who("c-2"), Who("c-3") } }, "opening");
        await running.WaitAsync(bound.Token);
        await opening;
        committed = null;
        clock.Now += TimeSpan.FromDays(1);
        window = await Open();
        var asked = await window.PressAsync(new("home", 1, "start", null, "opening") { Rejoin = true }, () => Task.FromResult<string?>(null)).WaitAsync(bound.Token);
        Assert.Null(asked.Refusal);
        Assert.NotNull(asked.Session);
        var chat = "session/" + asked.Session;
        var seats = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == chat)?.Seats is { Count: 3 } all && all.All(s => s.Named is not null) ? all : null);
        Assert.Equal(["海棠", "石榴", "白露"], seats.Select(s => s.Named!).ToHashSet());
        var said = await Observe(window, rows => Lines(rows, chat) is var lines && lines.Where(r => r.Voice == Voice.Agent).Select(r => r.Seat).Distinct().Count() == 3 ? lines : null, chat);
        Assert.Equal(3, Assert.Single(said, r => r.Voice == Voice.Person).To!.Count);
    }

    [Fact]
    public async Task A_quit_before_everyone_answered_keeps_the_press_and_the_next_window_hears_that_all_have_the_words()
    {
        var window = await TwoMakers(new TaskCompletionSource().Task, Settings, handsBack: false);
        var asked = await Press(window, "home", "start", new { role = "writer", companion = "c-1", text = Question, others = new[] { Who("c-2") } });
        var chat = "session/" + asked.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == chat));
        var seat = (await Observe(window, rows => Lines(rows, chat) is { Length: 2 } && rows.Single(r => r.Id == chat).Seats is [_, var second] && second.Acts.Contains("interrupt") ? second : null, chat)).Row;
        // Words for the second wait behind an interrupt that is still under way.
        var interrupting = new TaskCompletionSource();
        beta.Interrupting = () => { interrupting.TrySetResult(); return new TaskCompletionSource().Task; };
        _ = Press(window, seat, "interrupt");
        await interrupting.Task.WaitAsync(bound.Token);
        var send = Press(window, chat, "send", new { text = Both, to = new[] { asked.Session, seat["session/".Length..] } }, "both");
        await Until(window, () => alpha.Turns.Count == 2);
        beta.Interrupting = null;
        await Quit();
        clock.Now += TimeSpan.FromDays(1);
        var cut = await send;
        Assert.Equal(("views.quitting", true), (cut.Refusal?.Words.Key, cut.Retryable));

        window = await Open();
        var told = await window.PressAsync(new(chat, 0, "send", null, "both") { Rejoin = true }, () => Task.FromResult<string?>(null)).WaitAsync(bound.Token);
        Assert.True(told.Outcome?.Key == "views.done.send", $"{told.Refusal}");
        var line = await Observe(window, rows => Lines(rows, chat).SingleOrDefault(r => r.Text == Both) is { To.Count: 2 } both ? both : null, chat);
        Assert.Equal([chat, seat], line.To!);
    }

    [Fact]
    public async Task Someone_called_into_a_chat_hears_what_was_said_and_only_who_can_be_called_is()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false);
        alpha.Saying = (_, _) => First;
        var talk = await Press(window, "home", "start", new { role = "writer", companion = "c-1", text = Question });
        var chat = "session/" + talk.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == chat));
        await Observe(window, rows => Lines(rows, chat) is { Length: 2 } lines ? lines : null, chat);

        // A press that cannot reach everyone it names reaches nobody, and says why.
        var unknown = await Press(window, chat, "send", new { text = Next, to = new[] { talk.Session }, bring = new[] { Who("c-9") } });
        Assert.Contains("c-9", unknown.Refusal?.Text);
        var here = await Press(window, chat, "send", new { text = Next, to = Array.Empty<string>(), bring = new[] { Who("c-1") } });
        Assert.Contains("海棠", here.Refusal?.Text);
        var other = await Press(window, "home", "start", new { role = "writer", text = "另一件事。" });
        await Until(window, () => alpha.Turns.Count == 2);
        Assert.NotNull((await Press(window, chat, "send", new { text = Next, to = new[] { other.Session } })).Refusal);
        Assert.Empty(beta.Starts);

        Assert.Null((await Press(window, chat, "send", new { text = Next, to = Array.Empty<string>(), bring = new[] { Who("c-3") } })).Refusal);
        await Until(window, () => !beta.Turns.IsEmpty);
        Holds(Given(beta), [Question, First, Next, "海棠", "白露", Plain], [Slow, "另一件事。"]);
        Assert.Equal(2, alpha.Turns.Count);
        await Observe(window, rows => Lines(rows, chat) is [.., { Voice: Voice.Agent, Seat: { } seat }]
            && rows.Single(r => r.Id == chat).Seats!.Single(s => s.Row == seat).Named == "白露" ? rows : null, chat);
    }
}
