using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The load contract, written once: the stand-in's tests and each system's derive it.</summary>
public abstract class LoadChecks
{
    /// <summary>The implementation under test on the clock given, and a folder that exists on the volume it reads.</summary>
    protected abstract (ILoad Load, FilePath Folder, ManualClock Clock) Open();

    [Fact]
    public async Task The_machine_reads_its_memory_and_processors_on_the_clock_given_and_its_processor_time_grows()
    {
        var (load, _, clock) = Open();
        var first = load.Machine();
        clock.Advance(TimeSpan.FromSeconds(5));
        await Task.Delay(100);   // time passes for a real machine too
        var second = load.Machine();
        Assert.InRange(first.MemoryAvailable, 1, first.MemoryTotal);
        Assert.InRange(first.Processors, 1, int.MaxValue);
        Assert.InRange(first.ProcessorBusy, TimeSpan.Zero, first.ProcessorTime);
        Assert.Equal(TimeSpan.FromSeconds(5), second.At - first.At);
        Assert.InRange(second.ProcessorTime, first.ProcessorTime + TimeSpan.FromTicks(1), TimeSpan.MaxValue);
        Assert.InRange(second.ProcessorBusy, first.ProcessorBusy, second.ProcessorBusy + (second.ProcessorTime - first.ProcessorTime));
    }

    [Fact]
    public void A_folder_reads_the_space_of_its_volume_and_a_folder_not_there_is_refused()
    {
        var (load, folder, _) = Open();
        var space = load.Disk(folder);
        Assert.InRange(space.Total, 1, long.MaxValue);
        Assert.InRange(space.Free, 0, space.Total);
        Assert.Throws<DirectoryNotFoundException>(() => load.Disk(folder / "not-there" / "deeper"));
    }
}
