namespace Daoris.Kernel;

/// <summary>An obligation that always ends: who answers it (`actor:id` or `role:name`), by when, and what it is about.</summary>
public sealed record Request(string Answerer, DateTimeOffset Deadline, string Subject);

/// <summary>How a request ended: one of the five outcomes, the words, the actor that ended it and the tier that ran, where one did.</summary>
public sealed record RequestEnd(Outcome Outcome, string Words, string By, string? Tier);

public sealed record RequestState(string Id, Request Asked, string Asker, RequestEnd? End);

/// <summary>What a waiter waits on: a request's end or a timer's time, whichever comes first. A wait that names neither is refused here, so every
/// wait ends.</summary>
public sealed record Wait
{
    public Wait(string? Request = null, string? Timer = null)
    {
        if (string.IsNullOrWhiteSpace(Request) && string.IsNullOrWhiteSpace(Timer)) throw new ArgumentException("a wait names a request or a timer");
        this.Request = Request;
        this.Timer = Timer;
    }

    public string? Request { get; }
    public string? Timer { get; }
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
        Outcome? Outcome = null, string? Words = null, string? By = null, string? Tier = null);

    sealed record Held(RequestState State, long Seq);
    sealed record Timer(string Id, string Kind, string Subject, DateTimeOffset Due, long Seq, bool Over);

    readonly FactLog<DueFact> due;
    readonly FileStore locks;
    readonly object dueGate = new();
    readonly Dictionary<string, Held> requests = [];
    readonly Dictionary<string, Timer> timers = [];
    long folded;
    TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Open(Request request, Actor asker)
    {
        var id = "rq-" + Guid.NewGuid().ToString("N")[..12];
        Write(new DueFact("opened", id, request.Answerer, request.Deadline, request.Subject, By: asker.Id), new Envelope("request.opened@1", request.Subject, asker.Id));
        return id;
    }

    /// <summary>The first end wins; false when the request had ended, or is not one.</summary>
    public bool End(string request, Outcome outcome, string words, Actor by, string? tier = null)
    {
        using (locks.Lock("due", LockWait))
        {
            if (RequestOf(request) is not { State.End: null } held) return false;
            Write(new DueFact("ended", request, Outcome: outcome, Words: words, By: by.Id, Tier: tier),
                new Envelope("request.ended@1", held.State.Asked.Subject, by.Id, [$"bus/due/{held.Seq}"]));
        }
        return true;
    }

    public RequestState? Request(string id) => RequestOf(id)?.State;

    /// <summary>A timer of <paramref name="kind"/> (`name@version`): at its time a fact of that kind about the subject is written.</summary>
    public string Set(string kind, string subject, DateTimeOffset at, Actor by)
    {
        var id = "tm-" + Guid.NewGuid().ToString("N")[..12];
        Write(new DueFact("set", id, Due: at, Subject: subject, Kind: new Envelope(kind, subject, by.Id).Kind), new Envelope("timer.set@1", subject, by.Id));
        return id;
    }

    /// <summary>A timer no longer wanted: it never fires, and a wait on it ends.</summary>
    public bool Cancel(string timer, Actor by) => Close(timer, "cancelled", by);

    bool Close(string timer, string how, Actor by)
    {
        using (locks.Lock("due", LockWait))
        {
            if (TimerOf(timer) is not { Over: false } t) return false;
            Write(new DueFact(how, timer), new Envelope(how == "fired" ? t.Kind : "timer.cancelled@1", t.Subject, by.Id, [$"bus/due/{t.Seq}"]));
        }
        return true;
    }

    /// <summary>Until the named request has ended or the named timer is over (one never opened or set is over).</summary>
    public async Task WaitAsync(Wait wait, CancellationToken ct)
    {
        while (true)
        {
            var signal = changed.Task;
            if (wait.Request is { } r && RequestOf(r) is not { State.End: null }) return;
            if (wait.Timer is { } t && TimerOf(t) is not { Over: false }) return;
            await signal.WaitAsync(ct);
        }
    }

    /// <summary>The one waiter, until the token ends: sleeps to the earliest due time, ends each request past its deadline `TimedOut` as the bus, and
    /// fires each timer whose time has come.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var signal = changed.Task;
            var now = clock.Now;
            List<Held> late;
            List<Timer> come;
            DateTimeOffset next;
            lock (dueGate)
            {
                late = [.. requests.Values.Where(h => h.State.End is null && h.State.Asked.Deadline <= now)];
                come = [.. timers.Values.Where(t => !t.Over && t.Due <= now)];
                next = requests.Values.Where(h => h.State.End is null).Select(h => h.State.Asked.Deadline)
                    .Concat(timers.Values.Where(t => !t.Over).Select(t => t.Due)).Where(at => at > now).DefaultIfEmpty(DateTimeOffset.MaxValue).Min();
            }
            foreach (var held in late) End(held.State.Id, Outcome.TimedOut, "no answer came by its deadline", self);
            foreach (var timer in come) Close(timer.Id, "fired", self);
            using var nap = CancellationTokenSource.CreateLinkedTokenSource(ct);
            await Task.WhenAny(signal, next == DateTimeOffset.MaxValue ? Task.Delay(Timeout.Infinite, nap.Token) : clock.UntilAsync(next, nap.Token));
            nap.Cancel();
        }
    }

    /// <summary>Appends (its journal line carries the fold forward first), and wakes every wait to look again.</summary>
    void Write(DueFact fact, Envelope envelope)
    {
        due.Append(fact, envelope);
        Interlocked.Exchange(ref changed, new(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();
    }

    Held? RequestOf(string id)
    {
        lock (dueGate) return requests.GetValueOrDefault(id);
    }

    Timer? TimerOf(string id)
    {
        lock (dueGate) return timers.GetValueOrDefault(id);
    }

    /// <summary>Folds in the facts after the last one folded.</summary>
    void Refresh()
    {
        lock (dueGate)
            foreach (var (seq, _, f) in due.Read(folded))
            {
                folded = seq;
                if (f.Type == "opened") requests.TryAdd(f.Id, new(new RequestState(f.Id, new Request(f.Answerer!, f.Due!.Value, f.Subject!), f.By!, null), seq));
                else if (f.Type == "ended" && requests.GetValueOrDefault(f.Id) is { State.End: null } r)
                    requests[f.Id] = r with { State = r.State with { End = new RequestEnd(f.Outcome!.Value, f.Words!, f.By!, f.Tier) } };
                else if (f.Type == "set") timers.TryAdd(f.Id, new Timer(f.Id, f.Kind!, f.Subject!, f.Due!.Value, seq, false));
                else if (f.Type is "fired" or "cancelled" && timers.GetValueOrDefault(f.Id) is { } t) timers[f.Id] = t with { Over = true };
            }
    }
}
