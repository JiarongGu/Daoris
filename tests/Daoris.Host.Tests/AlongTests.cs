using System.Text.Json;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Someone the person came to know at a project goes on with them in a conversation of its own (note 167). What the agent there is handed is what
/// counts: the person goes along, the project does not, and the conversation they come from stands as it was.</summary>
public sealed class AlongTests : WorkFixture
{
    const string Slow = "先听完再说，说话慢一点。", Habit = "我搞错过日期，所以先读一遍末尾的更正。", Rule = "这份周刊每期用松果图章。";
    const string There = "周刊的开场改到周日上午。", Alone = "不说周刊了，陪我聊聊。";

    const string Settings = $$"""
        { "version": 1,
          "doors": { "learn": { "kind": "act.learn@1", "is": "tool", "input": { "type": "object" } } },
          "companions": { "c-1": { "name": "海棠", "instructions": "{{Slow}}" }, "c-2": { "name": "石榴", "instructions": "先给结论。" } },
          "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] }, "doors": { "hand_back": false, "learn": "allow" } },
          "roles": { "writer": { "instructions": "写周刊。" }, "guest": { "cast": { "provider": "beta" } } } }
        """;

    static string Given(Scripted agent) => agent.Starts.Last().Plain + "\n" + string.Join("\n", agent.Starts.Last().Window.Select(e => e.Text)) + "\n" + agent.Turns.Last().Input.Text;

    // One conversation at a project, with an answer in it and what the project decided.
    async Task<string> AtTheProject(HostWindow window, string? companion)
    {
        alpha.Saying = (_, _) => "记下了，周日上午。";
        var talk = await Press(window, "home", "start", new { workspace = "lake", role = "writer", companion, text = There });
        Assert.True(talk.Refusal is null, talk.Refusal?.Text);
        var row = "session/" + talk.Session;
        await Replied(window, row);
        Assert.Null((await Press(window, row, "learn", new { audience = "project", text = Rule, why = "周刊的决定。" })).Refusal);
        return row;
    }

    Task<Views.Row> Replied(HostWindow window, string row) => Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Detail?.Key == "views.state.Replied"));

    static Views.Row Listed(HostWindow window, string row) => window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == row);

    [Fact]
    public async Task She_goes_on_in_a_conversation_of_her_own_and_the_project_stays_where_it_was()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false);
        var first = await AtTheProject(window, "c-1");
        Assert.Null((await Press(window, first, "learn", new { audience = "companion", text = Habit, why = "上一期漏了更正。" })).Refusal);

        var alone = await Press(window, "home", "start", new { role = "writer", companion = "c-1", met = first, text = Alone });
        Assert.True(alone.Refusal is null, alone.Refusal?.Text);
        var row = "session/" + alone.Session;
        var talk = await Replied(window, row);
        Assert.All([Slow, Habit, Alone], text => Assert.Contains(text, Given(alpha)));
        Assert.All([There, Rule, "周日上午"], text => Assert.DoesNotContain(text, Given(alpha)));
        // A place of its own, with nothing of the project's in it.
        Assert.EndsWith("/conversations/" + alone.Session, alpha.Starts.Last().Folder);
        Assert.Null(talk.Groups!.Workspace);

        // Each leads to the other, at the line where they left, and still does another day.
        await Quit();
        window = await Open();
        var (from, to) = (Listed(window, row).From!, Assert.Single(Listed(window, first).Branches!));
        Assert.Equal((first, row), (from.Place, to.Place));
        var left = window.Open(new(first)).Snapshot!.Rows.Single(r => r.Id == from.Line);
        Assert.Equal("记下了，周日上午。", left.Text);

        // The one at the project goes on with all it knew, and somebody else can hear the new opening too.
        Assert.Null((await Press(window, first, "send", new { text = "开场定好了吗？" })).Refusal);
        await Until(window, () => alpha.Turns.Last().Input.Text.Contains("开场定好了吗"));
        Assert.All([There, Rule], text => Assert.Contains(text, Given(alpha)));
        var both = await Press(window, "home", "start", new { role = "writer", companion = "c-1", met = first, text = Alone, others = new[] { new { companion = "c-2", role = "guest" } } });
        Assert.True(both.Refusal is null, both.Refusal?.Text);
        Assert.Contains("no session", (await Press(window, "home", "start", new { role = "writer", companion = "c-1", met = "session/999999", text = Alone })).Refusal?.Text);
    }

    [Fact]
    public async Task Somebody_kept_from_a_conversation_is_one_entry_of_the_settings_that_names_it()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false);
        var first = await AtTheProject(window, null);
        var read = (await Press(window, "settings", "read", new { scope = "machine" })).Settings!;
        var saved = await Press(window, "settings", "write", new { scope = "machine", revision = read.Revision, replaces = read.Hash, source = read.Text, path = new[] { "companions", "c-9" },
            text = JsonSerializer.Serialize(new { name = "白露", instructions = "慢慢说。", met = first }) });
        Assert.True(saved.InForce, saved.Refusal?.Text);

        await Quit();
        window = await Open();
        var kept = (await Press(window, "settings", "read", new { scope = "machine" })).Settings!.Companions;
        Assert.Equal([("c-1", null), ("c-2", null), ("c-9", first)], kept.Select(c => (c.Id, c.Met)));

        var alone = await Press(window, "home", "start", new { role = "writer", companion = "c-9", met = first, text = Alone });
        Assert.True(alone.Refusal is null, alone.Refusal?.Text);
        await Replied(window, "session/" + alone.Session);
        Assert.All(["白露", "慢慢说。"], text => Assert.Contains(text, Given(alpha)));
        Assert.All([There, Rule, first], text => Assert.DoesNotContain(text, Given(alpha)));
        // The conversation they were kept from is told nothing and stays nobody's in particular.
        Assert.Null(Listed(window, first).Evidence.Request!.Companion);
    }
}
