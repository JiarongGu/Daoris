using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The load contract in memory: the machine reads what the test set, its processor time growing with the clock
/// given (every processor's time, a <see cref="Busy"/> share of it busy). Held to the system's rules by
/// <see cref="LoadChecks"/>.</summary>
public sealed class FakeLoad(TimeProvider clock) : ILoad
{
    readonly object gate = new();
    long lastAt = clock.GetTimestamp();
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

    public MachineLoad Machine()
    {
        lock (gate)
        {
            Accrue();
            return new(MemoryTotal, MemoryAvailable, busy, total, processors);
        }
    }

    /// <summary>The time since the last count, every processor's, a share of it busy.</summary>
    void Accrue()
    {
        var now = clock.GetTimestamp();
        var passed = clock.GetElapsedTime(lastAt, now) * processors;
        (lastAt, total, busy) = (now, total + passed, busy + passed * share);
    }
}
