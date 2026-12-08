using Xunit;

namespace Daoris.Sessions.Tests;

/// <summary>How a session's end reads for whoever asked for it (the assistant's hand-back): once it has ended, and not before, as landed, stopped by root or given up, with the builder's closing words.</summary>
[Trait("Category", "Process")]
public class EndingTests
{
    static CancellationToken Bound => World.Bound;

    [Fact]
    public async Task A_landed_session_ends_once_as_landed_on_its_line_at_its_tip_with_the_builders_last_words_and_a_running_one_has_no_end()
    {
        using var world = new World();
        var ended = 0;
        world.Work.Exited += () => Interlocked.Increment(ref ended);
        var session = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(session, f => f.OfType<Submitted>().Any(), "the commit submitted");
        Assert.Null(world.SessionManager.EndOf(session));   // nothing landed yet: no end
        await world.Delivery.LookAsync(Bound);
        await world.Until(session, f => f.OfType<Closed>().Any() && f.OfType<Tidied>().Any(), "the line closed and tidied");

        var landed = world.Facts(session).OfType<LandedOn>().Single();
        var end = world.SessionManager.EndOf(session)!;
        Assert.Equal(("landed", landed.Line, landed.Tip), (end.Kind, end.Line, end.Tip));
        Assert.Equal("built b.txt", end.Closing);   // what the stub builder last said
        Assert.Equal(1, ended);
    }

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

    [Fact]
    public async Task A_landing_Delivery_stopped_ends_as_refused_and_still_does_after_Daoris_starts_again()
    {
        using var world = new World(declaration: """{ "checks": [ { "name": "reader", "role": "reader" } ] }""");   // a reader nobody is seated for: the landing waits
        var session = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(session, f => f.OfType<Submitted>().Any(), "the commit submitted");
        await world.Delivery.LookAsync(Bound);

        await world.Delivery.StopAsync(session, "the checks were refused", Bound);
        await world.Until(session, f => f.OfType<Released>().Any(), "the stop released the line");

        Assert.Equal("refused", world.SessionManager.EndOf(session)!.Kind);
        world.Reopen();   // SessionManager' own actor is minted again: the stop it wrote before is still its own
        Assert.Equal("refused", world.SessionManager.EndOf(session)!.Kind);
    }
}
