namespace Daoris.Hal;

/// <summary>Memory is committed (promised to its processes, not shared); the peak and processor time count what already
/// ended in it, Processes only those alive; no moment is carried.</summary>
public readonly record struct Usage(long Memory, long MemoryPeak, TimeSpan Processor, int Processes)
{
    /// <summary>Something that ran in it is not in these figures, such as a program at a site. They are the least it can be.</summary>
    public bool Partial { get; init; }
}

/// <summary>Processor times count from the system's start; MemoryAvailable is what can be given without paging another's out.</summary>
public readonly record struct MachineLoad(long MemoryTotal, long MemoryAvailable, TimeSpan ProcessorBusy, TimeSpan ProcessorTime, int Processors);

/// <summary>Read fresh at each call: nothing is sampled in the background or kept.</summary>
public interface ILoad
{
    MachineLoad Machine();
}
