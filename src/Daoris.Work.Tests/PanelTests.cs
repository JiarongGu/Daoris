using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>A brainstorm (D387): the same words to each agent cast to the panel, one round, and the supervisor's synthesis of what they listed.</summary>
public class PanelTests
{
    static string Cast(string role, string place, string agent, string extra = "") =>
        $$"""{"role":"{{role}}","place":"{{place}}","agent":"{{agent}}","account":"any"{{extra}}}""";

    static Work Home(Scratch s, FakeClock clock, params string[] rows)
    {
        File.WriteAllText(Path.Combine(s.Path, "casting.json"), "{\"roles\":[" + string.Join(",", rows) + "]}");
        return s.Work(clock);
    }

    static Question Ask(FakeClock clock) =>
        new("line:l1:ask-1", "sonnet", "panel", false, "How should the cache be keyed?", "", "", "", "", clock.Now + TimeSpan.FromHours(1), "l1") { Place = "machine/ws/repo" };

    static string Ideas(params (string Idea, bool Reversible)[] ideas) =>
        "YES [" + string.Join(",", ideas.Select(i => $$"""{"idea":"{{i.Idea}}","reason":"it serves","effort":"small","risk":"low","reversible":{{(i.Reversible ? "true" : "false")}}}""")) + "]";

    static ScriptedInquirer Answering(Func<string, InquiryReply> by) => new(async (ask, started, _) => { await started("s-" + ask.Agent); return by(ask.Agent); });

    [Fact]
    public async Task Each_agent_cast_to_the_panel_answers_once_in_one_round_and_the_supervisor_synthesises_the_lists_that_read_anonymised()
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        var work = Home(s, clock, Cast("panel", "machine", "claude"), Cast("panel", "machine/ws", "claude", ",\"model\":\"opus\""), Cast("panel", "machine", "codex"),
            Cast("panel", "machine", "gemini"), Cast("panel", "machine", "qwen"), Cast("supervisor", "machine", "deepseek"));
        var inquirer = Answering(agent => agent switch
        {
            "claude" => new(Outcome.Pass, Ideas(("key by tree", true), ("key by path", true)), "opus", "", "s-claude"),
            "codex" => new(Outcome.Pass, Ideas(("drop the cache", false)), "gpt", "", "s-codex"),
            "gemini" => new(Outcome.Pass, """YES [{"idea":"half a proposal"}]""", "flash", "", "s-gemini"),   // a list that does not read
            "qwen" => new(Outcome.Refused, "", null, "no account is ready", null),
            _ => new(Outcome.Pass, "YES first P1 with P3; then P2, unverified", "ds", "", "s-deepseek"),
        });
        await using var running = new Running(work, inquirer, clock);

        var answer = await work.PanelAsync(Ask(clock), work.Asker(), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(["claude", "codex", "deepseek", "gemini", "qwen"], inquirer.Asked.Select(a => a.Agent).Order());   // one holder an agent, none moved up its line
        Assert.Equal("opus", inquirer.Asked.Single(a => a.Agent == "claude").Model);   // of an agent's rows, the narrowest
        Assert.All(inquirer.Asked.Where(a => a.Agent != "deepseek"), a => Assert.Equal(TimeSpan.FromMinutes(30), a.Deadline));   // one round, one deadline
        var synthesis = inquirer.Asked.Single(a => a.Agent == "deepseek").Prompt;
        Assert.Contains("P2: drop the cache", synthesis);
        Assert.Contains("hard to reverse", synthesis);
        Assert.DoesNotContain("P4", synthesis);   // the list that did not read is no proposal
        Assert.DoesNotContain("codex", synthesis);
        Assert.Equal((Outcome.Pass, "ds", 5), (answer.Outcome, answer.Tier, answer.Requests.Count));
        Assert.Contains("first P1 with P3", answer.Words);
        Assert.Contains("2 of 4", answer.Words);
        Assert.Contains("does not read", answer.Words);   // why one was left out, in its own words
    }

    [Theory]
    [InlineData("vacant")]   // nobody holds the supervisor's role: the list as it came, not synthesised
    [InlineData("silent")]   // no panel holder listed anything: nothing to synthesise
    [InlineData("uncast")]   // no panel is cast: refused at once, and nothing is asked
    public async Task A_round_nobody_synthesises_gives_the_builder_the_raw_list_and_one_with_nothing_listed_asks_no_synthesis(string how)
    {
        using var s = new Scratch();
        var clock = new FakeClock();
        string[] rows = how switch { "vacant" => [Cast("panel", "machine", "claude")], "uncast" => [Cast("supervisor", "machine", "deepseek")], _ => [Cast("panel", "machine", "claude"), Cast("supervisor", "machine", "deepseek")] };
        var work = Home(s, clock, rows);
        var inquirer = Answering(agent => new(Outcome.Pass, how == "silent" ? "NO nothing to add" : Ideas(("key by tree", true)), "opus", "", "s-" + agent));
        await using var running = new Running(work, inquirer, clock);

        var answer = await work.PanelAsync(Ask(clock), work.Asker(), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.DoesNotContain(inquirer.Asked, a => a.Agent == "deepseek");
        Assert.Contains(how switch { "vacant" => "not synthesised", "silent" => "0 of 1", _ => "no panel is cast here" }, answer.Words);
        Assert.Equal(how == "vacant", answer.Words.Contains("P1: key by tree", StringComparison.Ordinal));
        Assert.Equal(how == "uncast", !work.Bus.Journal().Any(p => p.Kind == "question.asked@1"));
    }
}
