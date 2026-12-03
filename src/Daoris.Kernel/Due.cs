namespace Daoris.Kernel;

/// <summary>An obligation that always ends: who answers it (`actor:id` or `role:name`), by when (its term), what it is about, its kind and the asking session, where there is one.</summary>
public sealed record Request(string Answerer, DateTimeOffset Deadline, string Subject, string? Kind = null, string? Session = null);

/// <summary>The reply a request ended with: an outcome, the words, the actor that ended it, the tier that ran, when, and the evidence the verdict stands on.</summary>
public sealed record Reply(Outcome Outcome, string Words, string By, string? Tier, DateTimeOffset At = default, string? Evidence = null);

/// <summary>A request as the bus holds it: what was asked, by whom and when, and its end once it came.</summary>
public sealed record RequestState(string Id, Request Asked, string Asker, Reply? End, DateTimeOffset Opened = default);

/// <summary>What a waiter waits on: a request's end or a timer's time, whichever comes first, and sooner a fact of a kind (by name, any version)
/// about a subject, where it names one. A wait that names neither a request nor a timer is refused here, so every wait ends.</summary>
public sealed record Wait
{
    public Wait(string? Request = null, string? Timer = null, (string Kind, string Subject)? Fact = null)
    {
        if (string.IsNullOrWhiteSpace(Request) && string.IsNullOrWhiteSpace(Timer)) throw new ArgumentException("a wait names a request or a timer");
        this.Request = Request;
        this.Timer = Timer;
        this.Fact = Fact;
    }

    public string? Request { get; }
    public string? Timer { get; }
    public (string Kind, string Subject)? Fact { get; }
}

/// <summary>Requests and timers: their due times are facts in one log (`due.jsonl`), and one waiter sleeps to the earliest. At a request's deadline
/// the bus ends it `TimedOut` itself; a timer's time writes a fact of the timer's own kind. A restart loses no clock. The log is folded once in
/// memory, and the fold is carried forward from the facts after the last it folded as each is journaled (before any subscriber hears of it); a
/// wake reads only the fold.</summary>
public sealed partial class Bus
{
    /// <summary>`opened` (a request: its answerer, its deadline as Due, its subject, its asker as By), `ended`, `set` (a timer: its kind, subject and
    /// time), `fired`, `cancelled`.</summary>
    sealed record DueFact(string Type, string Id, string? Answerer = null, DateTimeOffset? Due = null, string? Subject = null, string? Kind = null,
        Outcome? Outcome = null, string? Words = null, string? By = null, string? Tier = null, string? Session = null, string? Evidence = null);

    sealed record Held(RequestState State, long Seq);
    sealed record Timer(string Id, string Kind, string Subject, DateTimeOffset Due, long Seq, bool Over);

    readonly FactLog<DueFact> due;
    readonly FileStore locks;
    readonly object dueGate = new(), wakeGate = new();
    readonly Dictionary<string, Held> requests = [];
    readonly Dictionary<string, Timer> timers = [];
    long folded;
    TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Opens a request, citing the facts that caused it (`unit/stream/seq`), whose correlation it carries.</summary>
    public string Open(Request request, Actor asker, IReadOnlyList<string>? causes = null)
    {
        var id = "rq-" + Guid.NewGuid().ToString("N")[..12];
        due.Append(new DueFact("opened", id, request.Answerer, request.Deadline, request.Subject, request.Kind, By: asker.Id, Session: request.Session), new Envelope("request.opened@1", request.Subject, asker.Id, causes));
        return id;
    }

    /// <summary>The first end wins; false when the request had ended, or is not one.</summary>
    public bool End(string request, Outcome outcome, string words, Actor by, string? tier = null, string? evidence = null)
    {
        using (locks.Lock("due", LockWait))
        {
            if (RequestOf(request) is not { State.End: null } held) return false;
            due.Append(new DueFact("ended", request, Outcome: outcome, Words: words, By: by.Id, Tier: tier, Evidence: evidence),
                new Envelope("request.ended@1", held.State.Asked.Subject, by.Id, [$"bus/due/{held.Seq}"]));
        }
        return true;
    }

    public RequestState? Request(string id) => RequestOf(id)?.State;

    /// <summary>The first request of this kind about this subject; null where none was.</summary>
    public RequestState? Find(string kind, string subject) { lock (dueGate) return requests.Values.Select(h => h.State).FirstOrDefault(s => s.Asked.Kind == kind && s.Asked.Subject == subject); }

    /// <summary>Every request not yet ended: what a start reads to end the ones whose answerer died with the process before it.</summary>
    public IReadOnlyList<RequestState> Unended()
    {
        lock (dueGate) return [.. requests.Values.Where(h => h.State.End is null).Select(h => h.State)];
    }

    /// <summary>A timer of <paramref name="kind"/> (`name@version`): at its time a fact of that kind about the subject is written. It cites the facts
    /// that caused it, whose correlation it carries.</summary>
    public string Set(string kind, string subject, DateTimeOffset at, Actor by, IReadOnlyList<string>? causes = null)
    {
        var id = "tm-" + Guid.NewGuid().ToString("N")[..12];
        due.Append(new DueFact("set", id, Due: at, Subject: subject, Kind: new Envelope(kind, subject, by.Id).Kind), new Envelope("timer.set@1", subject, by.Id, causes));
        return id;
    }

    /// <summary>A timer no longer wanted: it never fires, and a wait on it ends.</summary>
    public bool Cancel(string timer, Actor by) => Close(timer, "cancelled", by);

    /// <summary>The subject's one wake of <paramref name="kind"/>: a pending one due at or before <paramref name="at"/> stands (it wakes the subject
    /// sooner, and what the subject then finds due it asks for again); any later one is cancelled and one is set for the time. It reads the timers the
    /// bus holds, so a restart finds the one the process before it set and a subject never gathers a chain of them. The timer that stands.</summary>
    public string Wake(string kind, string subject, DateTimeOffset at, Actor by)
    {
        kind = new Envelope(kind, subject, by.Id).Kind;
        lock (wakeGate)
        {
            var pending = Waiting(kind, subject);
            var stands = pending.FirstOrDefault(t => t.Due <= at);
            foreach (var later in pending.Where(t => t != stands)) Cancel(later.Id, by);
            return stands?.Id ?? Set(kind, subject, at, by);
        }
    }

    /// <summary>When the subject's pending timers of <paramref name="kind"/> are due, earliest first.</summary>
    public IReadOnlyList<DateTimeOffset> Pending(string kind, string subject) => [.. Waiting(kind, subject).Select(t => t.Due)];

    List<Timer> Waiting(string kind, string subject)
    {
        lock (dueGate) return [.. timers.Values.Where(t => !t.Over && t.Kind == kind && t.Subject == subject).OrderBy(t => t.Due)];
    }

    bool Close(string timer, string how, Actor by)
    {
        using (locks.Lock("due", LockWait))
        {
            if (TimerOf(timer) is not { Over: false } t) return false;
            due.Append(new DueFact(how, timer), new Envelope(how == "fired" ? t.Kind : "timer.cancelled@1", t.Subject, by.Id, [$"bus/due/{t.Seq}"]));
        }
        return true;
    }

    /// <summary>Until the named request has ended or the named timer is over (one never opened or set is over), or the named fact is journaled.</summary>
    public async Task WaitAsync(Wait wait, CancellationToken ct)
    {
        while (true)
        {
            var signal = changed.Task;
            if (wait.Request is { } r && RequestOf(r) is not { State.End: null }) return;
            if (wait.Timer is { } t && TimerOf(t) is not { Over: false }) return;
            if (wait.Fact is { } f) lock (gate) if (told.Contains(f)) return;
            await signal.WaitAsync(ct);
        }
    }

    /// <summary>The longest the waiter sleeps, so a clock that jumped or a machine that slept delays a due time by at most this.</summary>
    static readonly TimeSpan Nap = TimeSpan.FromMinutes(1);

    /// <summary>The one waiter, until the token ends: sleeps to the earliest due time (a minute at most), ends each request past its deadline
    /// `TimedOut` as the bus, and fires each timer whose time has come. An item that cannot be acted on is logged once and passed over; the waiter
    /// goes on.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var failed = new HashSet<string>();
        while (!ct.IsCancellationRequested)
        {
            var signal = changed.Task;
            var now = clock.Now;
            var wake = now + Nap;
            List<Held> late;
            List<Timer> come;
            lock (dueGate)
            {
                late = [.. requests.Values.Where(h => h.State.End is null && h.State.Asked.Deadline <= now)];
                come = [.. timers.Values.Where(t => !t.Over && t.Due <= now)];
                foreach (var at in requests.Values.Where(h => h.State.End is null).Select(h => h.State.Asked.Deadline).Concat(timers.Values.Where(t => !t.Over).Select(t => t.Due)))
                    if (at > now && at < wake) wake = at;
            }
            foreach (var held in late) Try(held.State.Id, () => End(held.State.Id, Outcome.TimedOut, "no answer came by its deadline", self));
            foreach (var timer in come) Try(timer.Id, () => Close(timer.Id, "fired", self));
            using var nap = CancellationTokenSource.CreateLinkedTokenSource(ct);
            await Task.WhenAny(signal, clock.UntilAsync(wake, nap.Token));
            nap.Cancel();
        }

        void Try(string item, Action act)
        {
            try { act(); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                if (failed.Add(item)) log($"bus: {item} could not be acted on and is passed over: {e.Message}");
            }
        }
    }

    /// <summary>Wakes every wait and the waiter to look again: each fact journaled does (a due fact once the fold holds it).</summary>
    void Signal() => Interlocked.Exchange(ref changed, new(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();

    Held? RequestOf(string id)
    {
        lock (dueGate) return requests.GetValueOrDefault(id);
    }

    Timer? TimerOf(string id)
    {
        lock (dueGate) return timers.GetValueOrDefault(id);
    }

    /// <summary>Folds in the facts after the last one folded; one that lacks what its type needs is logged and passed over.</summary>
    void Refresh()
    {
        lock (dueGate)
            foreach (var (seq, written, f) in due.Read(folded))
            {
                folded = seq;
                switch (f)
                {
                    case { Type: "opened", Id: { } id, Answerer: { } answerer, Due: { } deadline, Subject: { } subject, By: { } by }:
                        requests.TryAdd(id, new(new RequestState(id, new Request(answerer, deadline, subject, f.Kind, f.Session), by, null, written), seq));
                        break;
                    case { Type: "ended", Id: { } id, Outcome: { } outcome, Words: { } words, By: { } by }:
                        if (requests.GetValueOrDefault(id) is { State.End: null } r) requests[id] = r with { State = r.State with { End = new Reply(outcome, words, by, f.Tier, written, f.Evidence) } };
                        break;
                    case { Type: "set", Id: { } id, Kind: { } kind, Subject: { } subject, Due: { } at }:
                        timers.TryAdd(id, new Timer(id, kind, subject, at, seq, false));
                        break;
                    case { Type: "fired" or "cancelled", Id: { } id }:
                        if (timers.GetValueOrDefault(id) is { } t) timers[id] = t with { Over = true };
                        break;
                    default:
                        log($"bus: due fact {seq} cannot be read and is passed over");
                        break;
                }
            }
    }
}
