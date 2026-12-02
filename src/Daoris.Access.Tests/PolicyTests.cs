using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>The one policy (D394): statements, one evaluation, one write path.</summary>
public sealed class PolicyTests : IDisposable
{
    static readonly CancellationToken Ct = CancellationToken.None;
    readonly Scratch s = new();

    public void Dispose() => s.Dispose();
    const string Place = "machine/ws/repo", Overrun = "*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b";

    static Decision Act(Pdp work, string kind, string place = Place, params string[] paths) => work.Evaluate(Request.Act(kind, place, "agent-1", paths));

    static Decision Asked(Pdp work, string role, string place, params Func<string, bool>[] parts) => work.Evaluate(Request.Harness(role, place, "line:l", parts));

    static Func<string, bool> Part(params string[] patterns) => p => patterns.Contains(p);

    Task Set(Pdp work, string action, string place, Effect effect, string? reviewer = null, string[]? paths = null, string principal = "*") =>
        work.SetAsync(new Statement(principal, action, place, paths, effect, reviewer, default, ""), s.Owner, Ct);

    [Fact]
    public void The_starting_statements_reproduce_the_outcomes_an_act_passes_a_quest_goes_to_the_supervisor_a_landing_of_the_declaration_to_the_owner_and_an_action_nobody_names_to_the_owner()
    {
        var work = s.Policy();
        Assert.Equal(Effect.Allow, Act(work, "work.done").Effect);
        Assert.Equal([Effect.Owner, Effect.Owner, Effect.Allow, Effect.Allow, Effect.Allow],
            [Act(work, "line.land", Place, "daoris.json").Effect, Act(work, "line.land", Place, "a.cs", "daoris.lock").Effect, Act(work, "line.land", Place, "a.cs").Effect, Act(work, "line.land", Place, "x/daoris.json").Effect, Act(work, "line.land").Effect]);
        var publish = Act(work, "quest.publish");
        Assert.Equal((Effect.Review, "supervisor"), (publish.Effect, publish.Reviewer));

        foreach (var unknown in new[] { "anything.else", "Work.Done", "data.delete", "policy.change" })   // a closed list: `daoris:*` allows none of them
        {
            var d = Act(work, unknown);
            Assert.Equal((Effect.Owner, Decision.Unknown), (d.Effect, d.Reason));
        }
        Assert.False(File.Exists(Path.Combine(s.Path, "policy.json")));   // asking writes nothing

        Assert.Equal(Effect.Allow, Asked(work, "builder", Place, Part("Read {repo}/**")).Effect);   // the builder's file tools in its copy, and its served tools
        Assert.Equal(Effect.Allow, Asked(work, "builder", Place, Part("mcp__daoris__commit *"), Part("Edit {repo}/**")).Effect);
        string[] shell = ["Grep", "Glob", "ls", "ls {repo}/**", "git status * !--output* !--no-index"];
        Assert.Equal(Effect.Owner, Asked(work, "builder", Place, Part(shell)).Effect);   // no shell, nor a search naming no place
        Assert.Equal(Effect.Owner, Asked(work, "reader", Place, Part("Read {repo}/**")).Effect);   // a statement is its role's
    }

    [Fact]
    public async Task The_strictest_matching_statement_decides_whatever_its_place_kind_or_paths_so_a_narrow_statement_never_loosens_a_broad_one_and_the_decision_names_the_statement_that_decided()
    {
        var work = s.Policy();
        await Set(work, "daoris:spend.money", "machine", Effect.Owner);
        await Set(work, "daoris:spend.money", "machine/ws/repo", Effect.Allow);   // narrower: no loosening
        await Set(work, "daoris:spend.money", "machine/ws", Effect.Review, "supervisor");
        await Set(work, "daoris:release.start", "machine/a", Effect.Allow);       // an exact kind does not beat `*`
        await Set(work, "daoris:*", "machine/a", Effect.Owner);
        await Set(work, "daoris:work.accept", "machine/c", Effect.Owner);
        await Set(work, "daoris:work.accept", "machine/c", Effect.Allow);   // the same key again replaces
        await Set(work, "daoris:line.land", "machine/d", Effect.Owner);
        await Set(work, "daoris:line.land", "machine/d", Effect.Allow, paths: ["docs/**"]);   // paths do not beat a pathless statement

        var spend = Act(work, "spend.money");
        Assert.Equal((Effect.Owner, "machine"), (spend.Effect, spend.Statement!.Resource));
        Assert.Equal(Effect.Owner, Act(work, "spend.money", "machine/ws/other").Effect);
        Assert.Equal(Effect.Owner, Act(work, "release.start", "machine/a").Effect);
        Assert.Equal(Effect.Allow, Act(work, "release.start", "machine/b").Effect);
        Assert.Equal(Effect.Allow, Act(work, "work.accept", "machine/c").Effect);   // replaced, not stacked
        var land = Act(work, "line.land", "machine/d", "docs/a.md");
        Assert.Equal(Effect.Owner, land.Effect);
        Assert.Null(land.Statement!.Paths);
    }

    [Fact]
    public async Task A_harness_statement_applies_to_its_role_or_to_every_role_and_each_part_of_a_compound_takes_its_strictest_the_strictest_part_deciding()
    {
        var work = s.Policy();
        await Set(work, "npm *", "machine", Effect.Allow, principal: "builder");
        await Set(work, "npm publish *", "machine/ws", Effect.Review, "supervisor", principal: "builder");
        await Set(work, "npm publish --tag x", "machine/ws/repo", Effect.Owner, principal: "builder");
        await Set(work, "date", "machine", Effect.Allow);   // any role

        Assert.Equal(Effect.Allow, Asked(work, "builder", Place, Part("npm *")).Effect);
        var review = Asked(work, "builder", Place, Part("npm *", "npm publish *"));   // both match: the stricter
        Assert.Equal((Effect.Review, "supervisor"), (review.Effect, review.Reviewer));
        Assert.Equal(Effect.Owner, Asked(work, "builder", Place, Part("npm *", "npm publish *", "npm publish --tag x")).Effect);
        Assert.Equal(Effect.Allow, Asked(work, "builder", "machine/other", Part("npm *", "npm publish *")).Effect);   // a statement holds at its place and below
        Assert.Equal(Effect.Review, Asked(work, "builder", Place, Part("npm *"), Part("npm *", "npm publish *")).Effect);
        Assert.All(new[] { Asked(work, "builder", Place, Part("npm *"), Part()), Asked(work, "builder", Place), Asked(work, "reader", Place, Part("npm *")) }, d => Assert.Equal(Effect.Owner, d.Effect));   // a part nothing matches, an ask that could not be lowered, another role
        Assert.Equal((Effect.Allow, Effect.Allow), (Asked(work, "reader", Place, Part("date")).Effect, Asked(work, "builder", Place, Part("date")).Effect));
    }

    [Fact]
    public async Task A_daoris_act_and_a_harness_ask_never_cross_an_owners_star_pattern_catches_no_act_and_daoris_star_passes_no_command()
    {
        var work = s.Policy();
        await Set(work, "*", "machine", Effect.Owner);   // a harness pattern for every command
        Assert.Equal(Effect.Allow, Act(work, "work.done").Effect);   // the pattern `*` is no act's
        var named = Asked(work, "builder", Place, p => p == "daoris:*");   // a tool named so is a harness ask: the allow of `daoris:*` does not pass it
        Assert.Equal((Effect.Owner, Decision.Unmatched, null), (named.Effect, named.Reason, named.Statement));
        await work.RemoveAsync("*", "daoris:*", "machine", null, s.Owner, Ct);
        var none = Act(work, "work.done");   // with no statement for acts an act is the owner's, and the pattern `*` is not one
        Assert.Equal((Effect.Owner, Decision.Unmatched), (none.Effect, none.Reason));
    }

    [Fact]
    public async Task A_statement_with_paths_applies_only_when_one_of_the_acts_paths_matches_a_renamed_file_under_both_names_and_a_pattern_that_overruns_applies_only_where_it_is_stricter_than_allow()
    {
        var work = s.Policy();
        Effect Land(string place, params string[] paths) => Act(work, "line.land", place, paths).Effect;
        await Set(work, "daoris:line.land", "machine/p", Effect.Review, "supervisor", [".\\canon\\**"]);   // paths are made forward-slashed and without a leading ./
        Assert.Equal([Effect.Review, Effect.Allow, Effect.Allow], [Land("machine/p", "canon/x.md"), Land("machine/p", "src/x.cs"), Land("machine/p")]);
        Assert.Equal(Effect.Review, Land("machine/p", "old/a.md", "canon/b.md"));   // a rename: the file under both names

        var huge = new string('a', 60);
        await Set(work, "daoris:line.land", "machine/q", Effect.Owner, paths: [Overrun]);
        await Set(work, "daoris:line.land", "machine/r", Effect.Allow, paths: [Overrun]);
        var stricter = Act(work, "line.land", "machine/q", huge);
        Assert.Equal((Effect.Owner, Overrun), (stricter.Effect, Assert.Single(stricter.Statement!.Paths!)));   // what cannot be read applies where its statement holds
        Assert.Null(Act(work, "line.land", "machine/r", huge).Statement!.Paths);   // never where it passes: it is no loosening

        async Task<string> Harness(Effect effect, string? reviewer = null)
        {
            await Set(work, "Edit {repo}/**", "machine/h" + effect, effect, reviewer, principal: "builder");
            var d = Asked(work, "builder", "machine/h" + effect, _ => throw new RegexMatchTimeoutException());   // the ruler's own pattern overran
            return $"{d.Effect}:{d.Statement?.Effect}";
        }
        Assert.Equal(["Owner:Owner", "Review:Review", "Owner:"], [await Harness(Effect.Owner), await Harness(Effect.Review, "supervisor"), await Harness(Effect.Allow)]);
        await Assert.ThrowsAsync<AccessRefusedException>(() => Set(work, "daoris:work.done", "machine", Effect.Owner, paths: ["a"]));   // only a landing's statement names files
    }

    [Theory]
    [InlineData("""{"revision":1,"statements":[null]}""")]
    [InlineData("""{"revision":1,"statements":[{"action":"daoris:*","resource":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // no principal
    [InlineData("""{"revision":1,"statements":[{"principal":"*","action":"daoris:nonsense","resource":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // an unknown act
    [InlineData("""{"revision":1,"statements":[{"principal":"*","action":"daoris:*","resource":"machine","effect":"review","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]   // a review names its reviewer
    [InlineData("""{"revision":1,"statements":[{"principal":"*","action":"daoris:*","resource":"machine","effect":"sometimes","made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]
    [InlineData("""{"revision":1,"statements":[{"principal":"*","action":"daoris:*","resource":"machine","effect":9,"made":"2026-01-01T00:00:00Z","by":"owner"}]}""")]
    [InlineData("null")]
    [InlineData("{ not json")]
    public void An_unreadable_policy_puts_every_act_and_command_to_the_owner_says_so_once_never_throws_and_never_falls_back_to_its_spare_or_the_old_file(string text)
    {
        File.WriteAllText(Path.Combine(s.Path, "policy.json.spare"), """{"revision":1,"statements":[]}""");
        File.WriteAllText(Path.Combine(s.Path, "risk.json"), """{"revision":1,"rows":[],"rules":[]}""");   // the old file is never read
        File.WriteAllText(Path.Combine(s.Path, "policy.json"), text);
        var work = s.Policy();
        Assert.Equal([Effect.Owner, Effect.Owner, Effect.Owner], [Act(work, "work.done").Effect, Act(work, "line.land").Effect, Asked(work, "builder", Place, Part("Read {repo}/**")).Effect]);
        Assert.Equal(1, Said(s, "policy.unreadable"));
        File.WriteAllText(Path.Combine(s.Path, "policy.json"), """{"revision":2,"statements":[{"principal":"*","action":"daoris:*","resource":"machine","effect":"allow","made":"2026-01-01T00:00:00Z","by":"owner"}]}""");
        Assert.Equal(Effect.Allow, Act(work, "work.done").Effect);   // mended by hand: read at once
        Assert.Equal(1, Said(s, "policy.restored"));
        File.Delete(Path.Combine(s.Path, "policy.json"));
        Assert.Equal(Effect.Owner, Act(s.Policy(), "work.done").Effect);   // a spare without its policy is not the policy either
    }

    [Fact]
    public async Task Root_writes_a_statement_at_once_the_same_key_replaces_it_afresh_each_write_is_a_fact_naming_its_maker_and_a_channel_that_is_not_root_changes_nothing()
    {
        var work = s.Policy();
        var agent = s.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("builder"));
        var made = new Statement("*", "daoris:release.start", "machine", null, Effect.Owner, null, default, "");
        foreach (var channel in new[] { agent, Actor.Anonymous })
        {
            var refused = await Assert.ThrowsAsync<AccessRefusedException>(() => work.SetAsync(made, channel, Ct));
            Assert.Equal(Refusal.Channel, refused.Reason);
            await Assert.ThrowsAsync<AccessRefusedException>(() => work.RemoveAsync("*", "daoris:*", "machine", null, channel, Ct));
        }
        Assert.Equal(Effect.Allow, Act(work, "release.start").Effect);   // nothing written

        await work.SetAsync(made, s.Owner, Ct);
        Assert.Equal(Effect.Owner, Act(work, "release.start").Effect);   // at once, with no accept
        var written = Statements(s);
        var stored = written.Single(r => (string)r["action"]! == "daoris:release.start");
        Assert.Equal(s.Owner.Id, (string)stored["by"]!);
        Assert.Contains(written, r => (string)r["action"]! == "daoris:quest.publish");   // the first write wrote the starting statements out
        Assert.Contains(written, r => (string)r["action"]! == "daoris:*");

        await work.SetAsync(made with { Effect = Effect.Review, Reviewer = "supervisor" }, s.Owner, Ct);
        Assert.Equal(Effect.Review, Act(work, "release.start").Effect);
        Assert.Single(Statements(s), r => (string)r["action"]! == "daoris:release.start");   // replaced, not added
        await work.RemoveAsync("*", "daoris:release.start", "machine", null, s.Owner, Ct);
        Assert.Equal(Effect.Allow, Act(work, "release.start").Effect);   // gone, and `daoris:*` applies again
        await Assert.ThrowsAsync<AccessRefusedException>(() => work.RemoveAsync("*", "daoris:release.start", "machine", null, s.Owner, Ct));   // nothing there
        await work.RemoveAsync("*", "daoris:*", "machine", null, s.Owner, Ct);   // the starting statements are root's to delete like any
        Assert.Equal(Effect.Owner, Act(work, "work.done").Effect);

        var facts = Facts(s);
        Assert.Equal(["statement.made", "statement.changed", "statement.removed", "statement.removed"], facts.Select(f => (string)f["type"]!));
        Assert.Equal(s.Owner.Id, (string)facts[0]["by"]!);
        Assert.Equal(("owner", "review"), (((string)facts[1]["old"]!["effect"]!).ToLowerInvariant(), ((string)facts[1]["new"]!["effect"]!).ToLowerInvariant()));   // the old and the new statement

        foreach (var bad in new[]
        {
            made with { Action = "daoris:nonsense" }, made with { Principal = "builder" }, made with { Resource = " " },
            made with { Effect = Effect.Review, Reviewer = null }, made with { Effect = (Effect)7 }, made with { Paths = ["a"] }, new Statement("*", " ", "machine", null, Effect.Owner, null, default, ""),
        })
            await Assert.ThrowsAsync<AccessRefusedException>(() => work.SetAsync(bad, s.Owner, Ct));
    }

    [Fact]
    public async Task A_statement_written_again_under_its_key_starts_its_uses_afresh_the_ones_counted_in_memory_included()
    {
        var clock = new FakeClock();
        var work = s.Policy(clock);
        await Set(work, "make *", "machine", Effect.Allow, principal: "builder");
        Asked(work, "builder", Place, Part("make *"));   // counted in memory: the first write was within the minute
        Asked(work, "builder", Place, Part("make *"));
        Assert.Equal(2, work.Standing().Statements.Single(x => x.Action == "make *").Uses);

        await Set(work, "make *", "machine", Effect.Allow, principal: "builder");
        var again = work.Standing().Statements.Single(x => x.Action == "make *");
        Assert.Equal(0, again.Uses);
        Assert.Null(again.Used);
    }

    static List<JsonNode> Statements(Scratch s) => [.. JsonNode.Parse(File.ReadAllText(Path.Combine(s.Path, "policy.json")))!["statements"]!.AsArray().Select(r => r!)];

    static List<JsonNode> Facts(Scratch s) =>
        [.. File.ReadAllLines(Path.Combine(s.Path, "statements.jsonl")).Select(l => JsonNode.Parse(l)!["fact"]!).Where(f => ((string)f["type"]!).StartsWith("statement.", StringComparison.Ordinal))];

    static int Said(Scratch s, string type) =>
        File.ReadAllLines(Path.Combine(s.Path, "statements.jsonl")).Count(l => l.Contains($"\"type\":\"{type}\""));
}
