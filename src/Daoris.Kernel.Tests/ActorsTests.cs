using Daoris.Kernel;
using Xunit;

namespace Daoris.Kernel.Tests;

public class ActorsTests
{
    [Fact]
    public void A_helper_or_continuation_inherits_its_starters_family_and_a_fresh_actor_starts_its_own()
    {
        using var dir = new Scratch();
        var actors = new Actors(dir.Path, new FakeClock());
        var builder = actors.Mint(ActorKind.Agent, null, false, new ActorScope("build", "line-1", "r"));
        var helper = actors.Mint(ActorKind.Agent, builder, true, new ActorScope("helper"));
        var holder = actors.Mint(ActorKind.Agent, builder, false, new ActorScope("reviewer"));

        Assert.True(actors.SameFamily(builder, helper));
        Assert.False(actors.SameFamily(builder, holder));
        Assert.False(actors.SameFamily(builder, Actor.Anonymous));
        Assert.Equal(builder.Id, helper.StartedBy);
        Assert.Equal(3, new[] { builder.Id, helper.Id, holder.Id }.Distinct().Count());
        Assert.Equal("line-1", actors.Get(builder.Id)!.Line);
    }

    [Fact]
    public void A_new_epoch_ends_the_previous_epochs_live_actors_as_interrupted_and_a_continuation_keeps_the_family()
    {
        using var dir = new Scratch();
        var first = new Actors(dir.Path, new FakeClock());
        var before = first.Mint(ActorKind.Agent, null, false, new ActorScope("build", "line-1", "r"));
        var finished = first.Mint(ActorKind.Job, null, false, new ActorScope());
        first.End(finished, "done");

        var second = new Actors(dir.Path, new FakeClock());
        var after = second.Mint(ActorKind.Agent, before, true, new ActorScope("build", "line-1", "r"));

        Assert.NotEqual(first.Epoch, second.Epoch);
        Assert.Equal("interrupted", second.Get(before.Id)!.Ended);
        Assert.Equal("done", second.Get(finished.Id)!.Ended);
        Assert.True(second.SameFamily(before, after));
        Assert.Null(second.Get(after.Id)!.Ended);
    }
}
