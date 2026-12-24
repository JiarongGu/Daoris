using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Somebody new comes to a project with no repository (note 226): what they are told of it, how they find what is unfinished there and how one of those
/// goes on with them and still comes back to where it was asked for. The agents are scripted, so this proves what each was handed.</summary>
public sealed class WelcomeTests : WorkFixture
{
    const string Rule = "三号温室周二闭馆。", Practice = "报价先核对数量。", Brisk = "先给结论，说话爽快。", Asks = "写好了路线。要不要写带伞？", Umbrella = "要写带伞。";
    // Nothing here declares an action or says what may be done with one.
    const string Settings = """
        { "version": 1,
          "companions": { "c-1": { "name": "海棠", "instructions": "先听完再说。" }, "c-2": { "name": "石榴", "instructions": "先给结论，说话爽快。" },
            "c-3": { "name": "白露", "instructions": "数字都要核两遍。" } },
          "defaults": { "cast": { "provider": "alpha" } },
          "roles": { "host": { "instructions": "陪人聊天。" }, "finisher": { "instructions": "收尾。" }, "guide": { "instructions": "写路线。", "cast": { "provider": "beta" } } } }
        """;

    static string Given(Scripted driver) => driver.Starts.Last().Plain + "\n" + string.Join("\n", driver.Starts.Last().Window.Select(e => e.Text));

    // The person answers the next card, which is for this one action.
    async Task Decide(HostWindow window, string answer)
    {
        var ask = await window.Asks.ReadAsync(bound.Token);
        var card = Views.Permission.Live(ask);
        Assert.Equal(("reassign", "door.reassign"), (Assert.Single(card.Doors), card.Action.Key));
        Assert.Null((await Press(window, $"ask/{card.Seq}", "answer", new { answer }, version: ask.Version)).Refusal);
    }

    // From the task's own page. A press made on a picture that has changed since gives nobody anything.
    [Fact]
    public async Task The_person_gives_a_task_to_somebody_else_from_its_page_and_its_story_says_so()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false, readerHandsBack: false);
        beta.Saying = (_, _) => Asks;
        var row = "task/" + (await Press(window, "home", "open", new { workspace = "garden", role = "guide", companion = "c-1", brief = "写一条看温室的路线。" })).TaskId;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Detail?.Key == "views.now.asks"));
        Assert.Equal("tasks.changed", (await Press(window, row, "reassign", new { companion = "c-2" }, version: 1)).Refusal?.Words.Key);
        var (_, given) = await Decide(window, row, "reassign", "working", new { companion = "c-2", role = "guide", text = Umbrella });
        Assert.Equal("tasks.done.reassign", given.Outcome?.Key);
        await Until(window, () => beta.Turns.Count == 2);
        Assert.Contains(Brisk, Given(beta));
        Assert.Contains("写路线。", Given(beta));
        Assert.All((string[])[Asks, Umbrella], text => Assert.Contains(text, beta.Turns.Last().Input.Text));
        var story = await Observe(window, rows => rows.Where(r => r.Id.StartsWith(row + "/step/", StringComparison.Ordinal)).ToArray() is var lines
            && lines.Any(l => l.Words.Key == "views.story.continued") ? lines : null, row);
        var line = Assert.Single(story, l => l.Words.Key == "views.story.reassign");
        Assert.Equal("guide", line.Words.Args!["role"]);
        Assert.DoesNotContain(story, l => l.Words.Key == "views.story.released");
    }

    // Both asked while the work stood still, and the person answers the two cards one after the other.
    [Fact]
    public async Task The_second_of_two_requests_for_the_same_work_does_not_push_out_whoever_has_just_taken_it()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false, readerHandsBack: false);
        beta.Saying = (_, _) => Asks;
        var row = "task/" + (await Press(window, "home", "open", new { workspace = "garden", role = "guide", companion = "c-1", brief = "写一条看温室的路线。" })).TaskId;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Detail?.Key == "views.now.asks"));
        alpha.Tools = [("reassign", new { task = row["task/".Length..] })];
        var cards = new List<Configuration.WindowAsk>();
        foreach (var who in new[] { "c-2", "c-3" })
        {
            await Press(window, "home", "start", new { workspace = "garden", role = "finisher", companion = who, text = "你来接。" });
            cards.Add(await window.Asks.ReadAsync(bound.Token));
        }
        async Task Allow(Configuration.WindowAsk ask) =>
            Assert.Null((await Press(window, $"ask/{Views.Permission.Live(ask).Seq}", "answer", new { answer = "once" }, version: ask.Version)).Refusal);
        await Allow(cards[1]);
        alpha.Tools = [];
        var taken = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Task is { Companion: "c-3" } && r.Detail?.Key == "views.now.asks"));
        await Allow(cards[0]);
        await Until(window, () => alpha.Refusal is not null);
        Assert.Contains("went to somebody after you asked", alpha.Refusal);
        var still = window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == row);
        Assert.Equal(("c-3", taken.Task!.Holder), (still.Task!.Companion, still.Task.Holder));
    }

    [Fact]
    public async Task A_newcomer_finds_unfinished_work_takes_it_on_with_the_persons_yes_and_the_first_conversation_gets_the_result()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false, readerHandsBack: false);
        beta.Saying = (_, _) => Asks;
        // One conversation asks for a route and goes on meanwhile. The one who writes it stops for a word.
        var first = await Press(window, "home", "start", new { workspace = "garden", role = "host", companion = "c-1", text = "周日带孩子去看温室。" });
        var origin = "session/" + first.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == origin && r.Detail?.Key == "views.state.Replied"));
        var sent = await Press(window, origin, "split", new { children = new[] { new { title = "路线", brief = "写一条看温室的路线。", role = "guide", companion = "c-1" } } });
        Assert.True(sent.Refusal is null, sent.Refusal?.Text);
        var part = await Observe(window, rows => rows.SingleOrDefault(r => r.Answers == origin && r.Detail?.Key == "views.now.asks"));
        Assert.Contains("reassign", part.Acts);
        foreach (var (audience, text) in new[] { ("project", Rule), ("role", Practice) })
            Assert.Null((await Press(window, part.Id, "learn", new { audience, text })).Refusal);
        var folder = beta.Starts.Last().Folder;

        // Settings gives somebody new the project as its finisher, on another maker's model than the writer had, and nothing starts by it.
        var file = (await Press(window, "settings", "read", new { scope = "workspaces/garden" })).Settings!;
        var saved = await Press(window, "settings", "write", new { scope = "workspaces/garden", revision = file.Revision, replaces = file.Hash, source = file.Text, path = new[] { "regulars", "c-2" }, text = """{ "role": "finisher" }""" });
        Assert.True(saved.InForce, saved.Refusal?.Text);
        Assert.Single(beta.Starts);

        // They talk with the person there, know the ground, are pointed to what is unfinished and have nothing to do with it yet.
        var second = await Press(window, "home", "start", new { workspace = "garden", role = "finisher", companion = "c-2", text = "你刚来，先看看这里有什么没做完。" });
        var row = "session/" + second.Session;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Detail?.Key == "views.state.Replied"));
        Assert.All((string[])[Rule, Brisk, "unfinished"], text => Assert.Contains(text, Given(alpha)));
        Assert.DoesNotContain("unfinished", string.Join("\n", beta.Starts.Last().Window.Select(e => e.Text)));
        await Say("有什么没做完的？", ("status", new { unfinished = true }));
        await Until(window, () => !alpha.Results.IsEmpty);
        var task = part.Id["task/".Length..];
        Assert.Matches($@"Task {task} \(路线\)[^~]*waits for the person[^~]*海棠[^~]*session:{first.Session}", alpha.Results.Last());
        Assert.Single(beta.Starts);

        // They ask for the work, and the person is asked each time. A no leaves it where it was. A yes puts it on what they are there, and not back on the
        // maker of whoever had it.
        await Say("这条你接着写。", ("reassign", new { task, text = Umbrella }));
        await Decide(window, "refuse");
        await Until(window, () => alpha.Refusal is not null);
        Assert.Single(beta.Starts);
        await Say("好，还是你来。", ("reassign", new { task, text = Umbrella }));
        await Decide(window, "once");
        alpha.Tools = [];
        await Until(window, () => alpha.Starts.Last().Folder == folder && alpha.Turns.Last().Input.Text.Contains("写一条看温室的路线。"));
        Assert.Single(beta.Starts);
        Assert.All((string[])["收尾。", Brisk, Rule, Asks, Umbrella], text => Assert.Contains(text, Given(alpha) + alpha.Turns.Last().Input.Text));
        // What the writer's post learned stays with that post.
        Assert.DoesNotContain(Practice, Given(alpha));
        var now = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == part.Id && r.Task is { Companion: "c-2", Role: "finisher" } && r.Detail?.Key == "views.now.asks"));
        Assert.Equal((origin, "garden"), (now.Answers, now.Task!.Workspace));

        // Daoris is closed and opened. The work is still theirs, and what comes of it goes to the conversation it was asked for in, not to theirs.
        await Quit();
        window = await Open();
        alpha.Tools = [("hand_back", new { result = "先看三号温室，记得带伞。" })];
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == now.Task.Holder && r.Acts.Contains("send") && !r.Acts.Contains("interrupt")));
        Assert.Null((await Press(window, now.Task.Holder!, "send", new { text = "写完就交。" })).Refusal);
        await Until(window, () => alpha.Turns.Any(t => t.Input.Text.Contains("先看三号温室")));
        var back = await Observe(window, rows => rows.SingleOrDefault(r => r.Returned?.Task == part.Id), origin);
        Assert.Equal("先看三号温室，记得带伞。", back.Text);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == part.Id && r.Detail?.Key == "views.now.done" && r.Task!.Companion == "c-2"));

        async Task Say(string text, params (string, object)[] tools)
        {
            await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("send") && !r.Acts.Contains("interrupt")));
            alpha.Tools = tools;
            var said = await Press(window, row, "send", new { text });
            Assert.True(said.Refusal is null, said.Refusal?.Text);
        }
    }
}
