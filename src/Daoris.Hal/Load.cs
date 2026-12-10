namespace Daoris.Hal;

/// <summary>Memory is committed memory (promised to its processes, not shared); each counts what already ended in it; no moment is carried.</summary>
public readonly record struct Usage(long Memory, long MemoryPeak, TimeSpan Processor, int Processes);

/// <summary>Processor times count from the system's start over every processor; MemoryAvailable is what can be given without paging another's out.</summary>
public readonly record struct MachineLoad(long MemoryTotal, long MemoryAvailable, TimeSpan ProcessorBusy, TimeSpan ProcessorTime, int Processors)
{
    /// <summary>From 0 to 1; 0 when no processor time passed between the readings.</summary>
    public static double Busy(MachineLoad earlier, MachineLoad later) =>
        later.ProcessorTime > earlier.ProcessorTime ? Math.Clamp((later.ProcessorBusy - earlier.ProcessorBusy) / (later.ProcessorTime - earlier.ProcessorTime), 0, 1) : 0;
}

/// <summary>Total is less than the volume's under a per-user quota; Free is what Daoris may still write.</summary>
public readonly record struct DiskSpace(long Total, long Free);

/// <summary>Read fresh at each call: nothing is sampled in the background or kept.</summary>
public interface ILoad
{
    MachineLoad Machine();

    /// <summary>A folder not there is a <see cref="FileFault"/> of kind <see cref="FileFaultKind.NotFound"/>.</summary>
    DiskSpace Disk(FilePath folder);
}
