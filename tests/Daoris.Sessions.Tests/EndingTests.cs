using Xunit;

namespace Daoris.Sessions.Tests;

/// <summary>How a session's end reads for whoever asked for it (the assistant's hand-back): once it has ended, and not before, as landed, stopped by root or given up, with the builder's closing words.</summary>
[Trait("Category", "Process")]
public class EndingTests
{
    static CancellationToken Bound => World.Bound;

    [Fact]
    public async Task A_session_root_stopped_ends_as_stopped_and_one_another_actor_stopped_with_the_right_ends_as_given_up_with_its_reason()
    {
        using var world = new World();
        var stopped = await world.Start("Hold", "stub:hold");
        var given = await world.Start("Hold too", "stub:hold");
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));
        await world.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", Daoris.Kernel.Acts.Close, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), world.Actors.Root, Bound);

        await world.SessionManager.StopAsync(stopped, null, world.Actors.Root, Bound);
        await world.SessionManager.StopAsync(given, "not needed any more", helper, Bound);
        await world.Until(stopped, f => f.OfType<Released>().Any(), "root's stop released");
        await world.Until(given, f => f.OfType<Released>().Any(), "the other stop released");

        Assert.Equal("stopped", world.SessionManager.EndOf(stopped)!.Kind);
        var end = world.SessionManager.EndOf(given)!;
        Assert.Equal(("given-up", "not needed any more"), (end.Kind, end.Cause!.Authored));
    }
}
