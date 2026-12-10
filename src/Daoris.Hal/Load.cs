namespace Daoris.Hal;

/// <summary>The platform's clock, which every reading and every cap reached tells its moment on: the time since the clock's
/// own zero, by its timestamp, so a test's clock moves it as the test drives it.</summary>
public static class PlatformClock
{
    public static TimeSpan Now(TimeProvider time) => At(time, time.GetTimestamp());

    /// <summary>The moment of a timestamp already taken from the clock.</summary>
    public static TimeSpan At(TimeProvider time, long timestamp) => time.GetElapsedTime(0, timestamp);
}

/// <summary>What a tree or a group has used, read at once (<see cref="ITree.Measure"/>, <see cref="IGroup.Measure"/>): its
/// memory now and at its peak, as committed memory (what the system has promised its processes as their own, not what
/// they share), the processor time it has had, and its processes alive (on Windows a program's console host among them),
/// each counting what already ended in it. <see cref="At"/> is the reading's moment on the platform's clock: a rate is
/// two readings apart, the asker choosing the period.</summary>
public readonly record struct Usage(TimeSpan At, long Memory, long MemoryPeak, TimeSpan Processor, int Processes)
{
    /// <summary>The processors' worth used between two readings of one thing (1.5: one processor and a half all the while);
    /// none when no time passed from the first to the second.</summary>
    public static double Processors(Usage earlier, Usage later) =>
        later.At > earlier.At ? (later.Processor - earlier.Processor) / (later.At - earlier.At) : 0;
}

/// <summary>The machine, read at once: its memory, all of it and what is free to give (what a program can be given without
/// the system writing another's pages out), its processor time and how much of it was busy, both counted from its start
/// over every processor, and how many processors it has.</summary>
public readonly record struct MachineLoad(TimeSpan At, long MemoryTotal, long MemoryAvailable, TimeSpan ProcessorBusy, TimeSpan ProcessorTime, int Processors)
{
    /// <summary>The share of all its processor time the machine was busy between two readings, from 0 to 1; none when no
    /// processor time passed from the first to the second.</summary>
    public static double Busy(MachineLoad earlier, MachineLoad later) =>
        later.ProcessorTime > earlier.ProcessorTime ? Math.Clamp((later.ProcessorBusy - earlier.ProcessorBusy) / (later.ProcessorTime - earlier.ProcessorTime), 0, 1) : 0;
}

/// <summary>A volume's space as Daoris's user has it: all of it (less than the volume's under a per-user quota), and what
/// Daoris may still write there.</summary>
public readonly record struct DiskSpace(long Total, long Free);

/// <summary>The machine's load, read fresh at each call: nothing is sampled in the background, and nothing is kept.</summary>
public interface ILoad
{
    MachineLoad Machine();

    /// <summary>The space of the volume holding the folder; a folder not there is refused (<see cref="DirectoryNotFoundException"/>).</summary>
    DiskSpace Disk(FilePath folder);
}
