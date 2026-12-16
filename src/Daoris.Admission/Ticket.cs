namespace Daoris.Admission;

public sealed record Cost(long Memory, double Processors);

/// <summary>Key names comparable work within one family. Only programs supply a run budget.</summary>
public sealed record Demand(string Kind, string Key, string Repository, string Session, Cost? Estimate = null,
    TimeSpan? Span = null, bool NoWait = false)
{
    public const string SessionKind = "session", ProgramKind = "program";
    public static readonly TimeSpan SessionPatience = TimeSpan.FromSeconds(30);
    internal TimeSpan Patience => Kind == SessionKind ? SessionPatience : Span ?? SessionPatience;
    internal string History(string key) => $"{Kind}/{key}";
}

public sealed record Grant(bool Squeezed, TimeSpan? Bound);
public sealed record RoomWait(string Reading, double Available, double Need, string Behind);

/// <summary>The live attachment returned by admission. Dispose withdraws a wait or releases a place.
/// A session can report several runs under their own keys while holding the same estimate.</summary>
public sealed class Ticket : IDisposable
{
    readonly Action<Ticket> release;
    readonly Action<string, Cost> learn;
    readonly HashSet<string> groups = [];
    readonly TaskCompletionSource<Grant> granted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource firstLook = new(TaskCreationOptions.RunContinuationsAsynchronously);
    const int Pending = 0, Held = 1, Closed = 2;
    int state;

    internal Ticket(Demand demand, long owner, TimeSpan now, Action<Ticket> release, Action<string, Cost> learn)
    {
        Ask = demand;
        Owner = owner;
        Due = now + demand.Patience;
        this.release = release;
        this.learn = learn;
    }

    public Demand Ask { get; }
    internal long Owner { get; }
    internal TimeSpan Due { get; }
    internal Cost? Estimate { get; private set; }
    internal bool Ended => Volatile.Read(ref state) == Closed;
    /// <summary>The first decision, load fault or withdrawal. A NoWait ticket is then granted or cancelled.</summary>
    public Task FirstLook => firstLook.Task;
    internal void Looked() => firstLook.TrySetResult();
    public Task<Grant> Granted => granted.Task;
    volatile RoomWait? wait;
    public RoomWait? Wait => wait;
    internal void Waiting(RoomWait? why) => wait = why;
    internal void Give(Cost estimate, Grant grant)
    {
        if (Interlocked.CompareExchange(ref state, Held, Pending) != Pending) return;
        Estimate = estimate;
        granted.SetResult(grant);
    }

    public void Track(string group) { lock (groups) groups.Add(group); }
    public void Finished(string group) { lock (groups) groups.Remove(group); }
    internal string[] Running() { lock (groups) return [.. groups]; }
    public void Learn(string key, Cost cost) => learn(Ask.History(key), cost);

    public void Dispose()
    {
        if (Retire()) release(this);
    }

    internal bool Retire()
    {
        var was = Interlocked.Exchange(ref state, Closed);
        if (was == Pending)
        {
            granted.SetCanceled();
            Looked();
        }
        return was != Closed;
    }
}
