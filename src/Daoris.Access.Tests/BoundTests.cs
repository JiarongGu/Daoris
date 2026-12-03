using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>A held act is decided as any act is, and one bound holds every write of a rule (D401), root being unrestricted by its attribute: a tightening passes for a holder of `grant` with no restriction of its own on it, a
/// loosening of a held act only where the writer holds that act, a loosening of a pattern act (`run`, `land`, `ask.part`) only where the writer is unrestricted for it.</summary>
public sealed class BoundTests : IDisposable
{
    static readonly CancellationToken Ct = CancellationToken.None;
    const string Repo = "machine/ws/repo";
    readonly Scratch s = new();

    public void Dispose() => s.Dispose();

    static Rule Make(string role, string act, string place, Effect effect, string? resolver = null, string? pattern = null, string[]? paths = null) =>
        new(role, act, pattern, place, paths, effect, effect == Effect.Ask ? resolver ?? IReviews.Root : null, default, "");

    Task Root(Gate gate, Rule rule) => gate.SetAsync(rule, s.Root, Ct);

    static async Task<Refusal> Refused(Task write) => (await Assert.ThrowsAsync<AccessRefusedException>(() => write)).Reason;

    Actor Agent(string role) => s.Actors.Mint(ActorKind.Agent, null, new ActorScope(role));

    /// <summary>The writer, a role with `grant` everywhere, and what other roles are held to.</summary>
    async Task<(Gate Gate, Actor Writer)> Writer()
    {
        var gate = s.Policy();
        await Root(gate, Make("assistant", Acts.Grant, "machine", Effect.Allow));
        await Root(gate, Make("assistant", Acts.Configure, "machine", Effect.Allow));
        await Root(gate, Make("helper", Call.Part, "machine", Effect.Ask, "supervisor"));
        await Root(gate, Make("helper", Call.Run, "machine", Effect.Deny, pattern: "rm *"));
        await Root(gate, Make("helper", Call.Run, "machine", Effect.Allow, pattern: "ls"));
        return (gate, Agent("assistant"));
    }

    [Fact]
    public async Task A_role_made_unrestricted_for_run_at_a_place_hands_run_on_there_and_nowhere_above()
    {
        var gate = s.Policy();
        await Root(gate, Make("keeper", Acts.Grant, "machine", Effect.Allow));
        await Root(gate, Make("keeper", Call.Run, "machine/ws", Effect.Allow, pattern: "*"));   // every command at the place and below
        var keeper = Agent("keeper");
        await gate.SetAsync(Make("other", Call.Run, "machine/ws/repo", Effect.Allow, pattern: "ls *"), keeper, Ct);
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Make("other", Call.Run, "machine", Effect.Allow, pattern: "ls *"), keeper, Ct)));
    }

    [Fact]
    public async Task A_held_act_is_allowed_where_the_role_holds_it_denied_where_a_rule_denies_it_and_else_roots_and_a_rule_at_one_place_covers_no_other()
    {
        var gate = s.Policy();
        Decision Of(string place, string? role = "assistant") => gate.Decide(Call.Of(Acts.Configure, place, "a", role));
        Assert.Equal((Effect.Ask, IReviews.Root, Decision.Unmatched), (Of(Repo).Effect, Of(Repo).Resolver, Of(Repo).Reason));   // a role lacking a permission asks for it
        await Root(gate, Make("assistant", Acts.Configure, Repo, Effect.Allow));
        Assert.Equal(Effect.Allow, Of(Repo).Effect);
        Assert.Equal([Effect.Ask, Effect.Ask], [Of("machine/ws/other").Effect, Of("machine").Effect]);   // neither another repository nor the machine
        await Root(gate, Make("*", Acts.Configure, "machine", Effect.Allow));
        Assert.Equal(Effect.Ask, Of(Repo, null).Effect);   // a caller with no role holds nothing by a rule
        await Root(gate, Make("assistant", Acts.Configure, "machine", Effect.Deny));
        Assert.Equal([Effect.Deny, Effect.Deny], [Of(Repo).Effect, Of("machine").Effect]);   // the strictest of the rules covering the place
    }

    [Fact]
    public async Task A_writer_with_grant_tightens_any_role_whatever_it_is_allowed_itself_and_root_alone_loosens_a_pattern_act()
    {
        var (gate, writer) = await Writer();
        await gate.SetAsync(Make("helper", Call.Run, "machine", Effect.Deny, pattern: "curl *"), writer, Ct);   // a new deny
        await gate.SetAsync(Make("*", Call.Run, "machine", Effect.Ask, pattern: "git push *"), writer, Ct);   // a new ask of root, for every role
        await gate.SetAsync(Make("helper", Call.Part, "machine", Effect.Ask), writer, Ct);   // replaced by a strictly higher rank
        await gate.RemoveAsync("helper", Call.Run, "ls", "machine", null, writer, Ct);   // the removal of an allow
        foreach (var loosening in new[]
        {
            Make("helper", Call.Run, "machine", Effect.Allow, pattern: "git status"),   // a new allow: whatever the writer is allowed itself
            Make("helper", Call.Run, "machine", Effect.Allow, pattern: "ls !x"),   // a `!` token
            Make("helper", Call.Run, "machine", Effect.Allow, pattern: "ls *"),   // another spelling
            Make("helper", Call.Land, "machine", Effect.Allow, paths: ["a/**"]),   // a landing's paths
            Make("helper", Call.Part, "machine", Effect.Allow),   // the lower rank
            Make("*", Call.Run, "machine", Effect.Ask, "supervisor", pattern: "git push *"),   // a review of a role, lower than root's
        })
            Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(loosening, writer, Ct)));
        await gate.RemoveAsync("*", Call.Run, "git push *", "machine", null, s.Root, Ct);
        Assert.Equal(Refusal.Wider, await Refused(gate.RemoveAsync("helper", Call.Run, "rm *", "machine", null, writer, Ct)));   // the removal of a deny
    }

    [Fact]
    public async Task Rerouting_a_review_and_removing_the_builders_seed_are_loosenings_a_writer_does_not_do()
    {
        var (gate, writer) = await Writer();
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Make("helper", Call.Part, "machine", Effect.Ask, "assistant"), writer, Ct)));   // the same rank, put to another role
        await Root(gate, Make("builder", Call.Part, "machine", Effect.Ask, "supervisor"));
        Assert.Equal(Refusal.Wider, await Refused(gate.RemoveAsync("builder", Call.Part, null, "machine", null, writer, Ct)));
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Make("builder", Call.Part, "machine", Effect.Ask, "assistant"), writer, Ct)));
    }

    [Fact]
    public async Task A_writer_with_a_restriction_of_its_own_on_grant_at_the_place_or_below_it_writes_nothing_there()
    {
        var (gate, writer) = await Writer();
        await Root(gate, Make("assistant", Acts.Grant, "machine/prod", Effect.Deny));
        Assert.Equal(Refusal.Permission, await Refused(gate.SetAsync(Make("helper", Call.Run, "machine", Effect.Deny, pattern: "curl *"), writer, Ct)));   // a deny below the rule's place
        Assert.Equal(Refusal.Permission, await Refused(gate.SetAsync(Make("helper", Call.Run, "machine/prod", Effect.Deny, pattern: "curl *"), writer, Ct)));   // and at it
        await Root(gate, Make("assistant", Acts.Grant, "machine/prod/a", Effect.Allow));   // an allow beneath the deny does not lift it
        Assert.Equal(Refusal.Permission, await Refused(gate.RemoveAsync("helper", Call.Run, "rm *", "machine", null, writer, Ct)));
    }

    [Fact]
    public async Task A_held_act_is_loosened_only_where_the_writer_holds_it_with_no_restriction_of_its_own_below_that_place()
    {
        var (gate, writer) = await Writer();
        await gate.SetAsync(Make("helper", Acts.Configure, Repo, Effect.Allow), writer, Ct);   // the writer holds configure there
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Make("helper", Acts.Answer, Repo, Effect.Allow), writer, Ct)));   // an act it does not hold
        await Root(gate, Make("assistant", Acts.Configure, Repo + "/x", Effect.Deny));
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Make("other", Acts.Configure, "machine/ws", Effect.Allow), writer, Ct)));   // the same loosening above a place where the writer is denied
    }

    [Fact]
    public async Task Root_is_unbounded_by_any_rule_and_any_loosening()
    {
        var (gate, _) = await Writer();
        await Root(gate, Make("*", Acts.Grant, "machine", Effect.Deny));
        await Root(gate, Make("helper", Call.Run, "machine", Effect.Allow, pattern: "rm *"));
        await gate.RemoveAsync("helper", Call.Run, "rm *", "machine", null, s.Root, Ct);
        Assert.DoesNotContain(gate.Standing().Rules, r => r.Pattern == "rm *" && r.Role == "helper");
    }

    [Fact]
    public async Task A_write_the_grant_card_answered_is_bound_as_any_write_a_tightening_passes_without_grant_held_and_a_pattern_loosening_stays_wider()
    {
        var gate = s.Policy();
        var plain = Agent("plain");
        Assert.Equal(Refusal.Permission, await Refused(gate.SetAsync(Make("helper", Call.Run, "machine", Effect.Deny, pattern: "curl *"), plain, Ct)));
        await gate.SetAsync(Make("helper", Call.Run, "machine", Effect.Deny, pattern: "curl *"), plain, Ct, granted: true);   // root said yes once
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Make("helper", Call.Run, "machine", Effect.Allow, pattern: "ls"), plain, Ct, granted: true)));
        Assert.Equal(Refusal.Wider, await Refused(gate.RemoveAsync("helper", Call.Run, "curl *", "machine", null, plain, Ct, granted: true)));   // the removal of a deny
    }

    [Fact]
    public async Task A_match_that_overruns_its_time_counts_only_for_a_rule_that_asks_root_or_denies_never_for_an_ask_of_a_role()
    {
        var gate = s.Policy();
        Func<string, bool> overrun = _ => throw new System.Text.RegularExpressions.RegexMatchTimeoutException();
        Decision Of() => gate.Decide(Call.Running("builder", "machine", "a", [overrun]));
        await Root(gate, Make("*", Call.Run, "machine", Effect.Ask, "supervisor", pattern: "x *"));
        Assert.Equal((Effect.Ask, IReviews.Root, Decision.Unmatched), (Of().Effect, Of().Resolver, Of().Reason));   // an ask of a role no longer answers for root
        await Root(gate, Make("*", Call.Run, "machine", Effect.Ask, pattern: "x *"));
        Assert.Equal((Effect.Ask, IReviews.Root, Decision.Matched), (Of().Effect, Of().Resolver, Of().Reason));
        await Root(gate, Make("*", Call.Run, "machine", Effect.Deny, pattern: "x *"));
        Assert.Equal(Effect.Deny, Of().Effect);
    }
}
