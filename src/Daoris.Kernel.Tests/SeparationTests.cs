using Xunit;

namespace Daoris.Kernel.Tests;

public class SeparationTests
{
    [Fact]
    public void A_checker_is_never_of_a_session_that_made_the_work_whether_a_part_or_a_helper_and_a_fresh_session_of_the_same_model_is()
    {
        using var dir = new Scratch();
        var actors = new Actors(dir.Path, new FakeClock());
        var part = actors.Mint(ActorKind.Agent, null, new ActorScope("builder", "s-1", Agent: "claude-code"));
        var helper = actors.Mint(ActorKind.Agent, part, new ActorScope("helper", "s-1"));   // a helper a part starts is minted with the session's id
        var fresh = actors.Mint(ActorKind.Agent, null, new ActorScope("reader", Agent: "claude-code"));   // the same model, a session of its own

        Assert.Equal((false, false, true), (Separation.Allows(helper, [part]), Separation.Allows(part, [helper]), Separation.Allows(fresh, [part])));
        Assert.True(Separation.Allows(fresh, [part, helper]));
        Assert.True(Separation.Allows(Actor.Anonymous, [part]));
    }
}
