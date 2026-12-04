using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Kernel;

/// <summary>Every catalogue key the scheduler says; Words.json holds each in English and Chinese.</summary>
public static class MachineWords
{
    public const string WaitsMemory = "machine.waits.memory", WaitsProcessor = "machine.waits.processor", WaitsDisk = "machine.waits.disk",
        Squeezed = "machine.squeezed", RefusedPress = "machine.refused.press";
}

/// <summary>What a work takes of the machine: memory in bytes, processors in use, and the disk a copy takes.</summary>
public sealed record Cost(long Memory, double Processors, long Disk = 0);

/// <summary>A piece of work asking to start (docs/rebuild/30-scheduler.md). A check or a copy is judged on what the machine reads against its cost; an exclusion
/// (<see cref="Key"/>) is one holder at a time, first asked first served, and is measured by nothing. <paramref name="Patience"/> is the ask's own span: past
/// it a memory or processor wait is admitted squeezed and a disk wait is refused. <see cref="Session"/> is who it works for where that is not the holder (fairness);
/// <see cref="Since"/> is when an owner first asked, kept across its restart so a place is too.</summary>
public sealed record Ask(string Kind, string Holder, string Name, TimeSpan Patience)
{
    public const string Check = "check", Copy = "copy", Exclusive = "key";

    public string Repo { get; init; } = "";
    public string? Session { get; init; }
    public string? Exclusion { get; init; }
    public DateTimeOffset? Since { get; init; }
    /// <summary>Where a copy will be made: the drive it is on is the disk judged.</summary>
    public string? Path { get; init; }
    /// <summary>Called once, when the ask must wait for its place (not when it was served at once).</summary>
    public Action? Queued { get; init; }

    /// <summary>One holder at a time under the key (one landing per line, one git writer per repository).</summary>
    public static Ask Key(string key, string holder) => new(Exclusive, holder, key, TimeSpan.Zero) { Exclusion = key };
}

/// <summary>Where an ask stands under a key: Place is 0 while held, else the 1-based position in the queue.</summary>
public sealed record Standing(string Holder, DateTimeOffset Since, int Place);

/// <summary>A place taken: disposing it gives it back. A check that was granted on a busy machine has a longer span (<see cref="Stretch"/>); one that waited past its patience says so.</summary>
public sealed class Place : IAsyncDisposable
{
    readonly Scheduler owner;
    internal readonly Scheduler.Item Item;

    internal Place(Scheduler owner, Scheduler.Item item)
    {
        this.owner = owner;
        Item = item;
    }

    /// <summary>Set where the ask waited past its patience and was admitted over the measure.</summary>
    public Words? Squeezed { get; internal set; }
    public TimeSpan Waited { get; internal set; }
    internal double Factor { get; set; } = 1;

    /// <summary>The span a work granted with fewer idle processors than it needs runs under: its own, times need over idle, at most three times.</summary>
    public TimeSpan Stretch(TimeSpan span) => span * Factor;

    /// <summary>The process this place is for: its peak memory and processor time, read from its job, are the cost the next ask of the work is judged on.</summary>
    public void Watch(HeldProcess process)
    {
        var granted = Item.GrantedAt;
        Item.Used = () => process.Usage is { } u ? new Cost(u.PeakMemory, u.Cpu.TotalSeconds / Math.Max((owner.Now - granted).TotalSeconds, 0.001)) : null;
    }

    /// <summary>What the work has taken so far, where the caller measured it (a copy's disk): the peak so far, and the cost learned when the place is given back.</summary>
    public void Spent(Cost used) => Item.Used = () => used;

    public ValueTask DisposeAsync()
    {
        owner.Release(Item);
        return default;
    }
}

/// <summary>The one scheduler of a host's work, in memory (docs/rebuild/30-scheduler.md): what may run now is the machine's reading against what that work took the last
/// time it ran, and nothing is stored but those costs. Daoris first, everyone squeezes: nothing is reserved for what is not Daoris's, so with nothing of its own held an
/// ask is admitted whatever the reading, and an ask past its patience is admitted over a busy reading. A look runs at each ask and release and, while something waits on
/// the measure and only then, at a beat of its own: load outside Daoris changes with no event.</summary>
public sealed class Scheduler : IRowSource, IDisposable
{
    /// <summary>What a check is judged on until its key, or any check, has run once: measured on this repository's own check.</summary>
    public static readonly Cost CheckPrior = new(2L << 30, 2);

    const double Over = 1.1, Stretched = 3;
    const int Remembered = 3;

    internal sealed class Item(Ask ask, long seq, DateTimeOffset asked)
    {
        public readonly Ask Ask = ask;
        public readonly long Seq = seq;
        public readonly DateTimeOffset Asked = asked;
        public readonly TaskCompletionSource<Place> Source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public DateTimeOffset Since => Ask.Since ?? Asked;
        public Words? Why;
        public Cost Cost = new(0, 0);
        public DateTimeOffset GrantedAt;
        public long Pass;
        public Func<Cost?>? Used;
        public Place? Place;
        public bool Measured => Ask.Kind is not (Daoris.Kernel.Ask.Exclusive or Daoris.Kernel.Ask.Copy);
        public string Session => Ask.Session ?? Ask.Holder;
    }

    enum Verdict { Wait, Admit, Squeeze, Refuse }

    readonly IMachine machine;
    readonly IClock clock;
    readonly FileStore? store;
    readonly object sync = new();
    readonly List<Item> waiting = [];
    readonly List<Item> held = [];
    readonly RowFeed feed;
    Dictionary<string, List<Cost>>? costs;
    CancellationTokenSource? beating;
    long seq, pass;

    public Scheduler(IMachine machine, IClock clock, FileStore? costs = null)
    {
        this.machine = machine;
        this.clock = clock;
        store = costs;
        feed = new RowFeed(clock.Now.ToUnixTimeMilliseconds(), Rows);
    }

    /// <summary>How often the measure is read again while something waits on it.</summary>
    public TimeSpan Beat { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Told after each ask, release and look that may have moved a place or a reason.</summary>
    public event Action? Changed;

    internal DateTimeOffset Now => clock.Now;

    /// <summary>How many asks wait now.</summary>
    public int Waiting { get { lock (sync) return waiting.Count; } }

    /// <summary>The place at once if the ask may start, else when it may; cancelled, it leaves the queue. A disk that stayed short past the patience refuses (<see cref="Refused"/>).</summary>
    public Task<Place> TakeAsync(Ask ask, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Task.FromCanceled<Place>(ct);
        Item item;
        lock (sync) waiting.Add(item = new Item(ask, ++seq, clock.Now));
        if (ct.CanBeCanceled) ct.Register(() => Withdraw(item, ct));
        Look();
        if (!item.Source.Task.IsCompleted) ask.Queued?.Invoke();
        return item.Source.Task;
    }

    /// <summary>Who holds the key and who waits for it, in the order they will be served.</summary>
    public IReadOnlyList<Standing> Of(string key)
    {
        lock (sync)
            return [.. held.Where(h => h.Ask.Exclusion == key).Select(h => new Standing(h.Ask.Holder, h.Since, 0)),
                .. waiting.Where(w => w.Ask.Exclusion == key).OrderBy(w => w.Since).ThenBy(w => w.Seq).Select((w, i) => new Standing(w.Ask.Holder, w.Since, i + 1))];
    }

    /// <summary>Why the ask waits (the words the window says), or null where it does not wait on the machine.</summary>
    public Words? Why(Ask ask)
    {
        lock (sync) return waiting.FirstOrDefault(w => ReferenceEquals(w.Ask, ask))?.Why;
    }

    /// <summary>What the ask is judged to cost: its key's past peaks, else its kind's largest, else the prior.</summary>
    public Cost CostOf(Ask ask)
    {
        lock (sync) return CostOfLocked(ask);
    }

    /// <summary>Reads the machine and admits every waiting ask that fits, in the fair order.</summary>
    public void Look()
    {
        lock (sync) LookLocked();
        Changed?.Invoke();
        if (feed.Watched) feed.Refresh();
    }

    public void Dispose()
    {
        lock (sync) { beating?.Cancel(); beating = null; }
    }

    // ---- the look ----

    void LookLocked()
    {
        var reading = machine.Read();
        var now = clock.Now;
        pass++;
        for (var admitted = true; admitted;)
        {
            admitted = false;
            foreach (var w in Order())
            {
                var (verdict, why) = Judge(w, reading, now);
                w.Why = why;
                if (verdict == Verdict.Wait) continue;
                waiting.Remove(w);
                if (verdict == Verdict.Refuse) { w.Source.TrySetException(new Refused(why!)); continue; }
                Admit(w, reading, now, verdict == Verdict.Squeeze);
                admitted = true;
                break;   // what is held changed: the order is walked again
            }
        }
        Beating();
    }

    /// <summary>The exclusions first, each key's first asked; then the checks and copies: the repository holding least, then the session holding least, then the oldest.</summary>
    IEnumerable<Item> Order() =>
        waiting.Where(w => w.Ask.Kind == Ask.Exclusive).OrderBy(w => w.Since).ThenBy(w => w.Seq)
            .Concat(waiting.Where(w => w.Ask.Kind != Ask.Exclusive)
                .OrderBy(w => held.Count(h => h.Measured && h.Ask.Repo == w.Ask.Repo))
                .ThenBy(w => held.Count(h => h.Measured && h.Session == w.Session))
                .ThenBy(w => w.Since).ThenBy(w => w.Seq))
            .ToList();

    (Verdict, Words?) Judge(Item w, Reading reading, DateTimeOffset now)
    {
        var ask = w.Ask;
        if (ask.Kind == Ask.Exclusive)
        {
            var first = waiting.Where(o => o.Ask.Exclusion == ask.Exclusion).OrderBy(o => o.Since).ThenBy(o => o.Seq).First() == w;
            return first && held.All(h => h.Ask.Exclusion != ask.Exclusion) ? (Verdict.Admit, null) : (Verdict.Wait, null);   // never over its key
        }
        var cost = w.Cost = CostOfLocked(ask);
        var past = now - w.Asked >= ask.Patience;
        if (ask.Kind == Ask.Copy)
        {
            if (machine.DiskFree(ask.Path ?? "") is not { } free || free > cost.Disk) return (Verdict.Admit, null);   // never over the disk
            return (past ? Verdict.Refuse : Verdict.Wait, Say(MachineWords.WaitsDisk, ("free", Gb(free)), ("need", Gb(cost.Disk))));
        }
        if (!held.Any(h => h.Measured)) return (Verdict.Admit, null);   // nothing of Daoris's own is held: whatever the reading
        var why = Short(cost, reading);
        return why is null ? (Verdict.Admit, null) : (past ? Verdict.Squeeze : Verdict.Wait, why);
    }

    /// <summary>Why the reading cannot take the work: the memory free less what held work has still to climb to its peak, then the processors idle less what was admitted
    /// since they were read. Null where it fits.</summary>
    Words? Short(Cost cost, Reading reading)
    {
        if (reading.MemoryFree is { } free)
        {
            var climb = held.Where(h => h.Measured).Sum(h => Math.Max(0, h.Cost.Memory - (h.Used?.Invoke()?.Memory ?? 0)));
            if (free - climb < cost.Memory) return Say(MachineWords.WaitsMemory, ("free", Gb(free)), ("need", Gb(cost.Memory)));
        }
        if (reading.ProcessorsIdle is { } idle)
        {
            var need = Math.Min(cost.Processors, reading.Processors);
            var coming = held.Where(h => h.Measured && (h.Pass == pass || reading.At is { } at && h.GrantedAt > at)).Sum(h => Math.Min(h.Cost.Processors, reading.Processors));
            if (idle - coming < need)
                return Say(MachineWords.WaitsProcessor, ("idle", One(idle)), ("all", reading.Processors.ToString(CultureInfo.InvariantCulture)), ("need", One(need)));
        }
        return null;
    }

    void Admit(Item w, Reading reading, DateTimeOffset now, bool squeezed)
    {
        w.GrantedAt = now;
        w.Pass = pass;
        w.Why = null;
        var place = w.Place = new Place(this, w);
        place.Waited = now - w.Asked;
        if (squeezed) place.Squeezed = Say(MachineWords.Squeezed, ("minutes", ((int)place.Waited.TotalMinutes).ToString(CultureInfo.InvariantCulture)));
        if (w.Measured && reading.ProcessorsIdle is { } idle && idle < Math.Min(w.Cost.Processors, reading.Processors))
            place.Factor = Math.Min(Stretched, w.Cost.Processors / Math.Max(idle, 0.1));   // granted short of processors: it takes longer, never three times its span
        held.Add(w);
        if (!w.Source.TrySetResult(place)) held.Remove(w);   // given up as it was admitted
    }

    // ---- the beat: one timer, only while something waits on the measure ----

    void Beating()
    {
        var measured = waiting.Where(w => w.Ask.Kind != Ask.Exclusive).ToList();
        if (measured.Count == 0) { beating?.Cancel(); beating = null; return; }
        if (beating is not null) return;
        var cancel = beating = new CancellationTokenSource();
        _ = BeatAsync(cancel.Token);
    }

    async Task BeatAsync(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                DateTimeOffset next;
                lock (sync)
                {
                    var now = clock.Now;
                    next = waiting.Where(w => w.Ask.Kind != Ask.Exclusive).Select(w => w.Asked + w.Ask.Patience).Append(now + Beat).Min();   // the beat, or an ask's bound
                }
                await clock.UntilAsync(next, ct);
                ct.ThrowIfCancellationRequested();
                Look();
            }
        }
        catch (OperationCanceledException) { }
    }

    // ---- leaving ----

    void Withdraw(Item item, CancellationToken ct)
    {
        bool left;
        lock (sync) left = waiting.Remove(item);
        if (!left) return;
        item.Source.TrySetCanceled(ct);
        Look();   // a place in the queue came free
    }

    internal void Release(Item item)
    {
        lock (sync)
        {
            if (!held.Remove(item)) return;
            Learn(item);
        }
        Look();
    }

    // ---- what a work cost ----

    static string KeyOf(Ask ask) => $"{ask.Repo}|{ask.Kind}|{ask.Name}";

    Dictionary<string, List<Cost>> Costs() => costs ??= store?.Read<Dictionary<string, List<Cost>>>("costs") ?? [];

    void Learn(Item item)
    {
        if (!item.Measured && item.Ask.Kind != Ask.Copy || item.Used?.Invoke() is not { } used) return;
        var all = Costs();
        if (!all.TryGetValue(KeyOf(item.Ask), out var seen)) all[KeyOf(item.Ask)] = seen = [];
        seen.Add(used);
        if (seen.Count > Remembered) seen.RemoveAt(0);
        store?.Write("costs", all);
    }

    /// <summary>The largest of a key's last three peaks, a tenth over.</summary>
    static Cost Folded(List<Cost> seen) => new((long)Math.Ceiling(seen.Max(c => c.Memory) * Over), seen.Max(c => c.Processors) * Over, (long)Math.Ceiling(seen.Max(c => c.Disk) * Over));

    Cost CostOfLocked(Ask ask)
    {
        if (ask.Kind == Ask.Exclusive) return new Cost(0, 0);
        var all = Costs();
        if (all.TryGetValue(KeyOf(ask), out var own) && own.Count > 0) return Folded(own);
        var kind = $"|{ask.Kind}|";
        var ofKind = all.Where(e => e.Key.Contains(kind, StringComparison.Ordinal) && e.Value.Count > 0).Select(e => Folded(e.Value)).ToList();
        if (ofKind.Count > 0) return new Cost(ofKind.Max(c => c.Memory), ofKind.Max(c => c.Processors), ofKind.Max(c => c.Disk));
        return ask.Kind == Ask.Check ? CheckPrior : new Cost(0, 0);
    }

    // ---- the window ----

    /// <summary>The disk stayed short of what a copy takes past the ask's patience.</summary>
    public sealed class Refused(Words reason) : Exception("the drive stayed short of the space a copy takes")
    {
        public Words Reason { get; } = reason;
    }

    string IRowSource.Kind => "machine";

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public Task<Answer> PressAsync(Press press, CancellationToken ct) => Task.FromResult(new Answer(null, new Words(MachineWords.RefusedPress)));

    /// <summary>A row for each check held and each ask waiting: the subject is its holder, so the window joins it to the landing or session it works for.</summary>
    IReadOnlyList<Row> Rows()
    {
        var now = clock.Now;
        lock (sync)
            return [.. held.Where(h => h.Measured).Select(h => RowOf(h, RowState.Working, null, h.GrantedAt, now, h.Place?.Squeezed)),
                .. waiting.Where(w => w.Ask.Kind != Ask.Exclusive).Select(w => RowOf(w, RowState.Waiting, w.Why, w.Since, now, null))];
    }

    static Row RowOf(Item item, RowState state, Words? why, DateTimeOffset since, DateTimeOffset now, Words? squeezed) =>
        new($"machine/{item.Seq}", "machine", 0, Text.Written($"{item.Ask.Kind} {item.Ask.Name}"), squeezed is null ? null : new Text(squeezed, null), state,
            why is null ? null : new Text(why, null), since, state == RowState.Waiting ? item.Asked + item.Ask.Patience : null, [], new Evidence("measured", now, null), [],
            Subject: item.Ask.Holder, Class: item.Ask.Kind);

    static Words Say(string key, params (string Name, string Value)[] args) => new(key, args.ToDictionary(a => a.Name, a => a.Value));

    static string Gb(long bytes) => One(bytes / (double)(1L << 30));

    static string One(double value) => value.ToString("F1", CultureInfo.InvariantCulture);
}
