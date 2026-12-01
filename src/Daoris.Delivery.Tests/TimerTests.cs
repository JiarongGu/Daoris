using Daoris.Kernel;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>A run's own wakes on the bus: what is due at a time is a timer, one at a time per run, and only the clock moves in these tests.</summary>
[Trait("Category", "Process")]
public class TimerTests
{
    static CancellationToken Bound => Rig.Bound;

    const string Push = """{ "delivery": { "push": true } }""";

    [Fact]
    public async Task A_blocked_runs_recheck_is_one_timer_that_a_restart_finds_again_rather_than_setting_another()
    {
        using var rig = new Rig(Push, bus: true);   // no remote: the push fails
        var (run, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.SubmitAsync(run, commit, Bound);   // its timer wakes the run: no look is asked for
        await rig.UntilFact(run, f => f is Blocked { On: "push" });

        await rig.Open().LookAsync(Bound);   // a restart judges the run once, and it is blocked again

        Assert.Equal(1, rig.Pending(run));
    }
}
