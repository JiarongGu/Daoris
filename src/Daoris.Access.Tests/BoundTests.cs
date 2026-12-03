using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>A held act is decided as any act is, and one bound holds every write of a rule: no role is left looser than it was and looser than the writer is itself (D401).</summary>
public sealed class BoundTests : IDisposable
{
    static readonly CancellationToken Ct = CancellationToken.None;
    const string Repo = "machine/ws/repo";
    readonly Scratch s = new();

    public void Dispose() => s.Dispose();

    static Rule Make(string role, string act, string place, Effect effect, string? resolver = null, string? pattern = null) =>
        new(role, act, pattern, place, null, effect, effect == Effect.Ask ? resolver ?? Gate.Owner : null, default, "");

    Task Root(Gate gate, Rule rule) => gate.SetAsync(rule, s.Owner, Ct);

    static Task<AccessRefusedException> Refused(Task write) => Assert.ThrowsAsync<AccessRefusedException>(() => write);

    /// <summary>The writer, a role with `grant` everywhere, allowed `git status`, asked by a role for `ask.part`, and denied `rm *`; a helper role asked for all three.</summary>
    async Task<(Gate Gate, Actor Writer)> Writer()
    {
        var gate = s.Policy();
        await Root(gate, Make("assistant", Acts.Grant, "machine", Effect.Allow));
        await Root(gate, Make("assistant", Call.Run, "machine", Effect.Allow, pattern: "git status"));
        await Root(gate, Make("assistant", Call.Run, "machine", Effect.Deny, pattern: "rm *"));
        await Root(gate, Make("assistant", Call.Part, "machine", Effect.Ask, "supervisor"));
        await Root(gate, Make("helper", Call.Part, "machine", Effect.Ask));
        return (gate, s.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant")));
    }

    [Fact]
    public async Task A_held_act_is_allowed_where_the_role_holds_it_denied_where_a_rule_denies_it_and_else_the_owners_and_a_rule_at_one_place_covers_no_other()
    {
        var gate = s.Policy();
        Decision Of(string place) => gate.Decide(Call.Of(Acts.Configure, place, "a", "assistant"));
        Assert.Equal((Effect.Ask, Gate.Owner, Decision.Unmatched), (Of(Repo).Effect, Of(Repo).Resolver, Of(Repo).Reason));   // a role lacking a permission asks for it
        await Root(gate, Make("assistant", Acts.Configure, Repo, Effect.Allow));
        Assert.Equal(Effect.Allow, Of(Repo).Effect);
        Assert.Equal([Effect.Ask, Effect.Ask], [Of("machine/ws/other").Effect, Of("machine").Effect]);   // neither another repository nor the machine
        await Root(gate, Make("assistant", Acts.Configure, "machine", Effect.Deny));
        Assert.Equal([Effect.Deny, Effect.Deny], [Of(Repo).Effect, Of("machine").Effect]);   // the strictest of the rules covering the place
    }

    [Fact]
    public async Task A_writer_with_grant_loosens_a_role_only_as_far_as_it_is_allowed_itself_for_the_rules_act_and_pattern_and_never_beyond()
    {
        var (gate, writer) = await Writer();
        await gate.SetAsync(Make("helper", Call.Run, "machine", Effect.Allow, pattern: "git status"), writer, Ct);   // what the writer is allowed itself
        await gate.SetAsync(Make("helper", Call.Run, "machine", Effect.Ask, pattern: "git push *"), writer, Ct);   // the same asked: no looser than it was
        await gate.SetAsync(Make("*", Call.Run, "machine", Effect.Allow, pattern: "git status"), writer, Ct);   // for any role, as far as the writer is
        foreach (var beyond in new[]
        {
            Make("helper", Call.Run, "machine", Effect.Allow, pattern: "git push *"),   // nothing allows the writer this
            Make("helper", Call.Run, "machine", Effect.Allow, pattern: "git status *"),   // a pattern the writer's rule covers only by another spelling
            Make("*", Call.Run, "machine", Effect.Allow, pattern: "curl *"),   // for every role
            Make("helper", Call.Part, "machine", Effect.Allow),   // the writer is only asked for it
            Make("assistant", Call.Part, "machine", Effect.Allow),   // and so is its own role
        })
            await Refused(gate.SetAsync(beyond, writer, Ct));
        await gate.SetAsync(Make("helper", Call.Part, "machine", Effect.Ask, "supervisor"), writer, Ct);   // as far as the writer itself is asked
    }

    [Fact]
    public async Task A_writer_never_removes_its_own_deny_and_may_deny_itself_and_root_is_bounded_by_nothing()
    {
        var (gate, writer) = await Writer();
        await Refused(gate.RemoveAsync("assistant", Call.Run, "rm *", "machine", null, writer, Ct));
        await gate.SetAsync(Make("assistant", Call.Run, "machine", Effect.Deny, pattern: "curl *"), writer, Ct);   // a tightening
        await Refused(gate.RemoveAsync("helper", Call.Part, null, "machine", null, writer, Ct));   // helper would fall to the `*` allow: looser than it was and than the writer, who is asked
        await gate.SetAsync(Make("helper", Call.Run, "machine", Effect.Allow, pattern: "rm *"), s.Owner, Ct);   // root's own
        await gate.RemoveAsync("assistant", Call.Run, "rm *", "machine", null, s.Owner, Ct);
        Assert.DoesNotContain(gate.Standing().Rules, r => r.Pattern == "rm *" && r.Role == "assistant");
    }
}
