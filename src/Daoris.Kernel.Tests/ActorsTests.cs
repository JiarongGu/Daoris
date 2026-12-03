using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Kernel.Tests;

public class ActorsTests
{
    [Fact]
    public void An_actor_minted_with_a_session_serves_it_whoever_started_it_and_any_other_is_its_own_session()
    {
        using var dir = new Scratch();
        var actors = new Actors(dir.Path, new FakeClock());
        var builder = actors.Mint(ActorKind.Agent, null, new ActorScope("builder", "s-1", "r"));
        var handed = actors.Mint(ActorKind.Agent, builder, new ActorScope("builder", "s-1", "r", "codex"));   // a hand-over part: minted with its session's id
        var helper = actors.Mint(ActorKind.Agent, builder, new ActorScope("helper", "s-1"));
        var holder = actors.Mint(ActorKind.Agent, builder, new ActorScope("reviewer"));   // started by the builder, serving no session

        Assert.Equal(["s-1", "s-1", "s-1"], new[] { builder, handed, helper }.Select(a => a.Session));
        Assert.Equal((holder.Id, true, true, false), (holder.Session, builder.InSession, helper.InSession, holder.InSession));
        Assert.False(Separation.Allows(helper, [builder]));
        Assert.True(Separation.Allows(holder, [builder]));
        Assert.True(Separation.Allows(Actor.Anonymous, [builder]));
        Assert.Equal(builder.Id, helper.StartedBy);
        Assert.Equal(4, new[] { builder.Id, handed.Id, helper.Id, holder.Id }.Distinct().Count());
        Assert.Equal("s-1", actors.Get(builder.Id)!.Session);
    }

    [Fact]
    public void An_actor_is_worded_by_its_kind_role_and_agent_and_never_by_its_id()
    {
        using var dir = new Scratch();
        var actors = new Actors(dir.Path, new FakeClock());
        var holder = actors.Mint(ActorKind.Agent, null, new ActorScope("permissions", Agent: "claude-code"));
        var builder = actors.Mint(ActorKind.Agent, null, new ActorScope("builder", "s-1", "r", "codex"));
        var job = actors.Mint(ActorKind.Job, null, new ActorScope("delivery"));

        // A role is a part of the actor's words: the catalogue's word where Daoris names the role, the name as written where a workspace configured it.
        string Say(string? id) { var w = actors.Describe(id); return w.Key + string.Concat((w.Args ?? new Dictionary<string, string>()).Concat((w.Parts ?? new Dictionary<string, Words>()).Select(p => KeyValuePair.Create(p.Key, p.Value.Key + string.Concat((p.Value.Args ?? new Dictionary<string, string>()).Values.Select(v => ":" + v))))).OrderBy(a => a.Key).Select(a => $" {a.Key}={a.Value}")); }

        Assert.Equal("actor.holder agent=claude-code role=role.permissions", Say(holder.Id));
        Assert.Equal("actor.agent agent=codex role=role.builder", Say(builder.Id));
        Assert.Equal("actor.job.delivery", Say(job.Id));
        Assert.Equal("actor.job role=role.named:odd", Say(actors.Mint(ActorKind.Job, null, new ActorScope("odd")).Id));
        Assert.Equal("actor.holder agent=codex role=role.assistant", Say(actors.Mint(ActorKind.Agent, null, new ActorScope("assistant", Agent: "codex")).Id));   // a role like any, named by the catalogue
        Assert.Equal("actor.unnamed.alone", Say(actors.Mint(ActorKind.Agent, null, new ActorScope()).Id));
        Assert.Equal("actor.plugin plugin=stub", Say(actors.Mint(ActorKind.Plugin, null, new ActorScope("plugin:stub")).Id));
        Assert.Equal("actor.owner", Say(actors.Owner.Id));
        Assert.Equal("actor.anonymous", Say(Actor.Anonymous.Id));
        Assert.Equal("actor.unknown", Say("actor-0123456789ab"));
    }

    [Fact]
    public void A_new_epoch_ends_the_previous_epochs_live_actors_as_interrupted_and_a_continuation_keeps_the_session_read_from_the_log()
    {
        using var dir = new Scratch();
        var first = new Actors(dir.Path, new FakeClock());
        var before = first.Mint(ActorKind.Agent, null, new ActorScope("builder", "s-1", "r"));
        var finished = first.Mint(ActorKind.Job, null, new ActorScope("bus"));
        first.End(finished, "done");

        var second = new Actors(dir.Path, new FakeClock());
        var after = second.Mint(ActorKind.Agent, before, new ActorScope("builder", "s-1", "r"));

        Assert.NotEqual(first.Epoch, second.Epoch);
        Assert.Equal("interrupted", second.Get(before.Id)!.Ended);
        Assert.Equal("done", second.Get(finished.Id)!.Ended);
        Assert.False(Separation.Allows(after, [before]));
        Assert.Equal("s-1", new Actors(dir.Path, new FakeClock()).Get(before.Id)!.Session);   // a third opening reads the stored session, never its starter's
        Assert.Null(second.Get(after.Id)!.Ended);
    }
}
