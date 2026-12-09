using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The load contract in memory: the machine reads what the test set, its processor time growing with the clock
/// given (every processor's time, a <see cref="Busy"/> share of it busy), and a folder of the files given reads
/// <see cref="Space"/>. Held to the system's rules by <see cref="LoadChecks"/>.</summary>
public sealed class FakeLoad(IFiles files, TimeProvider? time = null) : ILoad
{
    readonly TimeProvider clock = time ?? TimeProvider.System;
    readonly object gate = new();
    long lastAt = (time ?? TimeProvider.System).GetTimestamp();
    TimeSpan busy, total;
    int processors = 8;
    double share = 0.25;

    public long MemoryTotal { get; set; } = 32L << 30;
    public long MemoryAvailable { get; set; } = 16L << 30;

    /// <summary>Its processors from now on: the time before is counted at the number set before.</summary>
    public int Processors
    {
        get { lock (gate) return processors; }
        set { lock (gate) { Accrue(); processors = value; } }
    }

    /// <summary>The busy share from now on: the time before is counted at the share set before.</summary>
    public double Busy
    {
        get { lock (gate) return share; }
        set { lock (gate) { Accrue(); share = value; } }
    }

    public DiskSpace Space { get; set; } = new(1L << 40, 1L << 39);

    public MachineLoad Machine()
    {
        lock (gate)
        {
            Accrue();
            return new(clock.GetElapsedTime(0, lastAt), MemoryTotal, MemoryAvailable, busy, total, processors);
        }
    }

    /// <summary>The time since the last count, every processor's, a share of it busy.</summary>
    void Accrue()
    {
        var now = clock.GetTimestamp();
        var passed = clock.GetElapsedTime(lastAt, now) * processors;
        (lastAt, total, busy) = (now, total + passed, busy + passed * share);
    }

    public DiskSpace Disk(FilePath folder) => files.StatAsync(folder).AsTask().GetAwaiter().GetResult() is { Kind: EntryKind.Folder }
        ? Space
        : throw new DirectoryNotFoundException($"'{folder}' is not a folder");
}
