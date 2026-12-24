using Daoris.Extension;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Host.Tests;

public sealed class ExtensionLoadTests : PluginFixture
{
    [Fact]
    public async Task A_plugin_that_never_finishes_its_turn_is_left_out_and_named_and_the_window_opens()
    {
        using var entered = new SemaphoreSlim(0);
        using var leave = new ManualResetEventSlim();
        var turns = 0;
        IReadOnlyList<T> Hang<T>(IReadOnlyList<T> current)
        {
            Interlocked.Increment(ref turns);
            entered.Release();
            leave.Wait();
            return current;
        }
        await Install("hangs", new Turn<IReadOnlyList<IDriver>>(current => Hang(current)), new Turn<IReadOnlyList<IService>>(current => Hang(current)));
        await Install("works", new Drives(new Scripted("second")));
        try
        {
            var opening = Open();
            await entered.WaitAsync(bound.Token);
            await clock.UntilWaiting(clock.Now + Composition.Patience, bound.Token);
            clock.Now += Composition.Patience;
            await opening;
            var listed = await Listed();
            Assert.Equal(["hangs Failed", "works Running drivers/second"], listed.Select(Shape));
            Assert.Contains("did not finish", listed[0].Problem);
            Assert.Equal(1, turns);   // One wait for it is enough.
        }
        finally { leave.Set(); }
    }
}
