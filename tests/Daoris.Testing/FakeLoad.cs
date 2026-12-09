using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The load contract in memory: the machine reads what the test set, its processor time growing with the clock
/// given (every processor's time, a <see cref="Busy"/> share of it busy), and a folder of the files given reads
/// <see cref="Space"/>. Held to the system's rules by <see cref="LoadChecks"/>.</summary>
public sealed class FakeLoad(IFiles files, TimeProvider? time = null) : ILoad
{
    readonly TimeProvider clock = time ?? TimeProvider.System;
    readonly object gate = new();
    long? lastAt;
    TimeSpan busy, total;

    public long MemoryTotal { get; set; } = 32L << 30;
    public long MemoryAvailable { get; set; } = 16L << 30;
    public int Processors { get; set; } = 8;
    public double Busy { get; set; } = 0.25;
    public DiskSpace Space { get; set; } = new(1L << 40, 1L << 39);

    public MachineLoad Machine()
    {
        lock (gate)
        {
            var now = clock.GetTimestamp();
            var passed = lastAt is { } at ? clock.GetElapsedTime(at, now) * Processors : TimeSpan.Zero;   // each reading adds what passed at the share set then
            (lastAt, total, busy) = (now, total + passed, busy + passed * Busy);
            return new(clock.GetElapsedTime(0, now), MemoryTotal, MemoryAvailable, busy, total, Processors);
        }
    }

    public DiskSpace Disk(FilePath folder) => files.StatAsync(folder).AsTask().GetAwaiter().GetResult() is { Kind: EntryKind.Folder }
        ? Space
        : throw new DirectoryNotFoundException($"'{folder}' is not a folder");
}
