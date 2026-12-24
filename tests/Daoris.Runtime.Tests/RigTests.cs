using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

/// <summary>What the rig's own waits promise the tests that use them.</summary>
public sealed class RigTests
{
    [Fact]
    public async Task A_wait_ends_on_what_is_due_although_the_clock_moved_and_no_timer_counted_it()
    {
        var policy = new Policy(Rig.Ending) { Park = Rig.Ending * 3 };
        await using var rig = await Rig.Open(policy, WaitFixture.Held());
        var id = await rig.Running();
        await rig.Call(Interrupt, id);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var due = rig.Record().Single(Rig.Written(Park, id)).Message.Due!.Value;
        await rig.Clock.UntilWaiting(due, Patience.Token);

        // The kernel read the clock, the test moved it, and only then was the timer set: the park is due and its timer is a whole span away.
        rig.Clock.Sleep(due - rig.Clock.Now);
        Assert.Equal(due, rig.Clock.Now);
        Assert.True(rig.Clock.NextDue > due);

        await rig.Until(Rig.Written(RunClosed, id));
        Assert.Equal(due, rig.Clock.Now);
    }
}
