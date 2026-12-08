using Daoris.Kernel;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>A session's acts and its own wakes: an act runs for the unit's life whoever woke it, and what is due at a time is a timer on the bus, one at a
/// time per session; only the clock moves in these tests.</summary>
[Trait("Category", "Process")]
public class TimerTests
{
    static CancellationToken Bound => Rig.Bound;

    const string Push = """{ "delivery": { "push": true } }""";

    [Fact]
    public async Task A_look_whose_caller_gives_up_leaves_the_act_going_for_the_units_life()
    {
        using var rig = new Rig();
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        var other = await rig.Scheduler.TakeAsync(AdmissionRequest.Key("land.r.main", "someone else"), Bound);
        using var caller = new CancellationTokenSource();
        var looking = rig.Delivery.LookAsync(caller.Token);
        await rig.UntilFact(session, f => f is Blocked { On: "land" });   // the act waits for the line

        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => looking);   // the caller's wait ends, not the act
        await other.DisposeAsync();
        await rig.UntilEnded(session);
    }

    [Fact]
    public async Task A_cancellation_that_is_not_the_units_end_is_a_block_its_recheck_looks_at_again()
    {
        using var rig = new Rig(bus: true);
        var calls = 0;
        rig.Wrap = inner => new MovingCopies(inner, () => { if (calls++ == 0) throw new TaskCanceledException("a git call gave up"); });
        rig.Open();
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);   // its timer wakes the session: no look is asked for
        await rig.UntilFact(session, f => f is Blocked { On: "fault" });

        await rig.UntilDue(session, rig.Clock.Now + TimeSpan.FromMinutes(1));
        rig.Clock.Now += TimeSpan.FromMinutes(1);
        await rig.UntilEnded(session);
    }

    [Fact]
    public async Task A_blocked_runs_recheck_is_one_timer_that_a_restart_finds_again_rather_than_setting_another()
    {
        using var rig = new Rig(Push, bus: true);   // no remote: the push fails
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);   // its timer wakes the session: no look is asked for
        await rig.UntilFact(session, f => f is Blocked { On: "push" });

        await rig.Open().LookAsync(Bound);   // a restart judges the session once, and it is blocked again

        Assert.Equal(1, rig.Pending(session));
    }
}
