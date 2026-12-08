using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>`Gate.Decide(Act)` over the one immutable record, where the gate's own cases (`PolicyTests`) do not reach: a pattern's glob that overruns applies only where its rule is stricter than allow,
/// and the work area is asked afresh at each evaluation.</summary>
public sealed class ActDecisionTests : IDisposable
{
    static readonly CancellationToken Ct = CancellationToken.None;
    const string Place = "machine/ws/repo", Overrun = "*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b";
    readonly Scratch s = new();

    public void Dispose() => s.Dispose();

    static Act Run(params string[] parts) => Act.Running("builder", Place, "line:l", [.. parts.Select(p => (IReadOnlyList<string>)p.Split(' ', StringSplitOptions.RemoveEmptyEntries))], cwd: "/copy", root: "/copy");

    Task Set(Gate gate, Effect effect, string pattern, string? resolver = null, string role = "*") =>
        gate.SetAsync(new Rule(role, Act.Run, pattern, "machine", null, effect, effect == Effect.Ask ? resolver ?? IReviews.Root : null, default, ""), s.Root, Ct);

    [Fact]
    public async Task A_glob_that_overruns_applies_only_where_its_rule_asks_root_or_denies()
    {
        var gate = s.Policy();
        var huge = "x " + new string('a', 60);
        await Set(gate, Effect.Ask, "x * !" + Overrun, "supervisor");
        Assert.Equal(Effect.Ask, gate.Decide(Run(huge)).Effect);   // an ask of a role would answer for root: it matches nothing, and root is asked as for any part nothing matches
        Assert.Equal(Decision.Unmatched, gate.Decide(Run(huge)).Reason);
        await Set(gate, Effect.Ask, "x * !" + Overrun);
        Assert.Equal((Effect.Ask, Decision.Matched), (gate.Decide(Run(huge)).Effect, gate.Decide(Run(huge)).Reason));
        await Set(gate, Effect.Deny, "x * !" + Overrun);
        Assert.Equal(Effect.Deny, gate.Decide(Run(huge)).Effect);
        var allowed = s.Policy();
        await Set(allowed, Effect.Allow, "x * !" + Overrun);
        Assert.Equal(Decision.Unmatched, allowed.Decide(Run(huge)).Reason);   // never where it passes
    }

    [Fact]
    public async Task The_work_area_is_asked_afresh_at_each_evaluation_so_a_link_changed_between_two_changes_the_decision()
    {
        var area = new Area();
        var gate = new Gate(s.Path, new FakeClock(), _ => true, area);
        await Set(gate, Effect.Allow, "cat {repo}/**");
        var act = Act.Running("builder", Place, "line:l", [["cat", "a.txt"]], cwd: "/copy", root: "/copy");
        Assert.Equal(Effect.Allow, gate.Decide(act).Effect);
        area.Out.Add("a.txt");   // the same held act, its word now led out of the copy: a link changed between the ask and its card
        Assert.Equal((Effect.Ask, IReviews.Root), (gate.Explain(act).Effect, gate.Explain(act).Resolver));
        Assert.Equal(Effect.Ask, gate.Decide(act).Effect);
        Assert.Equal(Effect.Ask, new Gate(s.Path, new FakeClock(), _ => true).Explain(act).Effect);   // a gate with no area places nothing
    }
}
