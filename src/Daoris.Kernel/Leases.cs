namespace Daoris.Kernel;

/// <summary>What a lease shows: Place is 0 while held, else the 1-based position in the queue.</summary>
public sealed record LeaseView(string Holder, string Reason, DateTimeOffset Since, int Place);

/// <summary>The machine queue: places of a kind, first asked first served. Held leases and waits are files, so a restart keeps
/// each wait's place; a lease whose holder process is gone is freed at the next take. A wait whose process is gone stays for
/// <see cref="Grace"/> so its caller, back after a restart with the same token, takes its place again; after that it is swept.</summary>
public sealed class Leases
{
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(15);

    static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(250);
    static readonly TimeSpan LockWait = TimeSpan.FromSeconds(30);

    internal sealed record Entry(string Id, string Holder, string Reason, DateTimeOffset Since, int Pid, DateTimeOffset PidStart, bool Held, string Token);
    internal sealed record Queue(List<Entry> Entries);

    readonly FileStore store;
    readonly IClock clock;

    public Leases(FileStore store, IClock clock)
    {
        this.store = store;
        this.clock = clock;
    }

    /// <param name="token">Names the caller across restarts: a wait left by a dead process is taken back only by its own token.</param>
    /// <param name="queued">Called once, when the caller stands in the queue and must wait for its place (not when it was served at once).</param>
    public async Task<Lease> TakeAsync(string kind, int places, string holder, string reason, string token, CancellationToken ct, Action? queued = null)
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var selfStart = new DateTimeOffset(self.StartTime);
        var id = "";
        var told = false;
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                using (await store.LockAsync(Name(kind), LockWait, ct))
                {
                    var queue = Load(kind);
                    var dirty = false;
                    if (id.Length == 0)
                    {
                        var adopted = queue.Entries.FindIndex(e => !e.Held && e.Token == token && !Alive(e));
                        id = adopted >= 0 ? queue.Entries[adopted].Id : Guid.NewGuid().ToString("N");
                        var entry = new Entry(id, holder, reason, adopted >= 0 ? queue.Entries[adopted].Since : clock.Now, self.Id, selfStart, false, token);
                        if (adopted >= 0) queue.Entries[adopted] = entry; else queue.Entries.Add(entry);
                        dirty = true;
                    }
                    dirty |= queue.Entries.RemoveAll(e => !Alive(e) && (e.Held || clock.Now - e.Since > Grace)) > 0;
                    var first = queue.Entries.FirstOrDefault(e => !e.Held && Alive(e));
                    if (first?.Id == id && queue.Entries.Count(e => e.Held) < places)
                    {
                        var index = queue.Entries.FindIndex(e => e.Id == id);
                        queue.Entries[index] = queue.Entries[index] with { Held = true };
                        store.Write(Name(kind), queue);
                        return new Lease(this, kind, holder, id);
                    }
                    if (dirty) store.Write(Name(kind), queue);
                }
                if (!told) { told = true; queued?.Invoke(); }
                await Task.Delay(Poll, ct);
            }
        }
        catch
        {
            // The cleanup must not replace the cancellation (or fault) that ended the wait.
            if (id.Length > 0) { try { await ReleaseAsync(kind, id); } catch (Exception) { } }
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

    internal async Task ReleaseAsync(string kind, string id)
    {
        using var _ = await store.LockAsync(Name(kind), LockWait, CancellationToken.None);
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

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref released, 1) == 0) await owner.ReleaseAsync(Kind, id);
    }
}
