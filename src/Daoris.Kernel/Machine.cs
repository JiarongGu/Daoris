namespace Daoris.Kernel;

/// <summary>What the machine reads now: free memory in bytes, idle processors (the idle share since the last sampling times the count) and the count. A
/// dimension that cannot be read is null and is not judged. <paramref name="At"/> is when the processors were sampled, where they are sampled and not read
/// at once: what was admitted after it is not in the reading yet.</summary>
public sealed record Reading(long? MemoryFree, double? ProcessorsIdle, int Processors, DateTimeOffset? At = null);

/// <summary>What a process and everything it started have used: the job's peak memory in bytes and the processor time of all of it.</summary>
public sealed record ProcessUsage(long PeakMemory, TimeSpan Cpu);

/// <summary>The measure behind the scheduler: one reading of the machine and the free bytes of the drive a path is on. A test gives its own.</summary>
public interface IMachine
{
    Reading Read();

    long? DiskFree(string path);
}

/// <summary>A machine nothing is read of (anywhere but Windows): everything is admitted. Its processor count is given (the Host reads it): the kernel reads
/// no machine.</summary>
public sealed class Unmeasured(int processors) : IMachine
{
    public Reading Read() => new(null, null, processors);

    public long? DiskFree(string path) => null;
}
