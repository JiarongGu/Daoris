using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The load contract, written once: the stand-in's tests and each system's derive it.</summary>
public abstract class LoadChecks
{
    protected abstract ILoad Open();

    [Fact]
    public void The_machine_reads_its_memory_and_processors_and_its_processor_time_only_grows()
    {
        var load = Open();
        var first = load.Machine();
        var second = load.Machine();
        Assert.InRange(first.MemoryAvailable, 1, first.MemoryTotal);
        Assert.InRange(first.Processors, 1, int.MaxValue);
        Assert.InRange(first.ProcessorBusy, TimeSpan.Zero, first.ProcessorTime);
        Assert.InRange(second.ProcessorTime, first.ProcessorTime, TimeSpan.MaxValue);
        Assert.InRange(second.ProcessorBusy, first.ProcessorBusy, first.ProcessorBusy + (second.ProcessorTime - first.ProcessorTime));
    }
}
