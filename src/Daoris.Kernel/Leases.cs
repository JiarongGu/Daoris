namespace Daoris.Kernel;

/// <summary>What a lease shows: Place is 0 while held, else the 1-based position in the queue.</summary>
public sealed record LeaseView(string Holder, string Reason, DateTimeOffset Since, int Place);

/// <summary>The machine queue: places of a kind, first asked first served. Held leases and waits are files, so a restart keeps
/// each wait's place; a lease whose holder process is gone is freed at the next take.</summary>
public sealed class Leases
{
    static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(25);
    static readonly TimeSpan LockWait = TimeSpan.FromSeconds(30);

    internal sealed record Entry(string Id, string Holder, string Reason, DateTimeOffset Since, int Pid, DateTimeOffset PidStart, bool Held);
    internal sealed record Queue(List<Entry> Entries);

    readonly FileStore store;
    readonly IClock clock;

    public Leases(FileStore store, IClock clock)
    {
        this.store = store;
        this.clock = clock;
    }

    public async Task<Lease> TakeAsync(string kind, int places, string holder, string reason, CancellationToken ct)
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var selfStart = new DateTimeOffset(self.StartTime);
        var id = "";
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                using (store.Lock(Name(kind), LockWait))
                {
                    var queue = Load(kind);
                    queue.Entries.RemoveAll(e => e.Held && !Alive(e));
                    if (id.Length == 0)
                    {
                        // A wait left by a restarted process of the same holder keeps its place.
                        var adopted = queue.Entries.FindIndex(e => !e.Held && e.Holder == holder && e.Reason == reason && !Alive(e));
                        id = adopted >= 0 ? queue.Entries[adopted].Id : Guid.NewGuid().ToString("N");
                        var entry = new Entry(id, holder, reason, adopted >= 0 ? queue.Entries[adopted].Since : clock.Now, self.Id, selfStart, false);
                        if (adopted >= 0) queue.Entries[adopted] = entry; else queue.Entries.Add(entry);
                    }
                    var first = queue.Entries.FirstOrDefault(e => !e.Held && Alive(e));
                    var index = queue.Entries.FindIndex(e => e.Id == id);
                    if (first?.Id == id && queue.Entries.Count(e => e.Held) < places)
                    {
                        queue.Entries[index] = queue.Entries[index] with { Held = true };
                        store.Write(Name(kind), queue);
                        return new Lease(this, kind, holder, id);
                    }
                    store.Write(Name(kind), queue);
                }
                await Task.Delay(Poll, ct);
            }
        }
        catch
        {
            if (id.Length > 0) Release(kind, id);
            throw;
        }
    }

    public IReadOnlyList<LeaseView> Of(string kind)
    {
        using var _ = store.Lock(Name(kind), LockWait);
        var entries = Load(kind).Entries;
        var held = entries.Where(e => e.Held && Alive(e)).Select(e => new LeaseView(e.Holder, e.Reason, e.Since, 0));
        var waiting = entries.Where(e => !e.Held).Select((e, i) => new LeaseView(e.Holder, e.Reason, e.Since, i + 1));
        return held.Concat(waiting).ToList();
    }

    internal void Release(string kind, string id)
    {
        using var _ = store.Lock(Name(kind), LockWait);
        var queue = Load(kind);
        if (queue.Entries.RemoveAll(e => e.Id == id) > 0) store.Write(Name(kind), queue);
    }

    static bool Alive(Entry e) => HeldProcesses.IsRunning(e.Pid, e.PidStart);

    static string Name(string kind) => "lease-" + kind;

    Queue Load(string kind) => store.Read<Queue>(Name(kind)) ?? new Queue([]);
}

public sealed class Lease : IAsyncDisposable
{
    readonly Leases owner;
    readonly string id;
    int released;

    internal Lease(Leases owner, string kind, string holder, string id)
    {
        this.owner = owner;
        this.id = id;
        Kind = kind;
        Holder = holder;
    }

    public string Kind { get; }
    public string Holder { get; }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref released, 1) == 0) owner.Release(Kind, id);
        return ValueTask.CompletedTask;
    }
}
