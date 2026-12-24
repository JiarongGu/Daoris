namespace Daoris.Admission;

/// <summary>What work asks for. Key names comparable work within one family and repository. Only programs supply a run budget, and one without
/// it runs until it ends by itself or its owner ends it.</summary>
public sealed record Demand(string Kind, string Key, string Repository, string Session, Cost? Estimate = null,
    TimeSpan? Span = null, bool NoWait = false)
{
    public const string SessionKind = "session", ProgramKind = "program";
    public static readonly TimeSpan SessionPatience = TimeSpan.FromSeconds(30);
    internal TimeSpan Patience => Kind == SessionKind ? SessionPatience : Span ?? SessionPatience;

    /// <summary>Whether it says whose work it is, what to compare it with, and amounts that can be weighed.</summary>
    public bool IsComplete() => this is { Kind: SessionKind or ProgramKind, Key.Length: > 0, Repository: not null, Session.Length: > 0 }
        && Estimate is not ({ Memory: < 0 } or { Processors: < 0 }) && !(Span <= TimeSpan.Zero) && !(Span > TimeSpan.MaxValue / 3);
}

public sealed record Grant(bool Squeezed, TimeSpan? Bound);
public sealed record RoomWait(string Reading, double Available, double Need, string Behind);

/// <summary>A live wait or place. Dispose withdraws the wait or releases the place.
/// A session can report several runs under their own keys while holding the same estimate.</summary>
public sealed class Ticket : IDisposable
{
    readonly Action<Ticket> release;
    readonly Action<Demand, Cost> learn;
    readonly HashSet<string> groups = [];
    readonly TaskCompletionSource<Grant> granted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource firstLook = new(TaskCreationOptions.RunContinuationsAsynchronously);
    const int Pending = 0, Held = 1, Closed = 2;
    int state;

    internal Ticket(Demand demand, long owner, TimeSpan now, Action<Ticket> release, Action<Demand, Cost> learn)
    {
        Ask = demand;
        Owner = owner;
        Asked = now;
        Due = now + demand.Patience;
        this.release = release;
        this.learn = learn;
    }

    public Demand Ask { get; }
    internal long Owner { get; }
    internal TimeSpan Asked { get; }
    internal TimeSpan Due { get; private set; }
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

    /// <summary>Hold on until the same session's next ticket has taken this place over, so nobody else gets it in between.</summary>
    public void GiveWayTo(Ticket next) => _ = next.FirstLook.ContinueWith(_ => Dispose(), TaskScheduler.Default);

    // Its turn, its explanation and, where it held one, the place at this ticket's own estimate.
    internal void TakeOver(Ticket before, Cost estimate)
    {
        Due = before.Due;
        wait = before.wait;
        if (before.Granted.IsCompletedSuccessfully) Give(estimate, before.Granted.Result);
        before.Retire();
    }

    /// <summary>A group whose use now counts against this place, until it is finished.</summary>
    public void Track(string group) { lock (groups) groups.Add(group); }
    public void Finished(string group) { lock (groups) groups.Remove(group); }
    internal string[] Running() { lock (groups) return [.. groups]; }
    public void Learn(string key, Cost cost) => learn(Ask with { Key = key }, cost);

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
