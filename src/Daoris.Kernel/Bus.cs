using System.Text.Json.Serialization;

namespace Daoris.Kernel;

/// <summary>What a fact says of itself on the bus: its kind with its version (`name@version`), the subject it is about, the minted actor that
/// produced it, the facts that caused it (`unit/stream/seq`) and its correlation (the first cause's correlation, else the fact's own id).</summary>
public sealed record Envelope(string Kind, string Subject, string Actor,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Causes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Correlation = null)
{
    public string Kind { get; init; } = Kind.IndexOf('@') > 0 && !Kind.EndsWith('@') ? Kind : throw new ArgumentException($"'{Kind}' is not name@version", nameof(Kind));
    public string Actor { get; init; } = Actor.Length > 0 ? Actor : throw new ArgumentException("a fact names the actor that produced it", nameof(Actor));
}

/// <summary>One journal line: where a fact is (its unit, stream and sequence) and its envelope's ids and codes, never its value. N is its place in
/// the one order across units.</summary>
public sealed record Pointer([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long N, string Unit, string Stream, long Seq,
    string Kind, string Subject, string Actor, string Correlation);

/// <summary>Who reads the bus: a name (its durable cursor's), the kinds it reads (by name, any version), and what it does with each. A handler re-reads
/// its subject's facts and judges; the pointer is a hint, and the same fact may come twice.</summary>
public sealed record Subscriber(string Name, IReadOnlyList<string> Kinds, Func<Pointer, CancellationToken, Task> Handle);

/// <summary>A subject a subscriber's handler could not get past (it threw, or overran its bound): what is held at it, since when, and why.</summary>
public sealed record StalledSubject(string Subscriber, string Subject, long N, DateTimeOffset Since, string Why);

/// <summary>The units' fact logs, routed (D387). A unit's log stays its truth; each enveloped fact gains one pointer in `journal.jsonl`, written after the
/// fact under the stream's lock and repaired from the log when the log is attached again. Delivery is in memory, at least once, serial per subject and
/// parallel across subjects; a subscriber's cursor is written once every fact up to it has come back from its handler. Requests and timers are in
/// `Due.cs`. Its own facts (the bus's TimedOut, a timer that fires) are its minted actor's.</summary>
public sealed partial class Bus
{
    static readonly TimeSpan LockWait = TimeSpan.FromSeconds(30);

    sealed record Cursor(long At);

    readonly FactLog<Pointer> journal;
    readonly FileStore cursors;
    readonly TimeProvider clock;
    readonly Actor self;
    readonly Action<string> log;
    readonly object gate = new();
    readonly Dictionary<string, string> journaled = [];   // each fact journaled (`unit/stream/seq`), and its correlation
    readonly HashSet<(string Kind, string Subject)> told = [];   // each kind (by name) journaled about each subject: what a wait may name
    readonly List<Route> routes = [];

    /// <summary><paramref name="log"/> is told what went wrong that the bus went on past: a due item that could not be read or acted on.</summary>
    public Bus(string folder, TimeProvider clock, Actor self, Action<string>? log = null)
    {
        Directory.CreateDirectory(folder);
        this.clock = clock;
        this.self = self;
        this.log = log ?? (_ => { });
        journal = new FactLog<Pointer>(folder, "journal", clock);
        cursors = new FileStore(Path.Combine(folder, "cursors"));
        locks = new FileStore(folder);
        foreach (var p in Journal())
        {
            journaled[$"{p.Unit}/{p.Stream}/{p.Seq}"] = p.Correlation;
            told.Add((Name(p.Kind), p.Subject));
        }
        due = new FactLog<DueFact>(folder, "due", clock);
        due.Journal((seq, envelope) =>
        {
            if (seq > folded) Refresh();   // the fold holds a due fact before any subscriber hears of it
            Record("bus", due.Stream, seq, envelope);
        });
    }

    /// <summary>The journal after <paramref name="after"/>, in its one order.</summary>
    public IReadOnlyList<Pointer> Journal(long after = 0) => [.. journal.Read(after).Select(l => l.Fact with { N = l.Seq })];

    /// <summary>Told each time a subject is stalled, or tried again: whoever shows the stalled reads <see cref="Stalled"/> anew.</summary>
    public event Action? StalledChanged;

    /// <summary>Every subject a subscriber is stalled at now: one row each, for whoever shows the stalled.</summary>
    public IReadOnlyList<StalledSubject> Stalled
    {
        get { lock (gate) return [.. routes.SelectMany(r => r.Stalled)]; }
    }

    /// <summary>Journals the log's facts from now on, and first each one it holds that the journal lacks: the repair at start.</summary>
    public void Attach<T>(string unit, FactLog<T> log) => log.Journal((seq, envelope) => Record(unit, log.Stream, seq, envelope));

    /// <summary>One pointer per fact; its correlation is carried from its first cause's pointer (the cause's id where none was journaled).</summary>
    void Record(string unit, string stream, long seq, Envelope e)
    {
        lock (gate)
        {
            var id = $"{unit}/{stream}/{seq}";
            if (journaled.ContainsKey(id)) return;
            var correlation = e.Correlation ?? (e.Causes is [var cause, ..] ? journaled.GetValueOrDefault(cause, cause) : id);
            journaled[id] = correlation;
            var p = new Pointer(0, unit, stream, seq, e.Kind, e.Subject, e.Actor, correlation);
            p = p with { N = journal.Append(p) };
            told.Add((Name(p.Kind), p.Subject));
            foreach (var route in routes) if (route.Reads(p)) route.Enqueue(p);
            if (p.Kind == RetryKind) foreach (var route in routes) route.Retry(p.Subject);
        }
        Signal();
    }

    /// <summary>A kind's name, without its version.</summary>
    static string Name(string kind) => kind[..kind.IndexOf('@')];

    /// <summary>Delivers each fact of the subscriber's kinds after its cursor, then each new one, until disposed.</summary>
    public IDisposable Subscribe(Subscriber subscriber)
    {
        lock (gate)
        {
            var route = new Route(this, subscriber, cursors.Read<Cursor>(subscriber.Name)?.At ?? 0);
            foreach (var p in Journal(route.Saved)) if (route.Reads(p)) route.Enqueue(p);
            routes.Add(route);
            return route;
        }
    }

    /// <summary>How long one handler may run on one fact before its subject is stalled as if it threw.</summary>
    static readonly TimeSpan HandlerBound = TimeSpan.FromMinutes(2);

    /// <summary>The bus's own timer that tries a stalled subject again: a minute after its first stall, five after each one after.</summary>
    const string RetryKind = "bus.retry@1";

    /// <summary>One subscriber's delivery: a chain per subject, and the cursor. A handler that throws, or runs past its bound, stalls its subject
    /// alone: it is logged and shown, what comes after it on that subject is held, the cursor stays before it (so the next start delivers it
    /// again), and the bus's retry timer delivers it and what was held again, in order.</summary>
    sealed class Route(Bus bus, Subscriber subscriber, long cursor) : IDisposable
    {
        sealed record Stall(Pointer At, List<Pointer> Held, DateTimeOffset Since, string Why);

        readonly Dictionary<string, Task> chains = [];
        readonly SortedSet<long> pending = [];
        readonly Dictionary<string, Stall> stalled = [];
        readonly Dictionary<string, int> stalls = [];   // how many times in a row each subject stalled
        readonly CancellationTokenSource stop = new();
        long saved = cursor;
        long highest = cursor;

        public long Saved => saved;

        public bool Reads(Pointer p) => p.N > highest && subscriber.Kinds.Contains(Name(p.Kind));

        /// <summary>Under the bus's gate.</summary>
        public IEnumerable<StalledSubject> Stalled => stalled.Values.Select(k => new StalledSubject(subscriber.Name, k.At.Subject, k.At.N, k.Since, k.Why));

        /// <summary>Under the bus's gate, in the journal's order.</summary>
        public void Enqueue(Pointer p)
        {
            highest = p.N;
            pending.Add(p.N);
            Chain(p);
        }

        void Chain(Pointer p)
        {
            var prior = chains.GetValueOrDefault(p.Subject) ?? Task.CompletedTask;
            chains[p.Subject] = prior.ContinueWith(_ => DeliverAsync(p), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
        }

        /// <summary>Under the bus's gate: a stalled subject's facts are delivered again, the one it stalled at first, by one step on its chain. The stall stands until that
        /// step is reached, so a later fact still on its way to it is held behind the stalled one and never delivered before it.</summary>
        public void Retry(string subject)
        {
            if (!stalled.ContainsKey(subject) || stop.IsCancellationRequested) return;
            var prior = chains.GetValueOrDefault(subject) ?? Task.CompletedTask;
            chains[subject] = prior.ContinueWith(_ => RetryAsync(subject), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
        }

        async Task RetryAsync(string subject)
        {
            Stall stall;
            lock (bus.gate)
            {
                if (stop.IsCancellationRequested || !stalled.Remove(subject, out stall!)) return;
            }
            _ = Task.Run(() => bus.StalledChanged?.Invoke());   // told outside the gate it is called under
            var queue = stall.Held.Prepend(stall.At).ToList();
            for (var i = 0; i < queue.Count; i++)
                if (!await HandleAsync(queue[i], queue[(i + 1)..])) return;   // stalled again: what is left is held with it
        }

        Task DeliverAsync(Pointer p)
        {
            lock (bus.gate)
            {
                if (stop.IsCancellationRequested) return Task.CompletedTask;
                if (stalled.TryGetValue(p.Subject, out var stall)) { stall.Held.Add(p); return Task.CompletedTask; }
            }
            return HandleAsync(p, []);
        }

        /// <summary>One fact's delivery; false when its handler threw or overran and its subject is stalled at it, <paramref name="rest"/> held behind it.</summary>
        async Task<bool> HandleAsync(Pointer p, IReadOnlyList<Pointer> rest)
        {
            using var run = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var bound = bus.clock.UntilAsync(bus.clock.GetUtcNow() + HandlerBound, run.Token);
            Task handling;
            try { handling = subscriber.Handle(p, run.Token); }
            catch (Exception e) { handling = Task.FromException(e); }
            if (await Task.WhenAny(handling, bound) != handling)
            {
                run.Cancel();
                _ = handling.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                Hold(p, $"overran its bound of {HandlerBound.TotalMinutes} minutes", rest);
                return false;
            }
            run.Cancel();   // ends the bound's wait
            try { await handling; }
            catch (Exception e)
            {
                Hold(p, e.ToString(), rest);
                return false;
            }
            lock (bus.gate)
            {
                stalls.Remove(p.Subject);
                pending.Remove(p.N);
                var at = pending.Count > 0 ? pending.Min - 1 : highest;
                if (at <= saved || stop.IsCancellationRequested) return true;
                saved = at;
                bus.cursors.Write(subscriber.Name, new Cursor(at));
            }
            return true;
        }

        /// <summary>Stalls the subject at the fact, sets its retry, then says so.</summary>
        void Hold(Pointer p, string why, IReadOnlyList<Pointer> rest)
        {
            int times;
            lock (bus.gate)
            {
                if (stop.IsCancellationRequested) return;
                stalled[p.Subject] = new Stall(p, [.. rest], bus.clock.GetUtcNow(), why);
                times = stalls[p.Subject] = stalls.GetValueOrDefault(p.Subject) + 1;
            }
            var retry = "";
            try { bus.Set(RetryKind, p.Subject, bus.clock.GetUtcNow() + TimeSpan.FromMinutes(times == 1 ? 1 : 5), bus.self); }
            catch (Exception e) { retry = $" (its retry could not be set, so the next start retries it: {e.Message})"; }
            bus.log($"bus: {subscriber.Name} stalled {p.Subject} at {p.N} ({p.Kind}){retry}: {why}");
            bus.StalledChanged?.Invoke();
        }

        public void Dispose()
        {
            lock (bus.gate)
            {
                stop.Cancel();
                bus.routes.Remove(this);
            }
        }
    }
}
