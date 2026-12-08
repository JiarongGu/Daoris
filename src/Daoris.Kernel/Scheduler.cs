using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Kernel;

/// <summary>Every catalogue key the scheduler says; Words.json holds each in English and Chinese.</summary>
public static class MachineWords
{
    public const string WaitsMemory = "machine.waits.memory", WaitsProcessor = "machine.waits.processor", WaitsDisk = "machine.waits.disk";
}

/// <summary>What a work takes of the machine: memory in bytes, processors in use, and the disk a copy takes.</summary>
public sealed record Cost(long Memory, double Processors, long Disk = 0);

/// <summary>A piece of work asking to start (docs/rebuild/30-scheduler.md). A check, a copy or a session is judged on what the machine reads against its cost; a key
/// (<see cref="Key"/>) is one holder at a time, first asked first served, and is measured by nothing. <paramref name="Patience"/> is the ask's own span, counted
/// from <see cref="Since"/> (the first asking of its owner, kept across a restart; the ask's own time where none): past it a memory or processor wait is admitted
/// squeezed and a disk wait is refused. The holder is the session the work is for, which fairness counts.</summary>
public sealed record AdmissionRequest(string Kind, string Holder, string Name, TimeSpan Patience)
{
    public const string Check = "check", Copy = "copy", Session = "session", Exclusive = "key";

    public string Repo { get; init; } = "";
    public DateTimeOffset? Since { get; init; }
    /// <summary>Where a copy will be made: the drive it is on is the disk judged.</summary>
    public string? Path { get; init; }
    /// <summary>What the work is judged to cost until its own history says: a copy's is the size of the repository's working tree.</summary>
    public Cost? Estimate { get; init; }

    /// <summary>One holder at a time under the key (one landing per line, one git writer per repository).</summary>
    public static AdmissionRequest Key(string key, string holder) => new(Exclusive, holder, key, TimeSpan.Zero);
}

/// <summary>One piece of work as the window lists it: what it is, whose, since when, and where it waits the reason the judge gave and the bound it is admitted at anyway.</summary>
public sealed record Listed(string Kind, string Holder, string Name, string Repo, DateTimeOffset Since, bool Waiting, Words? Why, DateTimeOffset? Until);

/// <summary>Where an ask stands under a key: Position is 0 while held, else the 1-based position in the queue.</summary>
public sealed record Standing(string Holder, int Position);

/// <summary>A lease taken: disposing it gives it back. A check granted short of the machine has a longer span (<see cref="Stretch"/>); one that waited past its patience is <see cref="Squeezed"/>.
/// What the work took is learned only where its caller says it ended on its own (<see cref="Teach"/>): a kill or an early red teaches nothing.</summary>
public sealed class AdmissionLease : IAsyncDisposable
{
    readonly Scheduler owner;
    internal readonly Scheduler.Item Item;
    int released;

    internal AdmissionLease(Scheduler owner, Scheduler.Item item)
    {
        this.owner = owner;
        Item = item;
    }

    public bool Squeezed { get; internal set; }
    public TimeSpan Waited { get; internal set; }
    internal double Factor { get; set; } = 1;

    /// <summary>The span a work granted short of the processors or memory it needs runs under: its own, times need over room, at most three times.</summary>
    public TimeSpan Stretch(TimeSpan span) => span * Factor;

    /// <summary>The process this lease is for: its peak memory and processor time, read from its job, are what it has taken so far.</summary>
    public void Watch(HeldProcess process)
    {
        var granted = Item.GrantedAt;
        Item.Used = () => process.Usage is { } u ? new Cost(u.PeakMemory, u.Cpu.TotalSeconds / Math.Max((owner.Now - granted).TotalSeconds, 1)) : null;
    }

    /// <summary>What the work has taken so far, where the caller measured it (a copy's disk).</summary>
    public void Spent(Cost used) => Item.Used = () => used;

    /// <summary>The work ended on its own: what it took is learned when the lease is given back.</summary>
    public void Teach() => Item.Teach = true;

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref released, 1) == 0) owner.Release(Item);
        return default;
    }
}

/// <summary>An ask in the queue (<see cref="Scheduler.Queue"/>): it keeps its place in the fair order until it is granted, past its patience squeezed, or withdrawn. Its owner never
/// has to await it: it looks at <see cref="Lease"/> again when the scheduler says it changed.</summary>
public sealed class Ticket
{
    readonly Scheduler owner;
    readonly Scheduler.Item item;

    internal Ticket(Scheduler owner, Scheduler.Item item) => (this.owner, this.item) = (owner, item);

    /// <summary>The lease once granted; null while the ask waits.</summary>
    public AdmissionLease? Lease => item.Source.Task.IsCompletedSuccessfully ? item.Source.Task.Result : null;

    /// <summary>The lease, awaited (a one-shot run's); cancelled, the ask leaves the queue.</summary>
    public Task<AdmissionLease> GrantedAsync(CancellationToken ct)
    {
        if (ct.CanBeCanceled && !item.Source.Task.IsCompleted) { var withdrawn = ct.Register(() => owner.Withdraw(item, ct)); _ = item.Source.Task.ContinueWith(_ => withdrawn.Dispose(), TaskScheduler.Default); }
        return item.Source.Task;   // itself: granted at a look, it is complete when the look returns
    }

    /// <summary>Gives back what the ticket holds: its place in the queue, or the lease it was granted and nobody used.</summary>
    public void Withdraw()
    {
        if (!owner.Withdraw(item, CancellationToken.None) && Lease is { } lease) _ = lease.DisposeAsync();
    }
}

/// <summary>The one scheduler of a host's work, in memory (docs/rebuild/30-scheduler.md): what may run now is the machine's reading against what that work took the last time it
/// ran, and nothing is stored but those costs. Daoris first, everyone squeezes: nothing is reserved for what is not Daoris's, so with nothing of its own held an ask is
/// admitted whatever the reading, and an ask past its patience is admitted over a busy reading. A look runs at each ask and release and, while anything but a key waits and only then,
/// at a beat of its own: load outside Daoris changes with no event. An owner awaits its lease (<see cref="TakeAsync"/>), or holds a ticket it does not await (<see cref="Queue"/>) and looks again when told <see cref="Changed"/>.</summary>
public sealed class Scheduler : IDisposable
{
    /// <summary>What a check is judged on until its own key has run: measured on this repository's own check.</summary>
    public static readonly Cost CheckPrior = new(2L << 30, 2);

    /// <summary>What a session is judged on until its own key has run: an estimate (an agent process and what it starts), not yet measured by the product.</summary>
    public static readonly Cost SessionPrior = new(1L << 30, 1);

    /// <summary>How often the measure is read again while something waits on it.</summary>
    public static readonly TimeSpan Beat = TimeSpan.FromSeconds(5);

    const double Over = 1.1, Stretched = 3;
    const int Remembered = 3;

    internal sealed class Item(AdmissionRequest ask, long seq, DateTimeOffset asked)
    {
        public readonly AdmissionRequest Request = ask;
        public readonly long Seq = seq;
        public readonly DateTimeOffset Asked = asked;
        public readonly TaskCompletionSource<AdmissionLease> Source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public DateTimeOffset Since => Request.Since ?? Asked;
        public DateTimeOffset Bound => Since + Request.Patience;
        public Words? Why;
        public Cost Cost = new(0, 0);
        public DateTimeOffset GrantedAt;
        public Func<Cost?>? Used;
        public bool Teach;
        public bool Sessional => Request.Kind == Daoris.Kernel.AdmissionRequest.Session;
        public bool Exclusive => Request.Kind == Daoris.Kernel.AdmissionRequest.Exclusive;
        public bool Measured => Request.Kind is Daoris.Kernel.AdmissionRequest.Check or Daoris.Kernel.AdmissionRequest.Session;
    }

    enum AdmissionDecision { Wait, Admit, Squeeze, Refuse }

    readonly IMachine machine;
    readonly TimeProvider clock;
    readonly FileStore? store;
    readonly object sync = new(), writing = new();
    readonly List<Item> waiting = [];
    readonly List<Item> held = [];
    Dictionary<string, List<Cost>>? costs;
    CancellationTokenSource? beating;
    long seq;

    public Scheduler(IMachine machine, TimeProvider clock, FileStore? costs = null)
    {
        this.machine = machine;
        this.clock = clock;
        store = costs;
    }

    /// <summary>Told after each ask, release and look that may have moved a place or a reason.</summary>
    public event Action? Changed;

    internal DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>The lease at once if the ask may start, else when it may; cancelled, it leaves the queue. A disk that stayed short past the patience refuses (<see cref="Refused"/>).</summary>
    public Task<AdmissionLease> TakeAsync(AdmissionRequest ask, CancellationToken ct) => ct.IsCancellationRequested ? Task.FromCanceled<AdmissionLease>(ct) : Queue(ask).GrantedAsync(ct);

    /// <summary>The ask put in the queue and judged at once; its ticket keeps its place until it is granted or withdrawn, and nobody need await it.</summary>
    public Ticket Queue(AdmissionRequest ask)
    {
        Item item;
        lock (sync) waiting.Add(item = new Item(ask, ++seq, clock.GetUtcNow()));
        Look();
        return new Ticket(this, item);
    }

    /// <summary>Who holds the key and who waits for it, in the order they will be served.</summary>
    public IReadOnlyList<Standing> Of(string key)
    {
        lock (sync)
            return [.. held.Where(h => h.Exclusive && h.Request.Name == key).Select(h => new Standing(h.Request.Holder, 0)),
                .. waiting.Where(w => w.Exclusive && w.Request.Name == key).OrderBy(w => w.Since).ThenBy(w => w.Seq).Select((w, i) => new Standing(w.Request.Holder, i + 1))];
    }

    /// <summary>The one reader of a wait: the name of the work of this kind and holder, why it waits (the words the window says, in the figures the judge used) and until when it may (its
    /// bound, past which a measured wait is admitted squeezed); null where it does not wait on the machine.</summary>
    public (string Name, Words Why, DateTimeOffset Until)? Wait(string kind, string holder)
    {
        lock (sync) return waiting.FirstOrDefault(w => w.Request.Kind == kind && w.Request.Holder == holder && w.Why is not null) is { } w ? (w.Request.Name, w.Why!, w.Bound) : null;
    }

    /// <summary>What runs and what waits (the keys are left out: the landing says what waits for what), the held first and each in the order it was asked, and the machine's reading the next look will judge on.</summary>
    public (IReadOnlyList<Listed> Items, Reading Reading) Items()
    {
        lock (sync)
            return ([.. held.Where(h => !h.Exclusive).Select(h => new Listed(h.Request.Kind, h.Request.Holder, h.Request.Name, h.Request.Repo, h.GrantedAt, false, null, null)),
                .. waiting.Where(w => !w.Exclusive).OrderBy(w => w.Since).ThenBy(w => w.Seq).Select(w => new Listed(w.Request.Kind, w.Request.Holder, w.Request.Name, w.Request.Repo, w.Since, true, w.Why, w.Bound))], machine.Read());
    }

    /// <summary>Reads the machine and admits every waiting ask that fits, in the fair order.</summary>
    public void Look()
    {
        CancellationTokenSource? beat;
        lock (sync)
        {
            LookLocked();
            beat = Beating();
        }
        if (beat is not null) _ = BeatAsync(beat);   // outside the lock: its first look may run at once
        Changed?.Invoke();
    }

    public void Dispose()
    {
        lock (sync) { beating?.Cancel(); beating = null; }
    }

    // ---- the look ----

    void LookLocked()
    {
        var reading = machine.Read();
        var now = clock.GetUtcNow();
        for (var admitted = true; admitted;)
        {
            admitted = false;
            foreach (var w in Order())
            {
                var (decision, why, factor) = Judge(w, reading, now);
                w.Why = why;
                if (decision == AdmissionDecision.Wait) continue;
                waiting.Remove(w);
                if (decision == AdmissionDecision.Refuse) { w.Source.TrySetException(new Refused(why!)); continue; }
                Admit(w, now, decision == AdmissionDecision.Squeeze, factor);
                admitted = true;
                break;   // what is held changed: the order is walked again
            }
        }
    }

    /// <summary>The keys first, each key's first asked; then the checks, copies and sessions: the repository holding least of its own family (sessions count sessions, checks checks), then the session holding least, then the oldest.</summary>
    IEnumerable<Item> Order() =>
        waiting.Where(w => w.Exclusive).OrderBy(w => w.Since).ThenBy(w => w.Seq)
            .Concat(waiting.Where(w => !w.Exclusive)
                .OrderBy(w => held.Count(h => h.Measured && h.Sessional == w.Sessional && h.Request.Repo == w.Request.Repo))
                .ThenBy(w => held.Count(h => h.Measured && h.Sessional == w.Sessional && h.Request.Holder == w.Request.Holder))
                .ThenBy(w => w.Since).ThenBy(w => w.Seq))
            .ToList();

    (AdmissionDecision, Words?, double) Judge(Item w, Reading reading, DateTimeOffset now)
    {
        var ask = w.Request;
        if (w.Exclusive)
        {
            var first = waiting.Where(o => o.Exclusive && o.Request.Name == ask.Name).OrderBy(o => o.Since).ThenBy(o => o.Seq).First() == w;
            return first && !held.Any(h => h.Exclusive && h.Request.Name == ask.Name) ? (AdmissionDecision.Admit, null, 1) : (AdmissionDecision.Wait, null, 1);   // never over its key
        }
        var cost = w.Cost = CostOfLocked(ask);
        var past = now >= w.Bound;
        if (ask.Kind == AdmissionRequest.Copy)
        {
            if (machine.DiskFree(ask.Path ?? "") is not { } free || free > cost.Disk) return (AdmissionDecision.Admit, null, 1);   // never over the disk
            return (past ? AdmissionDecision.Refuse : AdmissionDecision.Wait, Say(MachineWords.WaitsDisk, ("free", Gb(free)), ("need", Gb(cost.Disk))), 1);
        }
        var (why, factor) = Short(w, cost, reading, now);
        if (why is null) return (AdmissionDecision.Admit, null, 1);
        if (!held.Any(h => h.Measured && h.Sessional == w.Sessional)) return (AdmissionDecision.Admit, null, factor);   // nothing of its own family held (a builder holds its lease only while it works, a check for its run): whatever the reading
        return (past ? AdmissionDecision.Squeeze : AdmissionDecision.Wait, why, factor);
    }

    /// <summary>Why the reading cannot take the work, and by how much it falls short: the memory free less what held work has still to climb to its peak, then the processors idle
    /// less what was admitted since they were sampled. The words say these figures; the factor is the stretch of its span, need over room, at most three. None where it fits.</summary>
    (Words? Why, double Factor) Short(Item w, Cost cost, Reading reading, DateTimeOffset now)
    {
        Words? why = null;
        var factor = 1.0;
        if (reading.MemoryFree is { } free)
        {
            var climb = held.Where(h => h.Measured).Sum(h => Math.Max(0, h.Cost.Memory - (h.Used?.Invoke()?.Memory ?? 0)));
            var room = Math.Max(0, free - climb);
            if (room < cost.Memory)
            {
                why = Say(MachineWords.WaitsMemory, ("free", Gb(room)), ("need", Gb(cost.Memory)));
                factor = Math.Min(Stretched, cost.Memory / (double)Math.Max(room, 1));
            }
        }
        if (reading.ProcessorsIdle is { } idle)
        {
            var need = Math.Min(cost.Processors, reading.Processors);
            var since = reading.At ?? now;
            var coming = held.Where(h => h.Measured && h.GrantedAt >= since).Sum(h => Math.Min(h.Cost.Processors, reading.Processors));
            var room = Math.Max(0, idle - coming);
            if (room < need)
            {
                why ??= Say(MachineWords.WaitsProcessor, ("idle", One(room)), ("all", reading.Processors.ToString(CultureInfo.InvariantCulture)), ("need", One(need)));
                factor = Math.Max(factor, Math.Min(Stretched, need / Math.Max(room, 0.1)));
            }
        }
        return (why, factor);
    }

    void Admit(Item w, DateTimeOffset now, bool squeezed, double factor)
    {
        w.GrantedAt = now;
        w.Why = null;
        held.Add(w);
        w.Source.TrySetResult(new AdmissionLease(this, w) { Waited = now - w.Asked, Squeezed = squeezed, Factor = factor });
    }

    // ---- the beat: one timer, only while something waits on the measure ----

    /// <summary>The timer to start, decided under the lock and started outside it; none where one runs or nothing waits on the measure.</summary>
    CancellationTokenSource? Beating()
    {
        if (!waiting.Any(w => !w.Exclusive)) { beating?.Cancel(); beating = null; return null; }
        return beating is null ? beating = new CancellationTokenSource() : null;
    }

    async Task BeatAsync(CancellationTokenSource own)
    {
        try
        {
            while (true)
            {
                DateTimeOffset next;
                lock (sync) next = waiting.Where(w => !w.Exclusive).Select(w => w.Bound).Where(at => at > clock.GetUtcNow()).Append(clock.GetUtcNow() + Beat).Min();   // the beat, or an ask's bound
                await clock.UntilAsync(next, own.Token);
                own.Token.ThrowIfCancellationRequested();
                Look();
            }
        }
        catch (Exception) { }   // a timer that died is started again by the next look
        finally
        {
            lock (sync) { if (beating == own) beating = null; }
            own.Dispose();
        }
    }

    // ---- leaving ----

    /// <summary>Takes the ask out of the queue; false where it was granted (or refused) already.</summary>
    internal bool Withdraw(Item item, CancellationToken ct)
    {
        bool left;
        lock (sync) left = waiting.Remove(item);
        if (!left) return false;
        item.Source.TrySetCanceled(ct);
        Look();   // a place in the queue came free
        return true;
    }

    internal void Release(Item item)
    {
        Action? write;
        lock (sync)
        {
            held.Remove(item);
            write = Learn(item);
        }
        try { write?.Invoke(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // learning is best effort: the next run teaches again
        finally { Look(); }
    }

    // ---- what a work cost ----

    static string KeyOf(AdmissionRequest ask) => $"{ask.Repo}|{ask.Kind}|{ask.Name}";

    Dictionary<string, List<Cost>> Costs() => costs ??= store?.Read<Dictionary<string, List<Cost>>>("costs") ?? [];

    /// <summary>Takes what a taught work used into the key's memory, under the lock; the write that keeps it is the caller's, outside it.</summary>
    Action? Learn(Item item)
    {
        if (!item.Teach || item.Used?.Invoke() is not { } taken) return null;
        var all = Costs();
        if (!all.TryGetValue(KeyOf(item.Request), out var seen)) all[KeyOf(item.Request)] = seen = [];
        seen.Add(taken);
        if (seen.Count > Remembered) seen.RemoveAt(0);
        return store is null ? null : () =>
        {
            lock (writing)   // writes keep their order: each takes the latest memory
            {
                Dictionary<string, List<Cost>> latest;
                lock (sync) latest = Costs().ToDictionary(e => e.Key, e => e.Value.ToList());
                store.Write("costs", latest);
            }
        };
    }

    /// <summary>The key's own history, the largest of its last three peaks a tenth over; else what the ask itself estimates (a copy's: its repository's size); else the prior.</summary>
    Cost CostOfLocked(AdmissionRequest ask)
    {
        if (Costs().TryGetValue(KeyOf(ask), out var seen) && seen.Count > 0)
            return new Cost((long)Math.Ceiling(seen.Max(c => c.Memory) * Over), seen.Max(c => c.Processors) * Over, (long)Math.Ceiling(seen.Max(c => c.Disk) * Over));
        return ask.Estimate ?? (ask.Kind == AdmissionRequest.Check ? CheckPrior : ask.Kind == AdmissionRequest.Session ? SessionPrior : new Cost(0, 0));
    }

    /// <summary>The disk stayed short of what a copy takes past the ask's patience.</summary>
    public sealed class Refused(Words reason) : Exception("the drive stayed short of the space a copy takes")
    {
        public Words Reason { get; } = reason;
    }

    static Words Say(string key, params (string Name, string Value)[] args) => new(key, args.ToDictionary(a => a.Name, a => a.Value));

    static string Gb(long bytes) => One(bytes / (double)(1L << 30));

    static string One(double value) => value.ToString("F1", CultureInfo.InvariantCulture);
}
