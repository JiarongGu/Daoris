using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

public sealed class LeasedTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_folder_lease_ends_at_stop_or_kernel_restart_even_for_an_idle_writer(bool stop)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(policy: null, drivers: driver);
        var start = rig.Starting("leased", folder: "/work/lease");
        var started = await rig.Window.CallAsync(start with { Attrs = start.Attrs.With("lease", "copy") }).WaitAsync(Patience.Token);
        var id = started.Reply!.Message.Subject;
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        if (stop)
        {
            Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply!.Message.Kind);
            Assert.Equal(Refused, (await rig.Call(Resume, id)).Reply!.Message.Kind);
            return;
        }
        await using var next = await rig.Restart(quit: true);
        Assert.Contains(next.Record(), Rig.Became(id, SessionState.Failed).Invoke);
        Assert.Equal(Refused, (await next.Call(Say, id, "continue")).Reply!.Message.Kind);
    }
}
