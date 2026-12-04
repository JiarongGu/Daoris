using Daoris.Kernel;

namespace Daoris.Kernel.Tests;

/// <summary>The machine a test sets: what it reads, and nothing of the real one's load. One file, linked into each test project that needs it.</summary>
sealed class TestMachine : IMachine
{
    public const long GB = 1L << 30;

    public long? Memory { get; set; } = 64 * GB;
    public double? Idle { get; set; } = 16;
    public int Cores { get; set; } = 16;
    public long? Disk { get; set; } = long.MaxValue;

    public Reading Read() => new(Memory, Idle, Cores);

    public long? DiskFree(string path) => Disk;
}
