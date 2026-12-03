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

    static Decision Act(Gate gate, string act, string place = Place, string? role = null, params string[] paths) => gate.Decide(Call.Of(act, place, "agent-1", role, paths));

    static Decision Run(Gate gate, string role, string place, params Func<string, bool>[] parts) => gate.Decide(Call.Running(role, place, "line:l", parts));

    static Func<string, bool> Part(params string[] patterns) => p => patterns.Contains(p);

    static Rule Rule(string act, string place, Effect effect, string? resolver = null, string[]? paths = null, string role = "*", string? pattern = null) =>
        new(role, act, pattern, place, paths, effect, effect == Effect.Ask ? resolver ?? Gate.Owner : null, default, "");

    Task Set(Gate gate, Rule rule) => gate.SetAsync(rule, s.Owner, Ct);

    [Fact]
    public void The_starting_rules_reproduce_the_outcomes_an_act_passes_a_session_goes_to_the_supervisor_a_landing_of_the_declaration_to_the_owner_and_an_act_nobody_names_to_the_owner()
    {
        var work = s.Policy();
        Assert.Equal([Effect.Ask, Effect.Ask, Effect.Allow, Effect.Allow, Effect.Allow],
            [Act(work, "land", Place, null, "daoris.json").Effect, Act(work, "land", Place, null, "a.cs", "daoris.lock").Effect, Act(work, "land", Place, null, "a.cs").Effect, Act(work, "land", Place, null, "x/daoris.json").Effect, Act(work, "land").Effect]);
        var session = Act(work, "ask.part", Place, "builder");   // the seed names the role it was written for; any other role falls to the `*` allow
        Assert.Equal((Effect.Ask, "supervisor"), (session.Effect, session.Resolver));
        Assert.Equal(Effect.Allow, Act(work, "ask.part", Place, "assistant").Effect);

        foreach (var unknown in new[] { "work.done", "anything.else", "Land", "daoris:land" })   // a closed list: `*` allows none of them
        {
            var d = Act(work, unknown);
            Assert.Equal((Effect.Ask, Gate.Owner, Decision.Unknown), (d.Effect, d.Resolver, d.Reason));
        }
        Assert.False(File.Exists(Path.Combine(s.Path, "policy.json")));   // asking writes no policy

        Assert.Equal(Effect.Allow, Run(work, "builder", Place, Part("Read {repo}/**")).Effect);   // the builder's file tools in its copy, and its served tools
        Assert.Equal(Effect.Allow, Run(work, "builder", Place, Part("mcp__daoris__commit *"), Part("Edit {repo}/**")).Effect);
        string[] shell = ["Grep", "Glob", "ls", "ls {repo}/**", "git status * !--output* !--no-index"];
        Assert.Equal(Effect.Ask, Run(work, "builder", Place, Part(shell)).Effect);   // no shell, nor a search naming no place
        Assert.Equal(Effect.Ask, Run(work, "reader", Place, Part("Read {repo}/**")).Effect);   // a rule is its role's
    }

    [Fact]
    public async Task The_strictest_matching_rule_decides_whatever_its_place_act_or_paths_allow_then_ask_a_role_then_ask_the_owner_then_deny_and_a_narrow_rule_never_loosens_a_broad_one()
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

        var role = Act(work, "ask.part", "machine/a/x");
        Assert.Equal((Effect.Ask, "supervisor"), (role.Effect, role.Resolver));
        var owner = Act(work, "ask.part", "machine/a/b");
        Assert.Equal((Effect.Ask, Gate.Owner), (owner.Effect, owner.Resolver));   // the owner over a role
        var denied = Act(work, "ask.part", "machine/a/b/c/d");
        Assert.Equal((Effect.Deny, "machine/a/b/c"), (denied.Effect, denied.Rule!.Place));
        Assert.Equal(Effect.Ask, Act(work, "land", "machine/e").Effect);
        Assert.Equal(Effect.Allow, Act(work, "land", "machine/f").Effect);   // replaced, not stacked
        var land = Act(work, "land", "machine/g", null, "docs/a.md");
        Assert.Equal(Effect.Ask, land.Effect);
        Assert.Null(land.Rule!.Paths);
    }

    [Fact]
    public async Task A_rule_names_a_role_for_any_act_and_a_run_rule_applies_to_its_role_or_to_every_role_and_each_part_of_a_compound_takes_its_strictest_the_strictest_part_deciding()
    {
        var work = s.Policy();
        await Set(work, Rule("land", "machine/r", Effect.Ask, role: "builder"));
        await Set(work, Rule("ask.part", "machine/r", Effect.Deny, role: "reader"));
        Assert.Equal([Effect.Ask, Effect.Allow], [Act(work, "land", "machine/r", "builder").Effect, Act(work, "land", "machine/r", "reader").Effect]);
        Assert.Equal([Effect.Deny, Effect.Ask], [Act(work, "ask.part", "machine/r", "reader").Effect, Act(work, "ask.part", "machine/r", "builder").Effect]);

        await Set(work, Rule("run", "machine", Effect.Allow, role: "builder", pattern: "npm *"));
        await Set(work, Rule("run", "machine/ws", Effect.Ask, "supervisor", role: "builder", pattern: "npm publish *"));
        await Set(work, Rule("run", "machine/ws/repo", Effect.Ask, role: "builder", pattern: "npm publish --tag x"));
        await Set(work, Rule("run", "machine", Effect.Allow, pattern: "date"));   // any role

        Assert.Equal(Effect.Allow, Run(work, "builder", Place, Part("npm *")).Effect);
        var review = Run(work, "builder", Place, Part("npm *", "npm publish *"));   // both match: the stricter
        Assert.Equal((Effect.Ask, "supervisor"), (review.Effect, review.Resolver));
        Assert.Equal(Gate.Owner, Run(work, "builder", Place, Part("npm *", "npm publish *", "npm publish --tag x")).Resolver);
        Assert.Equal(Effect.Allow, Run(work, "builder", "machine/other", Part("npm *", "npm publish *")).Effect);   // a rule holds at its place and below
        Assert.Equal(Effect.Ask, Run(work, "builder", Place, Part("npm *"), Part("npm *", "npm publish *")).Effect);
        Assert.All(new[] { Run(work, "builder", Place, Part("npm *"), Part()), Run(work, "builder", Place), Run(work, "reader", Place, Part("npm *")) }, d => Assert.Equal((Effect.Ask, Gate.Owner), (d.Effect, d.Resolver)));   // a part nothing matches, a call that could not be lowered
        Assert.Equal((Effect.Allow, Effect.Allow), (Run(work, "reader", Place, Part("date")).Effect, Run(work, "builder", Place, Part("date")).Effect));
    }

    [Fact]
    public async Task A_run_rule_and_an_act_never_cross_a_catch_all_pattern_catches_no_act_and_the_star_act_passes_no_command()
    {
        var work = s.Policy();
        await Set(work, Rule("run", "machine", Effect.Ask, pattern: "*"));   // a pattern for every command
        Assert.Equal(Effect.Allow, Act(work, "land").Effect);   // the pattern `*` is no act's
        var named = Run(work, "builder", Place, p => p == "*");   // a tool named so is a run: the allow of the `*` act does not pass it
        Assert.Equal((Effect.Ask, Decision.Matched), (named.Effect, named.Reason));
        var other = Run(work, "reader", Place, p => p == "land");
        Assert.Equal((Effect.Ask, Decision.Unmatched, null), (other.Effect, other.Reason, other.Rule));
        await work.RemoveAsync("*", "*", null, "machine", null, s.Owner, Ct);
        var none = Act(work, "land");   // with no rule for acts an act is the owner's, and the pattern `*` is not one
        Assert.Equal((Effect.Ask, Decision.Unmatched), (none.Effect, none.Reason));
    }

    [Fact]
    public async Task A_rule_with_paths_applies_only_when_one_of_the_acts_paths_matches_a_renamed_file_under_both_names_and_a_match_that_overruns_applies_only_where_it_is_stricter_than_allow()
    {
        var work = s.Policy();
        Effect Land(string place, params string[] paths) => Act(work, "land", place, null, paths).Effect;
        await Set(work, Rule("land", "machine/p", Effect.Ask, "supervisor", [".\\canon\\**"]));   // paths are made forward-slashed and without a leading ./
        Assert.Equal([Effect.Ask, Effect.Allow, Effect.Allow], [Land("machine/p", "canon/x.md"), Land("machine/p", "src/x.cs"), Land("machine/p")]);
        Assert.Equal(Effect.Ask, Land("machine/p", "old/a.md", "canon/b.md"));   // a rename: the file under both names

        var huge = new string('a', 60);
        await Set(work, Rule("land", "machine/q", Effect.Deny, paths: [Overrun]));
        await Set(work, Rule("land", "machine/r", Effect.Allow, paths: [Overrun]));
        var stricter = Act(work, "land", "machine/q", null, huge);
        Assert.Equal((Effect.Deny, Overrun), (stricter.Effect, Assert.Single(stricter.Rule!.Paths!)));   // what cannot be read applies where its rule denies or asks the owner
        Assert.Null(Act(work, "land", "machine/r", null, huge).Rule!.Paths);   // never where it passes: it is no loosening

        async Task<string> Harness(Effect effect, string? resolver = null)
        {
            await Set(work, Rule("run", "machine/h" + effect, effect, resolver, role: "builder", pattern: "Edit {repo}/**"));
            var d = Run(work, "builder", "machine/h" + effect, _ => throw new RegexMatchTimeoutException());   // the ruler's own pattern overran
            return $"{d.Effect}:{d.Rule?.Effect}";
        }
        Assert.Equal(["Deny:Deny", "Ask:", "Ask:"], [await Harness(Effect.Deny), await Harness(Effect.Ask, "supervisor"), await Harness(Effect.Allow)]);   // an ask of a role does not answer for a call it could not read: the owner does
        await Assert.ThrowsAsync<AccessRefusedException>(() => Set(work, Rule("ask.part", "machine", Effect.Ask, paths: ["a"])));   // only a landing's rule names files
        await Assert.ThrowsAsync<AccessRefusedException>(() => Set(work, Rule("land", "machine", Effect.Ask, pattern: "a")));   // only a run's rule names a pattern
    }

    [Fact]
    public async Task A_deny_refuses_with_no_question_and_names_its_rule_while_root_is_never_refused_in_writing_over_it_or_removing_it()
    {
        var work = s.Policy();
        await Set(work, Rule("ask.part", "machine", Effect.Deny));
        var denied = Act(work, "ask.part");
        Assert.Equal((Effect.Deny, null, Decision.Matched), (denied.Effect, denied.Resolver, denied.Reason));
        Assert.Equal(Effect.Deny, Act(work, "ask.part", "machine/x", "builder").Effect);   // a `*` role

        await Set(work, Rule("ask.part", "machine", Effect.Allow));   // root's press over it
        Assert.Equal(Effect.Allow, Act(work, "ask.part").Effect);
        await Set(work, Rule("ask.part", "machine", Effect.Deny));
        await work.RemoveAsync("*", "ask.part", null, "machine", null, s.Owner, Ct);   // and its removal
        Assert.Equal(Effect.Allow, Act(work, "ask.part").Effect);   // the `*` rule applies again
    }

    [Fact]
    public async Task Each_decision_but_a_plain_allow_of_a_run_is_one_decided_fact_and_an_explanation_writes_none()
    {
        var work = s.Policy();
        await Set(work, Rule("run", "machine", Effect.Deny, pattern: "rm *"));
        work.Explain(Call.Of("land", Place, "a"));
        Assert.Equal(0, Said(s, "decided"));
        Act(work, "land", Place, "builder", "a.cs");   // an allow of an act is a decision
        Run(work, "builder", Place, Part("Read {repo}/**"));   // a plain allow of a run is not
        Run(work, "builder", Place, Part("rm *"));
        Act(work, "work.done");
        var decided = Decided(s);
        Assert.Equal(["land", "run", "work.done"], decided.Select(f => (string)f["verdict"]!["act"]!));
        Assert.Equal([("allow", "builder", "agent-1"), ("deny", "builder", "line:l")], decided.Take(2).Select(f => (((string)f["verdict"]!["effect"]!).ToLowerInvariant(), (string)f["verdict"]!["role"]!, (string)f["verdict"]!["actor"]!)));
        Assert.Equal(Decision.Unknown, (string)decided[2]["verdict"]!["reason"]!);
    }

    [Fact]
    public async Task An_old_policy_file_is_unreadable_so_every_call_goes_to_the_owner_never_loosened_to_the_starting_rules_until_root_writes_and_that_write_makes_the_starting_rules_real()
    {
        var old = """{"revision":3,"statements":[{"principal":"*","action":"daoris:line.land","resource":"machine","effect":"owner","made":"2026-01-01T00:00:00Z","by":"owner"}]}""";
        File.WriteAllText(Path.Combine(s.Path, "policy.json"), old);
        var work = s.Policy();
        var land = Act(work, "land", Place, null, "a.cs");   // the starting rules would pass it
        Assert.Equal((Effect.Ask, Gate.Owner, Decision.Unreadable), (land.Effect, land.Resolver, land.Reason));
        Assert.Equal(Gate.Owner, Run(work, "builder", Place, Part("Read {repo}/**")).Resolver);
        Assert.Equal(1, Said(s, "policy.unreadable"));
        Assert.Equal((false, true), (work.Standing().Readable, work.Standing().Old));   // unreadable, and root's next write replaces it
        Run(work, "builder", Place, Part("Read {repo}/**"));
        Assert.Equal(old, File.ReadAllText(Path.Combine(s.Path, "policy.json")));   // a use never overwrites it

        await Set(work, Rule("ask.part", "machine/x", Effect.Deny));   // root's first write: the starting rules plus this
        Assert.Equal(Effect.Allow, Act(work, "land", Place, null, "a.cs").Effect);
        Assert.Equal(Effect.Allow, Run(work, "builder", Place, Part("Read {repo}/**")).Effect);
        Assert.Equal(Effect.Deny, Act(work, "ask.part", "machine/x").Effect);
        Assert.Contains(Rules(s), r => (string)r["act"]! == "land" && r["paths"] is not null);
        Assert.Equal(1, Said(s, "policy.restored"));
    }

    [Fact]
    public async Task A_denied_part_denies_a_compound_command_whatever_the_other_parts_match_or_miss()
    {
        var work = s.Policy();
        await Set(work, Rule("run", "machine", Effect.Deny, pattern: "rm *"));
        await Set(work, Rule("run", "machine", Effect.Allow, pattern: "ls"));
        Assert.Equal(Effect.Deny, Run(work, "builder", Place, Part("rm *"), Part("unknown")).Effect);   // a part nothing matches
        Assert.Equal(Effect.Deny, Run(work, "builder", Place, Part("ls"), Part("rm *")).Effect);
        Func<int> uses =() => work.Standing().Rules.Single(x => x.Pattern == "ls").Uses;
        Assert.Equal(0, uses());   // a denied call counts no use of a rule that matched one of its parts
        Assert.Equal(Effect.Allow, Run(work, "builder", Place, Part("ls")).Effect);
        Assert.Equal(1, uses());
    }

    [Fact]
    public async Task A_decision_acted_on_again_under_the_same_subject_and_rule_is_one_fact_and_a_changed_rule_or_a_new_subject_is_another_and_decided_facts_stay_out_of_the_rules_log()
    {
        var work = s.Policy();
        await Set(work, Rule("land", "machine", Effect.Ask, "supervisor"));
        var call = Call.Of("land", Place, "line:l", "builder", ["a.cs"]);
        work.Decide(call, "run1/c1");
        work.Decide(call, "run1/c1");   // a recheck, a retry, a conflict answered
        Assert.Single(Decided(s));
        work.Decide(call, "run1/c2");
        await Set(work, Rule("land", "machine", Effect.Ask));
        work.Decide(call, "run1/c2");
        Assert.Equal(["run1/c1", "run1/c2", "run1/c2"], Decided(s).Select(f => (string)f["verdict"]!["subject"]!));
        Assert.DoesNotContain(File.ReadAllLines(Path.Combine(s.Path, "rules.jsonl")), l => l.Contains("\"type\":\"decided\""));
    }

    [Theory]
    [InlineData("""{"revision":1,"rules":[null]}""")]
    [InlineData("""{"revision":1,"rules":[{"act":"*","place":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // no role
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"nonsense","place":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // an unknown act
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"*","place":"machine","effect":"ask","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // an ask names its resolver
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"*","place":"machine","effect":"ask","resolver":"deny","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // a reserved resolver
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"run","place":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // a run names its pattern
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"*","place":"machine","effect":"sometimes","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]
    [InlineData("""{"revision":1,"rules":[{"role":"*","act":"*","place":"machine","effect":9,"made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]
    [InlineData("null")]
    [InlineData("{ not json")]
    public void An_unreadable_policy_puts_every_act_and_command_to_the_owner_says_so_once_never_throws_and_never_falls_back_to_its_spare_or_the_old_file(string text)
    {
        File.WriteAllText(Path.Combine(s.Path, "policy.json.spare"), """{"revision":1,"rules":[]}""");
        File.WriteAllText(Path.Combine(s.Path, "policy.json"), text);
        var work = s.Policy();
        Assert.Equal([Effect.Ask, Effect.Ask, Effect.Ask], [Act(work, "ask.part").Effect, Act(work, "land").Effect, Run(work, "builder", Place, Part("Read {repo}/**")).Effect]);
        Assert.Equal(1, Said(s, "policy.unreadable"));
        File.WriteAllText(Path.Combine(s.Path, "policy.json"), """{"revision":2,"rules":[{"role":"*","act":"*","place":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"owner"}]}""");
        Assert.Equal(Effect.Allow, Act(work, "ask.part").Effect);   // mended by hand: read at once
        Assert.Equal(1, Said(s, "policy.restored"));
        File.Delete(Path.Combine(s.Path, "policy.json"));
        Assert.Equal(Decision.Unreadable, Act(s.Policy(), "ask.part").Reason);   // a spare without its policy is not the policy either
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
        Assert.Equal(Effect.Allow, Act(work, "land").Effect);   // nothing written

        await work.SetAsync(made, s.Owner, Ct);
        Assert.Equal(Effect.Ask, Act(work, "land").Effect);   // at once, with no accept
        var written = Rules(s);
        var stored = written.Single(r => (string)r["act"]! == "land" && r["paths"] is null);
        Assert.Equal(s.Owner.Id, (string)stored["by"]!);
        Assert.Contains(written, r => (string)r["act"]! == "ask.part");   // the first write wrote the starting rules out
        Assert.Contains(written, r => (string)r["act"]! == "*");

        await work.SetAsync(made with { Resolver = "supervisor" }, s.Owner, Ct);
        Assert.Equal("supervisor", Act(work, "land").Resolver);
        Assert.Single(Rules(s), r => (string)r["act"]! == "land" && r["paths"] is null);   // replaced, not added
        await work.RemoveAsync("*", "land", null, "machine", null, s.Owner, Ct);
        Assert.Equal(Effect.Allow, Act(work, "land").Effect);   // gone, and `*` applies again
        await Assert.ThrowsAsync<AccessRefusedException>(() => work.RemoveAsync("*", "land", null, "machine", null, s.Owner, Ct));   // nothing there
        await work.RemoveAsync("*", "*", null, "machine", null, s.Owner, Ct);   // the starting rules are root's to delete like any
        Assert.Equal(Effect.Ask, Act(work, "ask.part").Effect);

        var facts = Facts(s);
        Assert.Equal(["rule.made", "rule.changed", "rule.removed", "rule.removed"], facts.Select(f => (string)f["type"]!));
        Assert.Equal(s.Owner.Id, (string)facts[0]["by"]!);
        Assert.Equal((Gate.Owner, "supervisor"), ((string)facts[1]["old"]!["resolver"]!, (string)facts[1]["new"]!["resolver"]!));   // the old and the new rule

        foreach (var bad in new[]
        {
            made with { Act = "nonsense" }, made with { Role = " " }, made with { Place = " " },
            made with { Resolver = null }, made with { Resolver = "deny" }, made with { Resolver = "allow" }, made with { Effect = (Effect)7 }, made with { Paths = ["a"], Act = "ask.part" }, made with { Act = "run" }, Rule("run", "machine", Effect.Ask, pattern: " "),
        })
            await Assert.ThrowsAsync<AccessRefusedException>(() => work.SetAsync(bad, s.Owner, Ct));
    }

    [Fact]
    public async Task A_rule_written_again_under_its_key_starts_its_uses_afresh_the_ones_counted_in_memory_included()
    {
        var clock = new FakeClock();
        var work = s.Policy(clock);
        await Set(work, Rule("run", "machine", Effect.Allow, role: "builder", pattern: "make *"));
        Run(work, "builder", Place, Part("make *"));   // counted in memory: the first write was within the minute
        Run(work, "builder", Place, Part("make *"));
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
