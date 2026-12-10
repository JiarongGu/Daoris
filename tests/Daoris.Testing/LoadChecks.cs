using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The load contract, written once: the stand-in's tests and each system's derive it.</summary>
public abstract class LoadChecks
{
    /// <summary>The implementation under test, and a folder that exists on the volume it reads.</summary>
    protected abstract (ILoad Load, FilePath Folder) Open();

    [Fact]
    public void The_machine_reads_its_memory_and_processors_and_its_processor_time_only_grows()
    {
        var (load, _) = Open();
        var first = load.Machine();
        var second = load.Machine();
        Assert.InRange(first.MemoryAvailable, 1, first.MemoryTotal);
        Assert.InRange(first.Processors, 1, int.MaxValue);
        Assert.InRange(first.ProcessorBusy, TimeSpan.Zero, first.ProcessorTime);
        Assert.InRange(second.ProcessorTime, first.ProcessorTime, TimeSpan.MaxValue);
        Assert.InRange(second.ProcessorBusy, first.ProcessorBusy, second.ProcessorBusy + (second.ProcessorTime - first.ProcessorTime));
    }

    [Fact]
    public void A_folder_reads_the_space_of_its_volume_and_a_folder_not_there_is_a_fault_of_the_files()
    {
        var (load, folder) = Open();
        var space = load.Disk(folder);
        Assert.InRange(space.Total, 1, long.MaxValue);
        Assert.InRange(space.Free, 0, space.Total);
        Assert.Equal(FileFaultKind.NotFound, Assert.Throws<FileFault>(() => load.Disk(folder / "not-there" / "deeper")).Kind);
    }
}
