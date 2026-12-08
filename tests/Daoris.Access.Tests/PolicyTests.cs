using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>The one gate (D394, D396): rules, one evaluation, one write path, one ledger.</summary>
public sealed class PolicyTests : IDisposable
{
    static readonly CancellationToken Ct = CancellationToken.None;
    readonly Scratch s = new();

    public void Dispose() => s.Dispose();
    const string Place = "machine/ws/repo", Overrun = "*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b";

    static Decision Acted(Gate gate, string act, string place = Place, string? role = null, params string[] paths) => gate.Decide(Act.Of(act, place, "agent-1", role, paths));

    /// <summary>A command asked by a role: each string is one simple command, its words split at spaces (an empty one is an empty argv); none is a command that could not be lowered.</summary>
    static Decision Run(Gate gate, string role, string place, params string[] commands) =>
        gate.Decide(Act.Running(role, place, "line:l", [.. commands.Select(c => (IReadOnlyList<string>)c.Split(' ', StringSplitOptions.RemoveEmptyEntries))], cwd: "/copy", root: "/copy"));

    static Rule Rule(string act, string place, Effect effect, string? resolver = null, string[]? paths = null, string role = "*", string? pattern = null) =>
        new(role, act, pattern, place, paths, effect, effect == Effect.Ask ? resolver ?? IReviews.Root : null, default, "");

    Task Set(Gate gate, Rule rule) => gate.SetAsync(rule, s.Root, Ct);

    [Fact]
    public void The_starting_rules_reproduce_the_outcomes_an_act_passes_a_session_goes_to_the_supervisor_a_landing_of_the_declaration_to_root_and_an_act_nobody_names_to_root()
    {
        var work = s.Policy();
        Assert.Equal([Effect.Ask, Effect.Ask, Effect.Ask, Effect.Ask, Effect.Ask, Effect.Ask, Effect.Allow, Effect.Allow, Effect.Allow],
            [Acted(work, "land", Place, null, "sub/.claude/settings.json").Effect, Acted(work, "land", Place, null, ".claude/settings.json").Effect, Acted(work, "land", Place, null, "x.cs", ".codex/config.toml").Effect, Acted(work, "land", Place, null, ".mcp.json").Effect,
             Acted(work, "land", Place, null, "daoris.json").Effect, Acted(work, "land", Place, null, "a.cs", "daoris.lock").Effect, Acted(work, "land", Place, null, "a.cs").Effect, Acted(work, "land", Place, null, "x/daoris.json").Effect, Acted(work, "land").Effect]);
        var session = Acted(work, "ask.part", Place, "builder");   // the seed names the role it was written for; any other role falls to the `*` allow
        Assert.Equal((Effect.Ask, "supervisor"), (session.Effect, session.Resolver));
        Assert.Equal(Effect.Allow, Acted(work, "ask.part", Place, "assistant").Effect);

        foreach (var unknown in new[] { "work.done", "anything.else", "Land", "daoris:land" })   // a closed list: `*` allows none of them
        {
            var d = Acted(work, unknown);
            Assert.Equal((Effect.Ask, IReviews.Root, Decision.Unknown), (d.Effect, d.Resolver, d.Reason));
        }
        Assert.False(File.Exists(Path.Combine(s.Path, "policy.json")));   // asking writes no policy

        Assert.Equal(Effect.Allow, Run(work, "builder", Place, "Read a.cs").Effect);   // the builder's file tools in its copy, and its served tools
        Assert.Equal(Effect.Allow, Run(work, "builder", Place, "mcp__daoris__commit x", "Edit a.cs").Effect);
        string[] shell = ["Grep", "Glob", "ls", "ls a.cs", "pwd"];
        Assert.Equal(Effect.Ask, Run(work, "builder", Place, shell).Effect);   // no shell, nor a search naming no place
        Assert.Equal(Effect.Ask, Run(work, "reader", Place, "Read a.cs").Effect);   // a rule is its role's
    }

    [Fact]
    public async Task The_strictest_matching_rule_decides_whatever_its_place_act_or_paths_allow_then_ask_a_role_then_ask_root_then_deny_and_a_narrow_rule_never_loosens_a_broad_one()
    {
        var work = s.Policy();
        await Set(work, Rule("ask.part", "machine/a", Effect.Ask, "supervisor"));
        await Set(work, Rule("ask.part", "machine/a/b", Effect.Ask));
        await Set(work, Rule("ask.part", "machine/a/b/c", Effect.Deny));
        await Set(work, Rule("ask.part", "machine/a/b/c/d", Effect.Allow));   // narrower: no loosening
        await Set(work, Rule("land", "machine/e", Effect.Allow));   // an exact act does not beat `*`
        await Set(work, Rule("*", "machine/e", Effect.Ask));
        await Set(work, Rule("land", "machine/f", Effect.Ask));
        await Set(work, Rule("land", "machine/f", Effect.Allow));   // the same key again replaces
        await Set(work, Rule("land", "machine/g", Effect.Ask));
        await Set(work, Rule("land", "machine/g", Effect.Allow, paths: ["docs/**"]));   // paths do not beat a pathless rule

        var role = Acted(work, "ask.part", "machine/a/x");
        Assert.Equal((Effect.Ask, "supervisor"), (role.Effect, role.Resolver));
        var root = Acted(work, "ask.part", "machine/a/b");
        Assert.Equal((Effect.Ask, IReviews.Root), (root.Effect, root.Resolver));   // root over a role
        var denied = Acted(work, "ask.part", "machine/a/b/c/d");
        Assert.Equal((Effect.Deny, "machine/a/b/c"), (denied.Effect, denied.Rule!.Place));
        Assert.Equal(Effect.Ask, Acted(work, "land", "machine/e").Effect);
        Assert.Equal(Effect.Allow, Acted(work, "land", "machine/f").Effect);   // replaced, not stacked
        var land = Acted(work, "land", "machine/g", null, "docs/a.md");
        Assert.Equal(Effect.Ask, land.Effect);
        Assert.Null(land.Rule!.Paths);
    }

    [Fact]
    public async Task A_rule_names_a_role_for_any_act_and_a_run_rule_applies_to_its_role_or_to_every_role_and_each_part_of_a_compound_takes_its_strictest_the_strictest_part_deciding()
    {
        var work = s.Policy();
        await Set(work, Rule("land", "machine/r", Effect.Ask, role: "builder"));
        await Set(work, Rule("ask.part", "machine/r", Effect.Deny, role: "reader"));
        Assert.Equal([Effect.Ask, Effect.Allow], [Acted(work, "land", "machine/r", "builder").Effect, Acted(work, "land", "machine/r", "reader").Effect]);
        Assert.Equal([Effect.Deny, Effect.Ask], [Acted(work, "ask.part", "machine/r", "reader").Effect, Acted(work, "ask.part", "machine/r", "builder").Effect]);

        await Set(work, Rule("run", "machine", Effect.Allow, role: "builder", pattern: "npm *"));
        await Set(work, Rule("run", "machine/ws", Effect.Ask, "supervisor", role: "builder", pattern: "npm publish *"));
        await Set(work, Rule("run", "machine/ws/repo", Effect.Ask, role: "builder", pattern: "npm publish --tag x"));
        await Set(work, Rule("run", "machine", Effect.Allow, pattern: "date"));   // any role

        Assert.Equal(Effect.Allow, Run(work, "builder", Place, "npm test").Effect);
        var review = Run(work, "builder", Place, "npm publish");   // both match: the stricter
        Assert.Equal((Effect.Ask, "supervisor"), (review.Effect, review.Resolver));
        Assert.Equal(IReviews.Root, Run(work, "builder", Place, "npm publish --tag x").Resolver);
        Assert.Equal(Effect.Allow, Run(work, "builder", "machine/other", "npm publish").Effect);   // a rule holds at its place and below
        Assert.Equal(Effect.Ask, Run(work, "builder", Place, "npm test", "npm publish").Effect);
        Assert.All(new[] { Run(work, "builder", Place, "npm test", ""), Run(work, "builder", Place), Run(work, "reader", Place, "npm test") }, d => Assert.Equal((Effect.Ask, IReviews.Root), (d.Effect, d.Resolver)));   // a part nothing matches, a call that could not be lowered
        Assert.Equal((Effect.Allow, Effect.Allow), (Run(work, "reader", Place, "date").Effect, Run(work, "builder", Place, "date").Effect));
    }

    [Fact]
    public async Task A_run_rule_and_an_act_never_cross_a_catch_all_pattern_catches_no_act_and_the_star_act_passes_no_command()
    {
        var work = s.Policy();
        await Set(work, Rule("run", "machine", Effect.Ask, pattern: "*"));   // a pattern for every command
        Assert.Equal(Effect.Allow, Acted(work, "land").Effect);   // the pattern `*` is no act's
        var named = Run(work, "builder", Place, "*");   // a tool named so is a run: the allow of the `*` act does not pass it, and a bare star matches no command
        Assert.Equal((Effect.Ask, Decision.Unmatched), (named.Effect, named.Reason));
        var other = Run(work, "reader", Place, "land");
        Assert.Equal((Effect.Ask, Decision.Unmatched, null), (other.Effect, other.Reason, other.Rule));
        await work.RemoveAsync("*", "*", null, "machine", null, s.Root, Ct);
        var none = Acted(work, "land");   // with no rule for acts an act is root's, and the pattern `*` is not one
        Assert.Equal((Effect.Ask, Decision.Unmatched), (none.Effect, none.Reason));
    }

    [Fact]
    public async Task A_rule_with_paths_applies_only_when_one_of_the_acts_paths_matches_a_renamed_file_under_both_names_and_a_match_that_overruns_applies_only_where_it_is_stricter_than_allow()
    {
        var work = s.Policy();
        Effect Land(string place, params string[] paths) => Acted(work, "land", place, null, paths).Effect;
        await Set(work, Rule("land", "machine/p", Effect.Ask, "supervisor", [".\\canon\\**"]));   // paths are made forward-slashed and without a leading ./
        Assert.Equal([Effect.Ask, Effect.Allow, Effect.Allow], [Land("machine/p", "canon/x.md"), Land("machine/p", "src/x.cs"), Land("machine/p")]);
        Assert.Equal(Effect.Ask, Land("machine/p", "old/a.md", "canon/b.md"));   // a rename: the file under both names

        var huge = new string('a', 60);
        await Set(work, Rule("land", "machine/q", Effect.Deny, paths: [Overrun]));
        await Set(work, Rule("land", "machine/r", Effect.Allow, paths: [Overrun]));
        var stricter = Acted(work, "land", "machine/q", null, huge);
        Assert.Equal((Effect.Deny, Overrun), (stricter.Effect, Assert.Single(stricter.Rule!.Paths!)));   // what cannot be read applies where its rule denies or asks root
        Assert.Null(Acted(work, "land", "machine/r", null, huge).Rule!.Paths);   // never where it passes: it is no loosening

        await Set(work, Rule("run", "machine/h", Effect.Allow, role: "builder", pattern: "x * !" + Overrun));
        Assert.Equal(Effect.Ask, Run(work, "builder", "machine/h", "x " + huge).Effect);   // a pattern that overran passes nothing either
        await Assert.ThrowsAsync<AccessRefusedException>(() => Set(work, Rule("ask.part", "machine", Effect.Ask, paths: ["a"])));   // only a landing's rule names files
        await Assert.ThrowsAsync<AccessRefusedException>(() => Set(work, Rule("land", "machine", Effect.Ask, pattern: "a")));   // only a run's rule names a pattern
    }

    [Fact]
    public async Task A_deny_refuses_with_no_question_and_names_its_rule()
    {
        var work = s.Policy();
        await Set(work, Rule("ask.part", "machine", Effect.Deny));
        var denied = Acted(work, "ask.part");
        Assert.Equal((Effect.Deny, null, Decision.Matched), (denied.Effect, denied.Resolver, denied.Reason));
        Assert.Equal(Effect.Deny, Acted(work, "ask.part", "machine/x", "builder").Effect);   // a `*` role
    }

    [Fact]
    public async Task Each_decision_but_a_plain_allow_of_a_run_is_one_decided_fact_and_an_explanation_writes_none()
    {
        var work = s.Policy();
        await Set(work, Rule("run", "machine", Effect.Deny, pattern: "rm *"));
        work.Explain(Act.Of("land", Place, "a"));
        Assert.Equal(0, Said(s, "decided"));
        Acted(work, "land", Place, "builder", "a.cs");   // an allow of an act is a decision
        Run(work, "builder", Place, "Read a.cs");   // a plain allow of a run is not
        Run(work, "builder", Place, "rm x");
        Acted(work, "work.done");
        var decided = Decided(s);
        Assert.Equal(["land", "run", "work.done"], decided.Select(f => (string)f["verdict"]!["act"]!));
        Assert.Equal([("allow", "builder", "agent-1"), ("deny", "builder", "line:l")], decided.Take(2).Select(f => (((string)f["verdict"]!["effect"]!).ToLowerInvariant(), (string)f["verdict"]!["role"]!, (string)f["verdict"]!["actor"]!)));
        Assert.Equal(Decision.Unknown, (string)decided[2]["verdict"]!["reason"]!);
    }

    [Fact]
    public async Task A_denied_part_denies_a_compound_command_whatever_the_other_parts_match_or_miss()
    {
        var work = s.Policy();
        await Set(work, Rule("run", "machine", Effect.Deny, pattern: "rm *"));
        await Set(work, Rule("run", "machine", Effect.Allow, pattern: "ls"));
        Assert.Equal(Effect.Deny, Run(work, "builder", Place, "rm x", "unknown").Effect);   // a part nothing matches
        Assert.Equal(Effect.Deny, Run(work, "builder", Place, "ls", "rm x").Effect);
        Func<int> uses =() => work.Standing().Rules.Single(x => x.Pattern == "ls").Uses;
        Assert.Equal(0, uses());   // a denied call counts no use of a rule that matched one of its parts
        Assert.Equal(Effect.Allow, Run(work, "builder", Place, "ls").Effect);
        Assert.Equal(1, uses());
    }

    [Fact]
    public async Task A_decision_acted_on_again_under_the_same_subject_and_rule_is_one_fact_and_a_changed_rule_or_a_new_subject_is_another_and_decided_facts_stay_out_of_the_rules_log()
    {
        var work = s.Policy();
        await Set(work, Rule("land", "machine", Effect.Ask, "supervisor"));
        var call = Act.Of("land", Place, "line:l", "builder", ["a.cs"]);
        work.Decide(call, "run1/c1", again: true);
        work.Decide(call, "run1/c1", again: true);   // a recheck, a retry, a conflict answered
        Assert.Single(Decided(s));
        work.Decide(call, "run1/c2", again: true);
        await Set(work, Rule("land", "machine", Effect.Ask));
        work.Decide(call, "run1/c2", again: true);
        Assert.Equal(["run1/c1", "run1/c2", "run1/c2"], Decided(s).Select(f => (string)f["verdict"]!["subject"]!));
        Assert.DoesNotContain(File.ReadAllLines(Path.Combine(s.Path, "rules.jsonl")), l => l.Contains("\"type\":\"decided\""));
    }

    [Fact]
    public void A_call_decided_under_a_subject_of_its_own_is_written_and_nothing_of_it_is_kept_so_the_gate_does_not_grow_with_every_ask()
    {
        var work = s.Policy();
        var agent = s.Actors.Mint(ActorKind.Agent, null, new ActorScope("builder"));
        var call = Act.Of("land", Place, agent.Id, "builder", ["daoris.json"]);   // root's to answer: written each time it is decided
        foreach (var ask in new[] { "builder:ask-1", "builder:ask-2", "builder:ask-3" }) work.Decide(agent, call, ask);
        Assert.Equal(["builder:ask-1", "builder:ask-2", "builder:ask-3"], Decided(s).Select(f => (string)f["verdict"]!["subject"]!));
        Assert.Equal(0, work.Told);   // an ask's subject is never decided again: nothing is held to know it
        work.Decide(call, "run1/c1", again: true);
        Assert.Equal(1, work.Told);   // a landing's recheck is
    }

    [Theory]
    [InlineData("""{"revision":1,"rules":[null]}""")]
    [InlineData("""{"revision":1,"rules":[{"act":"*","place":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"root"}]}""")]   // no role
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"nonsense","place":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"root"}]}""")]   // an unknown act
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"*","place":"machine","effect":"ask","made":"2026-01-01T00:00:00Z","by":"root"}]}""")]   // an ask names its resolver
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"*","place":"machine","effect":"ask","resolver":"deny","made":"2026-01-01T00:00:00Z","by":"root"}]}""")]   // a reserved resolver
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"run","place":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"root"}]}""")]   // a run names its pattern
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"*","place":"machine","effect":"sometimes","made":"2026-01-01T00:00:00Z","by":"root"}]}""")]
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"*","place":"machine","effect":9,"made":"2026-01-01T00:00:00Z","by":"root"}]}""")]
    [InlineData("""{"revision":3,"statements":[]}""")]   // the old shape is no starting rules and no policy: it is read as nothing, like any file of no shape
    [InlineData("null")]
    [InlineData("{ not json")]
    public void An_unreadable_policy_puts_every_act_and_command_to_root_says_so_once_never_throws_and_never_falls_back_to_its_spare_or_the_old_file(string text)
    {
        File.WriteAllText(Path.Combine(s.Path, "policy.json.spare"), """{"revision":1,"rules":[]}""");
        File.WriteAllText(Path.Combine(s.Path, "policy.json"), text);
        var work = s.Policy();
        Assert.Equal([Effect.Ask, Effect.Ask, Effect.Ask], [Acted(work, "ask.part").Effect, Acted(work, "land").Effect, Run(work, "builder", Place, "Read a.cs").Effect]);
        Assert.Equal(1, Said(s, "policy.unreadable"));
        File.WriteAllText(Path.Combine(s.Path, "policy.json"), """{"revision":2,"rules":[{"role":"*","act":"*","place":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"root"}]}""");
        Assert.Equal(Effect.Allow, Acted(work, "ask.part").Effect);   // mended by hand: read at once
        Assert.Equal(1, Said(s, "policy.restored"));
        File.Delete(Path.Combine(s.Path, "policy.json"));
        Assert.Equal(Decision.Unreadable, Acted(s.Policy(), "ask.part").Reason);   // a spare without its policy is not the policy either
    }

    [Fact]
    public async Task A_decision_made_while_the_policy_is_being_written_sees_the_policy_whole_never_unreadable()
    {
        var work = s.Policy();
        await Set(work, Rule("ask.part", "machine", Effect.Allow));
        using var stop = new CancellationTokenSource();
        var deciding = Task.Run(() =>
        {
            var asked = 0;
            while (!stop.IsCancellationRequested && asked < 200_000) { if (Acted(work, "ask.part").Effect != Effect.Allow) return (Exception?)new InvalidOperationException("an ask met the policy mid write"); asked++; }
            return null;
        });
        for (var i = 0; i < 300 && !deciding.IsCompleted; i++) await Set(work, Rule("land", $"machine/w{i}", Effect.Allow));   // each write replaces the file under the readers
        stop.Cancel();

        Assert.Null(await deciding);
        Assert.Equal(0, Said(s, "policy.unreadable"));
    }

    [Fact]
    public async Task Root_writes_a_rule_at_once_the_same_key_replaces_it_afresh_each_write_is_a_fact_naming_its_maker_and_a_channel_that_is_not_root_changes_nothing()
    {
        var work = s.Policy();
        var agent = s.Actors.Mint(ActorKind.Agent, null, new ActorScope("builder"));
        var made = Rule("land", "machine", Effect.Ask);
        foreach (var channel in new[] { agent, Actor.Anonymous })
        {
            var refused = await Assert.ThrowsAsync<AccessRefusedException>(() => work.SetAsync(made, channel, Ct));
            Assert.Equal(Refusal.Permission, refused.Reason);
            await Assert.ThrowsAsync<AccessRefusedException>(() => work.RemoveAsync("*", "*", null, "machine", null, channel, Ct));
        }
        Assert.Equal(Effect.Allow, Acted(work, "land").Effect);   // nothing written

        await work.SetAsync(made, s.Root, Ct);
        Assert.Equal(Effect.Ask, Acted(work, "land").Effect);   // at once, with no accept
        var written = Rules(s);
        var stored = written.Single(r => (string)r["act"]! == "land" && r["paths"] is null);
        Assert.Equal(s.Root.Id, (string)stored["by"]!);
        Assert.Contains(written, r => (string)r["act"]! == "ask.part");   // the first write wrote the starting rules out
        Assert.Contains(written, r => (string)r["act"]! == "*");

        await work.SetAsync(made with { Resolver = "supervisor" }, s.Root, Ct);
        Assert.Equal("supervisor", Acted(work, "land").Resolver);
        Assert.Single(Rules(s), r => (string)r["act"]! == "land" && r["paths"] is null);   // replaced, not added
        await work.RemoveAsync("*", "land", null, "machine", null, s.Root, Ct);
        Assert.Equal(Effect.Allow, Acted(work, "land").Effect);   // gone, and `*` applies again
        await Assert.ThrowsAsync<AccessRefusedException>(() => work.RemoveAsync("*", "land", null, "machine", null, s.Root, Ct));   // nothing there
        await work.RemoveAsync("*", "*", null, "machine", null, s.Root, Ct);   // the starting rules are root's to delete like any
        Assert.Equal(Effect.Ask, Acted(work, "ask.part").Effect);

        var facts = Facts(s);
        Assert.Equal(["rule.made", "rule.changed", "rule.removed", "rule.removed"], facts.Select(f => (string)f["type"]!));
        Assert.Equal(s.Root.Id, (string)facts[0]["by"]!);
        Assert.Equal((IReviews.Root, "supervisor"), ((string)facts[1]["old"]!["resolver"]!, (string)facts[1]["new"]!["resolver"]!));   // the old and the new rule

        foreach (var bad in new[]
        {
            made with { Act = "nonsense" }, made with { Role = " " }, made with { Place = " " },
            made with { Resolver = null }, made with { Resolver = "deny" }, made with { Resolver = "allow" }, made with { Effect = (Effect)7 }, made with { Paths = ["a"], Act = "ask.part" }, made with { Act = "run" }, Rule("run", "machine", Effect.Ask, pattern: " "),
        })
            await Assert.ThrowsAsync<AccessRefusedException>(() => work.SetAsync(bad, s.Root, Ct));
    }

    [Fact]
    public async Task A_rule_written_again_under_its_key_starts_its_uses_afresh_the_ones_counted_in_memory_included()
    {
        var clock = new FakeClock();
        var work = s.Policy(clock);
        await Set(work, Rule("run", "machine", Effect.Allow, role: "builder", pattern: "make *"));
        Run(work, "builder", Place, "make x");   // counted in memory: the first write was within the minute
        Run(work, "builder", Place, "make x");
        Assert.Equal(2, work.Standing().Rules.Single(x => x.Pattern == "make *").Uses);

        await Set(work, Rule("run", "machine", Effect.Allow, role: "builder", pattern: "make *"));
        var again = work.Standing().Rules.Single(x => x.Pattern == "make *");
        Assert.Equal(0, again.Uses);
        Assert.Null(again.Used);
    }

    static List<JsonNode> Rules(Scratch s) => [.. JsonNode.Parse(File.ReadAllText(Path.Combine(s.Path, "policy.json")))!["rules"]!.AsArray().Select(r => r!)];

    static List<JsonNode> Facts(Scratch s, string prefix = "rule.", string log = "rules") =>
        File.Exists(Path.Combine(s.Path, log + ".jsonl")) ? [.. File.ReadAllLines(Path.Combine(s.Path, log + ".jsonl")).Select(l => JsonNode.Parse(l)!["fact"]!).Where(f => ((string)f["type"]!).StartsWith(prefix, StringComparison.Ordinal))] : [];

    static List<JsonNode> Decided(Scratch s) => Facts(s, "decided", "decided");

    static int Said(Scratch s, string type) => Facts(s, type, type == "decided" ? "decided" : "rules").Count;
}
