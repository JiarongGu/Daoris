using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Whom a project usually works with (note 156): told to an agent there, looked up and changed while it goes on, and each of them given a part or a
/// question by name, with the result coming back. The agents are scripted, so this proves what each was handed, not whom a model would choose.</summary>
public sealed class RegularsTests : WorkFixture
{
    const string Slow = "先听完再说，说话慢一点。", Brisk = "先给结论，说话爽快。", Careful = "数字都要核两遍。";
    const string Person = $$"""
        { "version": 1,
          "doors": { "split": { "kind": "act.split@1", "is": "tool", "input": { "type": "object" } } },
          "companions": { "c-1": { "name": "海棠", "instructions": "{{Slow}}" }, "c-2": { "name": "石榴", "instructions": "{{Brisk}}" },
            "c-3": { "name": "白露", "instructions": "{{Careful}}" } },
          "defaults": { "cast": { "provider": "alpha", "next": [ { "provider": "beta" } ] }, "doors": { "split": "allow" } },
          "roles": { "writer": { "delegates": [ { "role": "guest" } ], "instructions": "写周刊。" }, "guest": { "instructions": "接待来访的人。", "cast": { "provider": "beta" } } } }
        """;

    static string Given(Scripted driver) => driver.Starts.Last().Plain + "\n" + string.Join("\n", driver.Starts.Last().Window.Select(e => e.Text));

    // As Settings saves it: one person's entry in the project's own file.
    async Task Choose(HostWindow window, string who, string text, string place = "lake")
    {
        var read = (await Press(window, "settings", "read", new { scope = "workspaces/" + place })).Settings!;
        var saved = await Press(window, "settings", "write", new { scope = "workspaces/" + place, revision = read.Revision, replaces = read.Hash, source = read.Text, path = new[] { "regulars", who }, text });
        Assert.True(saved.InForce, saved.Refusal?.Text);
    }

    async Task Say(HostWindow window, string row, string text, params (string, object)[] tools)
    {
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("send") && !r.Acts.Contains("interrupt")));
        alpha.Tools = tools;
        var said = await Press(window, row, "send", new { text });
        Assert.True(said.Refusal is null, said.Refusal?.Text);
    }

    [Fact]
    public async Task An_agent_knows_who_usually_works_here_looks_again_after_a_change_and_gets_back_what_each_was_given()
    {
        var hold = new TaskCompletionSource();
        var window = await TwoMakers(hold.Task, Person, handsBack: false);

        await Choose(window, "c-1", """{ "role": "writer" }""");
        await Choose(window, "c-2", """{ "role": "guest", "for": "陪来访的人聊天" }""");

        // Elsewhere nobody is usual, and nobody is named to the agent.
        await Press(window, "home", "start", new { workspace = "reed", role = "writer", text = "先看看。" });
        await Until(window, () => alpha.Turns.Count == 1);
        Assert.DoesNotContain("石榴", Given(alpha));

        var talk = await Press(window, "home", "start", new { workspace = "lake", role = "writer", companion = "c-1", text = "这期一起做。" });
        var row = "session/" + talk.Session;
        await Until(window, () => alpha.Turns.Count == 2);
        Assert.Matches("石榴.*c-2.*guest.*陪来访的人聊天", Given(alpha));
        Assert.DoesNotContain("白露", Given(alpha));

        // The person takes one out, gives them another project and brings somebody else in. The conversation goes on, and its agent finds them where it looks.
        await Choose(window, "c-2", "false");
        await Choose(window, "c-3", """{ "role": "guest", "for": "核对数字" }""");
        await Choose(window, "c-2", """{ "role": "guest", "for": "招呼对岸来的客人" }""", "reed");
        var now = (await Press(window, "settings", "read", new { scope = "machine" })).Settings!;
        Assert.Equal(["c-1", "c-3"], now.Regulars.Single(r => r.Workspace == "lake").People.Select(p => p.Companion));
        await Say(window, row, "现在有谁？", ("status", new { colleagues = true }));
        await Until(window, () => !alpha.Results.IsEmpty);
        var there = alpha.Results.Last().Split("Others");
        Assert.Matches("海棠, companion c-1, usually writer[^~]*白露, companion c-3, usually guest: 核对数字", there[0]);
        Assert.Matches("石榴, companion c-2: " + Brisk + "[^~]*in reed, usually guest: 招呼对岸来的客人", there[1]);
        Assert.Contains("Contacts for your role: guest in lake.", there[1]);

        // Someone who does not exist is said at once, with who does.
        await Say(window, row, "请阿青来。", ("split", new { children = new[] { new { role = "guest", companion = "c-9", title = "数字", brief = "核对这期的数字。" } } }));
        await Until(window, () => alpha.Refusal is not null);
        Assert.Matches("c-9.*白露.*c-3", alpha.Refusal);

        // A part for one of them, and a question to another, who is not usual here and can be asked all the same.
        await Say(window, row, "数字请白露核。", ("split", new { children = new[] { new { role = "guest", companion = "c-3", title = "数字", brief = "核对这期的数字。" } } }));
        await Until(window, () => beta.Starts.Count == 1);
        Assert.Contains(Careful, Given(beta));
        await Say(window, row, "再问问石榴。", ("ask", new { role = "guest", companion = "c-2", text = "先开场还是先等人？" }));
        await Until(window, () => beta.Starts.Count == 2);
        Assert.Contains(Brisk, Given(beta));
        Assert.DoesNotContain(Careful, Given(beta));
        alpha.Tools = [];
        hold.SetResult();
        await Until(window, () => Said(alpha).Contains("companion c-3") && alpha.Turns.Any(t => t.Input.Text.StartsWith("Answer to", StringComparison.Ordinal)));
    }

    // The agent goes by nothing but the answer it was given (note 168).
    [Fact]
    public async Task The_one_who_answered_is_asked_on_by_what_the_answer_says_also_after_a_restart_and_asked_anew_starts_fresh()
    {
        const string First = "先开场还是先等人？", Then = "那等到几点？", Rain = "要是下雨呢？", Wait = "先等人。", Quarter = "等到两点一刻。", Upstairs = "挪到楼上。";
        var window = await TwoMakers(machine: Person, handsBack: false);
        var talk = await Press(window, "home", "start", new { workspace = "lake", role = "writer", text = "这期一起做。" });
        await Until(window, () => alpha.Turns.Count == 1);

        async Task<string> Asks(object question, string answer)
        {
            var hold = new TaskCompletionSource();
            (beta.BeforeTurn, beta.HandBackText, beta.Saying) = (hold.Task, () => answer, (_, _) => answer);
            var (asked, turns) = (beta.Turns.Count, alpha.Turns.Count);
            await Say(window, "session/" + talk.Session, "问一声。", ("ask", question));
            await Until(window, () => beta.Turns.Count > asked);
            alpha.Tools = [];
            hold.SetResult();
            await Until(window, () => alpha.Turns.Count == turns + 2);
            var came = alpha.Turns.Last().Input.Text;
            Assert.EndsWith("\n" + answer, came);
            return System.Text.RegularExpressions.Regex.Match(came.Split('\n')[0], "ask session \"([0-9]+)\"").Groups[1].Value;
        }

        var first = await Asks(new { role = "guest", companion = "c-2", text = First }, Wait);
        var second = await Asks(new { session = first, text = Then }, Quarter);
        Assert.All((string[])[Brisk, First, Wait], text => Assert.Contains(text, Given(beta)));
        Assert.EndsWith("\n" + Then, beta.Turns.Last().Input.Text);
        // Whoever looks at it is led back to what was said before.
        Assert.StartsWith($"session/{first}/", window.Open(new("session/" + second)).Snapshot!.Rows.Single(r => r.Id == "session/" + second).From!.Line);

        await Quit();
        window = await Open();
        await Asks(new { session = first, text = Rain }, Upstairs);
        Assert.All((string[])[Brisk, First, Wait, Then, Quarter], text => Assert.Contains(text, Given(beta)));

        await Asks(new { role = "guest", companion = "c-2", text = First }, "先开场。");
        Assert.Contains(Brisk, Given(beta));
        Assert.All((string[])[Wait, Then, Upstairs], text => Assert.DoesNotContain(text, Given(beta)));
    }
}
