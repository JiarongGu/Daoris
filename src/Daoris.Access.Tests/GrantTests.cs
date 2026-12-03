using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>Permissions, not kinds (D397): root holds every act, anyone else only where a rule grants it, and `grant` hands acts on within what the granter holds.</summary>
public sealed class GrantTests : IDisposable
{
    static readonly CancellationToken Ct = CancellationToken.None;
    const string Ws = "machine/ws", Repo = "machine/ws/repo";
    readonly Scratch s = new();

    public void Dispose() => s.Dispose();

    Actor Role(string role) => s.Actors.Mint(ActorKind.Agent, null, new ActorScope(role));

    static Rule Give(string role, string act, string place = "machine", Effect effect = Effect.Allow) => new(role, act, null, place, null, effect, null, default, "");

    [Fact]
    public async Task Root_holds_every_act_anonymous_none_and_a_role_only_where_a_rule_of_its_own_or_of_any_role_gives_it_and_a_deny_takes_it_from_all()
    {
        var gate = s.Policy();
        var helper = Role("assistant");
        foreach (var act in Acts.Held)
        {
            Assert.True(gate.Holds(s.Owner, act, Repo));
            Assert.False(gate.Holds(Actor.Anonymous, act));
            Assert.False(gate.Holds(helper, act, Repo));   // the starting `* * allow` is the Daoris acts' alone
        }
        await gate.SetAsync(Give("assistant", Acts.Configure, Ws), s.Owner, Ct);
        Assert.True(gate.Holds(helper, Acts.Configure, Repo));
        Assert.False(gate.Holds(helper, Acts.Configure, "machine/other"));   // only within its place
        Assert.False(gate.Holds(Role("reviewer"), Acts.Configure, Repo));
        await gate.SetAsync(Give("*", Acts.Close), s.Owner, Ct);
        Assert.True(gate.Holds(Role("reviewer"), Acts.Close, Repo));   // any role
        Assert.False(gate.Holds(Actor.Anonymous, Acts.Close));   // an actor with no role holds nothing, whatever the rule
        await gate.SetAsync(Give("*", Acts.Configure, effect: Effect.Deny), s.Owner, Ct);
        Assert.False(gate.Holds(helper, Acts.Configure, Repo));   // the strictest wins
    }

    [Fact]
    public async Task A_deny_never_stops_root_its_holds_and_its_writes_pass_whatever_the_rules_say()
    {
        var gate = s.Policy();
        await gate.SetAsync(Give("*", Acts.Configure, effect: Effect.Deny), s.Owner, Ct);
        await gate.SetAsync(Give("*", Acts.Grant, effect: Effect.Deny), s.Owner, Ct);
        Assert.True(gate.Holds(s.Owner, Acts.Configure));
        await gate.SetAsync(Give("assistant", Acts.Configure), s.Owner, Ct);   // root still writes
        Assert.False(gate.Holds(Role("assistant"), Acts.Configure));
    }

    [Fact]
    public async Task A_role_holding_grant_loosens_a_held_act_only_where_it_holds_it_within_its_places_and_root_is_bounded_by_nothing()
    {
        var gate = s.Policy();
        await gate.SetAsync(Give("assistant", Acts.Grant, Ws), s.Owner, Ct);
        await gate.SetAsync(Give("assistant", Acts.Configure, Ws), s.Owner, Ct);
        var by = Role("assistant");
        await gate.SetAsync(Give("helper", Acts.Configure, Repo), by, Ct);   // within
        await gate.SetAsync(Give("helper", Acts.Grant, Repo), by, Ct);   // grant itself, at no wider a place
        Assert.True(gate.Holds(Role("helper"), Acts.Configure, Repo));
        Assert.Equal(Refusal.Wider, (await Assert.ThrowsAsync<AccessRefusedException>(() => gate.SetAsync(Give("helper", Acts.Answer, Repo), by, Ct))).Reason);   // an act it does not hold
        foreach (var beyond in new[] { Give("helper", Acts.Configure), Give("helper", Acts.Configure, "machine/other"), Give("helper", Acts.Grant) })
            Assert.Equal(Refusal.Permission, (await Assert.ThrowsAsync<AccessRefusedException>(() => gate.SetAsync(beyond, by, Ct))).Reason);   // no grant at that place
        Assert.Equal(Refusal.Permission, (await Assert.ThrowsAsync<AccessRefusedException>(() => gate.RemoveAsync("*", "*", null, "machine", null, by, Ct))).Reason);   // a removal is bounded as a write is
        Assert.Equal(Refusal.Permission, (await Assert.ThrowsAsync<AccessRefusedException>(() => gate.SetAsync(Give("helper", Acts.Configure, Repo), Role("reviewer"), Ct))).Reason);   // no grant at all
        await gate.SetAsync(Give("helper", Acts.Answer), s.Owner, Ct);   // root's: wider, and of an act it did not give itself
        await gate.RemoveAsync("helper", Acts.Configure, null, Repo, null, by, Ct);   // a holder removes what lies within
    }

    [Fact]
    public async Task Removing_a_roles_grant_leaves_the_rules_it_wrote_standing_with_their_maker()
    {
        var gate = s.Policy();
        await gate.SetAsync(Give("assistant", Acts.Grant), s.Owner, Ct);
        await gate.SetAsync(Give("assistant", Acts.Configure), s.Owner, Ct);
        var by = Role("assistant");
        await gate.SetAsync(Give("helper", Acts.Configure, Ws), by, Ct);
        await gate.RemoveAsync("assistant", Acts.Grant, null, "machine", null, s.Owner, Ct);
        Assert.True(gate.Holds(Role("helper"), Acts.Configure, Ws));
        Assert.Equal(by.Id, gate.Standing().Rules.Single(r => r.Role == "helper").By);
        await Assert.ThrowsAsync<AccessRefusedException>(() => gate.SetAsync(Give("helper", Acts.Configure, Repo), by, Ct));
    }

    [Fact]
    public async Task A_rule_on_a_held_act_grants_or_denies_and_names_no_ask_and_the_refusal_leaves_the_policy_as_it_was()
    {
        var gate = s.Policy();
        await gate.SetAsync(Give("a", Acts.Close), s.Owner, Ct);
        var before = gate.Standing();
        var asking = Give("a", Acts.Configure) with { Effect = Effect.Ask, Resolver = Gate.Owner };
        Assert.Equal(Refusal.Row, (await Assert.ThrowsAsync<AccessRefusedException>(() => gate.SetAsync(asking, s.Owner, Ct))).Reason);
        Assert.Equal((before.Revision, before.Rules.Count), (gate.Standing().Revision, gate.Standing().Rules.Count));
        Assert.False(gate.Holds(Role("a"), Acts.Configure));
    }

    [Fact]
    public async Task A_deny_of_every_act_takes_the_held_acts_away_too_the_strictest_winning()
    {
        var gate = s.Policy();
        await gate.SetAsync(Give("builder", Acts.Configure), s.Owner, Ct);
        Assert.True(gate.Holds(Role("builder"), Acts.Configure));
        await gate.SetAsync(Give("builder", "*", effect: Effect.Deny), s.Owner, Ct);
        Assert.False(gate.Holds(Role("builder"), Acts.Configure));
        Assert.True(gate.Holds(s.Owner, Acts.Configure));
    }

    [Fact]
    public async Task An_unreadable_policy_still_lets_root_hold_every_act_and_refuses_a_role_that_held_one()
    {
        var gate = s.Policy();
        await gate.SetAsync(Give("assistant", Acts.Configure), s.Owner, Ct);
        Assert.True(gate.Holds(Role("assistant"), Acts.Configure));
        File.WriteAllText(System.IO.Path.Combine(s.Path, "policy.json"), "{ not json");
        Assert.False(gate.Holds(Role("assistant"), Acts.Configure));
        Assert.True(Acts.Held.All(act => gate.Holds(s.Owner, act)));
        File.WriteAllText(System.IO.Path.Combine(s.Path, "policy.json"), """{"revision":3,"rules":[{"role":"assistant","act":"configure","place":"","effect":"Allow","made":"2026-01-01T00:00:00Z","by":"x"}]}""");   // a rule that is malformed
        Assert.False(gate.Holds(Role("assistant"), Acts.Configure));
        Assert.True(gate.Holds(s.Owner, Acts.Grant));
    }

    [Fact]
    public async Task A_holder_of_grant_neither_removes_nor_overwrites_a_deny_that_covers_it_and_only_root_mints_the_owner()
    {
        var gate = s.Policy();
        await gate.SetAsync(Give("assistant", Acts.Grant), s.Owner, Ct);
        await gate.SetAsync(Give("assistant", Acts.Configure), s.Owner, Ct);
        await gate.SetAsync(Give("assistant", Acts.Configure, Ws, Effect.Deny), s.Owner, Ct);
        var by = Role("assistant");
        Assert.Equal(Refusal.Wider, (await Assert.ThrowsAsync<AccessRefusedException>(() => gate.SetAsync(Give("assistant", Acts.Configure, Ws), by, Ct))).Reason);   // the same key as the deny
        Assert.Equal(Refusal.Wider, (await Assert.ThrowsAsync<AccessRefusedException>(() => gate.RemoveAsync("assistant", Acts.Configure, null, Ws, null, by, Ct))).Reason);
        Assert.Equal(Effect.Deny, gate.Standing().Rules.Single(r => r.Place == Ws).Effect);
        Assert.Throws<ArgumentException>(() => s.Actors.Mint(ActorKind.Owner, null, new ActorScope()));
    }
}
