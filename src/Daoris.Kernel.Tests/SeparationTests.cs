using Xunit;

namespace Daoris.Kernel.Tests;

public class SeparationTests
{
    [Fact]
    public void A_checker_is_never_of_a_session_that_made_the_work_whether_handed_over_or_a_helper_and_a_fresh_session_of_the_same_model_is()
    {
        using var dir = new Scratch();
        var actors = new Actors(dir.Path, new FakeClock());
        var part = actors.Mint(ActorKind.Agent, null, new ActorScope("builder", "s-1", Agent: "claude-code"));
        var handed = actors.Mint(ActorKind.Agent, part, new ActorScope("builder", "s-1", Agent: "codex-acp"));   // a hand-over is minted with the session's id
        var helper = actors.Mint(ActorKind.Agent, handed, new ActorScope("helper", "s-1"));   // so is a helper a part starts
        var fresh = actors.Mint(ActorKind.Agent, null, new ActorScope("reader", Agent: "claude-code"));   // the same model, a session of its own

        Assert.Equal((false, false, false), (Separation.Allows(handed, [part]), Separation.Allows(helper, [part]), Separation.Allows(helper, [handed])));
        Assert.True(Separation.Allows(fresh, [part, handed, helper]));
        Assert.True(Separation.Allows(Actor.Anonymous, [part]));
    }
}
