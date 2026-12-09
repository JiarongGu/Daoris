using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's load, held to the load contract.</summary>
public sealed class SystemLoadTests : LoadChecks, IDisposable
{
    readonly Scratch scratch = new();

    protected override (ILoad Load, FilePath Folder, ManualClock Clock) Open()
    {
        var clock = new ManualClock();
        return (new SystemLoad(clock), FilePath.Parse(scratch.Path), clock);
    }

    public void Dispose() => scratch.Dispose();

    [Fact]
    public void The_busy_share_is_high_while_every_processor_is_kept_busy()
    {
        var load = new SystemLoad();
        var first = load.Machine();
        var until = Environment.TickCount64 + 300;
        var burning = Enumerable.Range(0, Environment.ProcessorCount).Select(_ => new Thread(() => { while (Environment.TickCount64 < until) { } })).ToList();
        burning.ForEach(thread => thread.Start());
        burning.ForEach(thread => thread.Join());
        Assert.InRange(MachineLoad.Busy(first, load.Machine()), 0.5, 1);   // busy, not idle, is what grew
    }

    [Fact]
    public void A_folder_whose_name_ends_in_a_dot_reads_its_own_volume()
    {
        var dotted = @"\\?\" + scratch.Sub("cache.");   // a name the files contract keeps as written
        Directory.CreateDirectory(dotted);
        try { Assert.InRange(new SystemLoad().Disk(FilePath.Parse(scratch.Path) / "cache.").Total, 1, long.MaxValue); }
        finally { Directory.Delete(dotted); }
    }
}
