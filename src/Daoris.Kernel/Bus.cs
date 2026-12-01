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
    readonly IClock clock;
    readonly Actor self;
    readonly Action<string> log;
    readonly object gate = new();
    readonly Dictionary<string, string> journaled = [];   // each fact journaled (`unit/stream/seq`), and its correlation
    readonly HashSet<(string Kind, string Subject)> told = [];   // each kind (by name) journaled about each subject: what a wait may name
    readonly List<Route> routes = [];

    /// <summary><paramref name="log"/> is told what went wrong that the bus went on past: a due item that could not be read or acted on.</summary>
    public Bus(string folder, IClock clock, Actor self, Action<string>? log = null)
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

    /// <summary>One subscriber's delivery: a chain per subject, and the cursor. A handler that throws parks its subject: nothing after it on that
    /// subject is delivered, and the cursor stays before it, so the next start delivers it again.</summary>
    sealed class Route(Bus bus, Subscriber subscriber, long cursor) : IDisposable
    {
        readonly Dictionary<string, Task> chains = [];
        readonly SortedSet<long> pending = [];
        readonly HashSet<string> parked = [];
        readonly CancellationTokenSource stop = new();
        long saved = cursor;
        long highest = cursor;

        public long Saved => saved;

        public bool Reads(Pointer p) => p.N > highest && subscriber.Kinds.Contains(Name(p.Kind));

        /// <summary>Under the bus's gate, in the journal's order.</summary>
        public void Enqueue(Pointer p)
        {
            highest = p.N;
            pending.Add(p.N);
            var prior = chains.GetValueOrDefault(p.Subject) ?? Task.CompletedTask;
            chains[p.Subject] = prior.ContinueWith(_ => DeliverAsync(p), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
        }

        async Task DeliverAsync(Pointer p)
        {
            lock (bus.gate) if (stop.IsCancellationRequested || parked.Contains(p.Subject)) return;
            try { await subscriber.Handle(p, stop.Token); }
            catch (Exception) { lock (bus.gate) parked.Add(p.Subject); return; }
            lock (bus.gate)
            {
                pending.Remove(p.N);
                var at = pending.Count > 0 ? pending.Min - 1 : highest;
                if (at <= saved || stop.IsCancellationRequested) return;
                saved = at;
                bus.cursors.Write(subscriber.Name, new Cursor(at));
            }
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
