using Daoris.Hal.Protocol;

namespace Daoris.Admission;

public sealed record Cost(long Memory, double Processors);

/// <summary>Key names comparable work within one family. Span is a program's own budget.</summary>
public sealed record Demand(string Kind, string Key, string Repository, string Session, Cost? Estimate = null, TimeSpan? Span = null)
{
    public const string SessionKind = "session", ProgramKind = "program";
    internal string History => $"{Kind}/{Key}";
}

public sealed record Grant(bool Squeezed, TimeSpan? Bound);
public sealed record RoomWait(string Reading, double Available, double Need, string Behind);

/// <summary>The live attachment returned by admission. Dispose withdraws a wait or releases
/// a failed run. Complete releases successful work with the final readings of its groups.</summary>
public sealed class Ticket : IDisposable
{
    readonly TimeProvider clock;
    readonly Action<Ticket> release;
    readonly Dictionary<string, GroupUsage?> groups = [];
    readonly TaskCompletionSource<Grant> granted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    long? start;
    double seconds;
    int ended;

    internal Ticket(Demand demand, long owner, TimeProvider clock, Action<Ticket> release)
    {
        Ask = demand;
        Owner = owner;
        Since = clock.GetTimestamp();
        this.clock = clock;
        this.release = release;
    }

    internal Demand Ask { get; }
    internal long Owner { get; }
    internal long Since { get; }
    internal bool Ended => Volatile.Read(ref ended) != 0;
    internal Cost? Sample { get; private set; }
    public Task<Grant> Granted => granted.Task;
    public Task Released => released.Task;
    volatile RoomWait? wait;
    public RoomWait? Wait => wait;
    internal void Waiting(RoomWait? why) => wait = why;
    internal void Give(Grant grant) => granted.TrySetResult(grant);

    public void Track(string group)
    {
        lock (groups)
        {
            start ??= clock.GetTimestamp();
            groups.Add(group, null);
        }
    }

    public void Finished(string group, GroupUsage? usage)
    {
        lock (groups)
        {
            if (!groups.ContainsKey(group)) return;
            groups[group] = usage;
            seconds = clock.GetElapsedTime(start!.Value).TotalSeconds;
        }
    }

    internal string[] Running()
    {
        lock (groups) return [.. groups.Where(g => g.Value is null).Select(g => g.Key)];
    }

    public void Complete() => End(true);
    public void Dispose() => End(false);

    void End(bool success)
    {
        if (Interlocked.Exchange(ref ended, 1) != 0) return;
        if (success && Granted.IsCompletedSuccessfully)
            lock (groups)
            {
                if (seconds > 0 && !groups.ContainsValue(null))
                {
                    var peak = groups.Values.Sum(g => g!.MemoryPeak);
                    var cpu = groups.Values.Sum(g => g!.Processor.TotalSeconds);
                    if (peak > 0 || cpu > 0) Sample = new(peak, cpu / seconds);
                }
            }
        release(this);
    }

    internal void Retire()
    {
        Interlocked.Exchange(ref ended, 1);
        granted.TrySetCanceled();
        released.TrySetResult();
    }
}
