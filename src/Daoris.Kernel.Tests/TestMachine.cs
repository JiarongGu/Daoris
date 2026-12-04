using Daoris.Kernel;

namespace Daoris.Kernel.Tests;

/// <summary>The machine a test sets: what it reads, and nothing of the real one's load. One file, linked into each test project that needs it.</summary>
sealed class TestMachine : IMachine
{
    public const long GB = 1L << 30;

    public long? Memory { get; set; } = 64 * GB;
    public double? Idle { get; set; } = 16;
    public int Cores { get; set; } = 16;
    /// <summary>When the processors were sampled; none: the reading is as of now.</summary>
    public DateTimeOffset? At { get; set; }
    public long? Disk { get; set; } = long.MaxValue;

    public Reading Read() => new(Memory, Idle, Cores, At);

    public long? DiskFree(string path) => Disk;
}
