using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>Where landings keep their facts and how their repositories are found. The scheduler is the machine's one queue: a landing's turn on its line is a key of it, and each command check is a place it admits from what the machine reads.</summary>
public sealed record DeliveryOptions(ICopies Copies, Func<RepoId, string> Locate, string State, Scheduler Scheduler, IClock? Clock = null)
{
    /// <summary>Starts the checks; null keeps one under State.</summary>
    public HeldProcesses? Held { get; init; }
    /// <summary>The way a reading agent is asked a question; null: a reading is root's, as for a seat nobody holds.</summary>
    public IInquirer? Inquirer { get; init; }
    /// <summary>The reviews whose record is Work's question: a role's or root's review of a landing, a landing's decision, and root's card for a check not given.</summary>
    public required IReviews Reviews { get; init; }
    /// <summary>Every check and review is a request on this bus, ended by whoever answers; its end wakes the landing, and its timers wake it too.</summary>
    public required Bus Bus { get; init; }
    /// <summary>The minted job actor that opens the checks, ends a declared one, and sets the landing's timers.</summary>
    public required Actor Self { get; init; }
    /// <summary>The actors of the home: a reader is minted as a session of its own, never the landing's (a landing, a line and a session have one id).</summary>
    public required IActors Actors { get; init; }
    /// <summary>Whether a presser holds an act: a press that stops a landing holds `close`, as it declines the work with nothing landed.</summary>
    public required IPermits Permits { get; init; }
    /// <summary>Who each role a check names is cast to: the reading is of that seat's agent, account, model and effort, read afresh at each ask.</summary>
    public ISeats Seats { get; init; } = new NobodySeats();
    /// <summary>What one declared minute lasts when a deadline is enforced.</summary>
    public TimeSpan Minute { get; init; } = TimeSpan.FromMinutes(1);
    /// <summary>The routes plugins serve, for a repository whose declaration lands through one (`delivery.route`); with none, such a landing waits on `route`.</summary>
    public IRoutes? Routes { get; init; }
}

/// <summary>Landings, one fact log each (nothing else is stored). Code acts on a landing when something wakes it: a candidate submitted, a holder's answer,
/// a timer on the bus (a broken answer's retry, a block looked at again), a stop, or the start's one look at each open landing. It lands a candidate
/// whose requirements all pass, under the line's land key, and never takes or returns the session's copy (it holds its own; the proof copy is Delivery's); where it cannot, it writes why.
/// One act per landing at a time; a wake while it acts acts once more after it.</summary>
public sealed partial class Delivery : IDelivery, IDisposable
{
    static readonly TimeSpan Finished = TimeSpan.FromDays(1);
    /// <summary>The bus timer that wakes a landing, its subject the landing.</summary>
    const string WakeKind = "delivery.wake@1";

    sealed class Acting
    {
        public bool Again;
        public Task Loop = Task.CompletedTask;
    }

    readonly DeliveryOptions options;
    readonly IClock clock;
    readonly HeldProcesses held;
    readonly string folder;
    readonly DeliveryRows rows;
    readonly object sync = new();
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, FactLog<LandingFact>> logs = new();   // read without `sync`: the rows build reads logs while an act holds `sync` and appends, which refreshes the rows
    readonly Dictionary<string, CancellationTokenSource> stops = [];   // what ends the check or reader a look is running for a landing
    readonly Dictionary<string, Acting> acting = [];   // the landings an act is carrying out now
    readonly Dictionary<string, (Ask Ask, DateTimeOffset At)> askedPlaces = [];   // the check each landing has asked the scheduler for and is not yet granted
    readonly HashSet<string> waiting = [];   // each request (a route's, a review's) whose end is waited on
    readonly Dictionary<string, int> rechecks = [];   // the looks again in a row at a landing's block
    readonly Dictionary<string, List<Channel<(long Seq, LandingFact Fact)>>> watchers = [];
    readonly CancellationTokenSource life = new();
    readonly IDisposable? woken;

    public Delivery(DeliveryOptions options)
    {
        this.options = options;
        clock = options.Clock ?? new SystemClock();
        held = options.Held ?? new HeldProcesses(Path.Combine(options.State, "processes"));
        folder = Path.Combine(options.State, "landings");
        rows = new DeliveryRows(BuildRows, SendBackAsync, (id, by) => options.Permits.Holds(by, Acts.Close, options.Seats.PlaceOf(new RepoId(Fold(id).Land.Repo))), clock);
        options.Scheduler.Changed += rows.Refresh;   // a place granted or a reason moved: the rows say so
        woken = options.Bus.Subscribe(new Subscriber("delivery", [WakeKind[..WakeKind.IndexOf('@')]], (told, _) =>
        {
            Wake(told.Subject);   // the act runs on its own: a check may take a quarter of an hour, past any handler's bound
            return Task.CompletedTask;
        }));
    }

    /// <summary>Ends the subscription, and every wait on a holder's answer.</summary>
    public void Dispose()
    {
        life.Cancel();
        options.Scheduler.Changed -= rows.Refresh;
        woken?.Dispose();
    }

    public IRowSource Rows => rows;

    public string LineOf(RepoId repo) => Declaration.At(options.Locate(repo)).Line;

    public async Task LandAsync(SessionId session, RepoId repo, string commit, CancellationToken ct)
    {
        var id = session.Value;
        (long Seq, Land Fact)? wrote = null;
        lock (sync)   // the one read of the log's first fact and the one `Land` it may append; the rows are told after, for a build holds the feed's gate and then wants this lock
        {
            var first = Log(id).Read().FirstOrDefault().Fact;
            if (first is null) { var land = new Land(repo.Value, LineOf(repo)); wrote = (Log(id).Append(land), land); }   // the first candidate says what the act is for
            else if (first is not Land) throw new InvalidOperationException($"{id} has a log that is no landing");
        }
        if (wrote is var (seq, fact)) Told(id, seq, fact);   // the rows hear it, outside the lock
        var state = Fold(id);
        if (state.Land.Repo != repo.Value) throw new ArgumentException($"{id} lands on {state.Land.Repo}, not {repo.Value}", nameof(repo));
        if (state.Stopped is not null || state.Landed is not null) throw new InvalidOperationException("the landing has ended");
        var (candidate, paths) = await Task.Run(() => Candidates.Describe(options.Locate(new RepoId(state.Land.Repo)), state.Land.Line, commit), ct);
        if (state.Candidate?.Commit == candidate.Commit) return;
        Append(id, new Submitted(candidate, paths));
        Withdraw(id);   // what the landing asked about the candidate before is no longer wanted
        lock (sync) rechecks.Remove(id);
        Due(id, clock.Now);   // the candidate wakes its landing
    }

    public async Task StopAsync(SessionId session, string reason, CancellationToken ct)
    {
        if (Log(session.Value).Read().Count == 0) return;   // a session that never committed has no landing
        var state = Fold(session.Value);
        if (state.Stopped is null && state.Landed is null) Append(session.Value, new Stopped(reason));
        lock (sync) { if (stops.TryGetValue(session.Value, out var running)) running.Cancel(); }   // ends the check's process tree, or the reader
        await ActAsync(session.Value, ct);   // an act in flight acts once more when what it runs has ended
    }

    /// <summary>The requirement of the red a press that sends a candidate back writes.</summary>
    public const string RootStop = "stopped";

    /// <summary>A press on a landing, by whoever pressed it: its candidate goes back to its builder as a red naming who sent it back, what proves or lands it ends, and what it asked is withdrawn. The session
    /// goes on with the session's next commit: the session is not stopped; only the line's own stop ends it.</summary>
    async Task SendBackAsync(string id, Actor by, CancellationToken ct)
    {
        if (Fold(id) is { Stopped: null, Landed: null, Red: null, Candidate: { } candidate })
        {
            var who = by.Called;   // worded by who pressed
            Append(id, new Red(RootStop, $"{who} sent this candidate back before it landed. The session goes on: whatever you commit is submitted again.", candidate.Commit));
        }
        lock (sync) { if (stops.TryGetValue(id, out var running)) running.Cancel(); }   // ends the check's process tree, or the reader
        await ActAsync(id, ct);   // takes what the session asked, owed now
    }

    public Waiting Judge(SessionId session) => Judgement.Of(Fold(session.Value), Requirements(Fold(session.Value)));

    public async IAsyncEnumerable<LandingFact> Watch(SessionId session, [EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<(long Seq, LandingFact Fact)>();
        lock (sync) (watchers.TryGetValue(session.Value, out var list) ? list : watchers[session.Value] = []).Add(channel);
        try
        {
            var seen = 0L;
            foreach (var (seq, _, fact) in Log(session.Value).Read()) { seen = seq; yield return fact; }
            await foreach (var (seq, fact) in channel.Reader.ReadAllAsync(ct))
                if (seq > seen) yield return fact;
        }
        finally { lock (sync) watchers[session.Value].Remove(channel); }
    }

    /// <summary>Acts once at each landing: what the start does, so each open landing is judged once; a wake does it for one landing.</summary>
    public async Task LookAsync(CancellationToken ct)
    {
        await Task.WhenAll(LandingIds().Select(id => ActAsync(id, ct)));
        rows.Refresh();
    }

    // ---- acts ----

    /// <summary>A wake of one landing: its act runs on its own, or once more after the one in flight.</summary>
    void Wake(string id) => _ = ActAsync(id, life.Token).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.NotOnRanToCompletion);

    /// <summary>The landing's act, or the one in flight, which then acts once more: it ends when nothing woke the landing while it acted. It acts for the unit's
    /// life whoever woke it: the caller's token ends only the caller's wait for it.</summary>
    Task ActAsync(string id, CancellationToken ct)
    {
        lock (sync)
        {
            if (acting.TryGetValue(id, out var now))
            {
                now.Again = true;
                return now.Loop.WaitAsync(ct);
            }
            var act = acting[id] = new Acting();
            act.Loop = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        await ActOnceAsync(id, life.Token);
                        lock (sync)
                        {
                            if (!act.Again || life.IsCancellationRequested) { acting.Remove(id); return; }
                            act.Again = false;
                        }
                    }
                }
                catch { lock (sync) acting.Remove(id); throw; }
            }, CancellationToken.None);
            return act.Loop.WaitAsync(ct);
        }
    }

    async Task ActOnceAsync(string id, CancellationToken ct)
    {
        var step = Step.Land;
        try
        {
            var state = Fold(id);
            Withdraw(id);   // superseded, or a kill came between the new candidate and the end of what was asked of the old
            if (state.Stopped is null && state.Landed is null && state.Candidate is not null)
            {
                step = Step.Prove;
                using var stop = new CancellationTokenSource();   // one for the whole act, the landing included: a stop reaches the checks on a merge too
                lock (sync) stops[id] = stop;
                try
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, stop.Token);
                    if (Denies(id, state)) Append(id, new Stopped("a rule denies landing these paths"));
                    else
                    {
                        await ProveAsync(id, linked.Token);
                        state = Fold(id);
                        step = Step.Land;
                        if (state.Stopped is null && Denies(id, state)) Append(id, new Stopped("a rule denies landing these paths"));   // the rule may have changed during the proof
                        else if (state.Stopped is null && Judgement.Of(state, Requirements(state)).Step == Step.Land) await LandCandidateAsync(id, state, linked.Token);
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested && !ct.IsCancellationRequested) { }   // stopped
                finally { lock (sync) stops.Remove(id); }
            }
            if (Fold(id) is { Landed: null, Stopped: null }) return;
            Withdraw(id);   // a landing or a stop in this act ends what it still had asked
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)   // a cancellation not of the unit's end is a fault too
        {
            Block(id, new Blocked(step, e is CopyRefusedException ? "git" : "fault", e.Message, []));
        }
        finally { rows.Refresh(); }
    }

    // ---- what wakes a landing ----

    /// <summary>A wake of the landing at a time, on the bus's timer: the landing's one, which a sooner one already set stands for; none without a bus.</summary>
    void Due(string id, DateTimeOffset at)
    {
        options.Bus.Wake(WakeKind, id, at, options.Self);
    }

    /// <summary>Ends, as withdrawn, each request the landing no longer waits on (a superseded candidate's, an ended landing's); one answered stands, and a review's question is withdrawn (Work hears the end).</summary>
    void Withdraw(string id)
    {
        foreach (var request in Fold(id).Stale ?? []) options.Bus.End(request, Outcome.Refused, Withdrawn, options.Self, evidence: Withdrawn);
    }

    /// <summary>The request as the bus holds it, except that the bus's own end of a check (an orphan past its term) is a broken answer, never a timeout of the check; a review's timeout stays one.</summary>
    RequestState? Lookup(string request) =>
        options.Bus.Request(request) is { Asked.Kind: CheckKind, End: { Outcome: Outcome.TimedOut } end } held && options.Actors.Get(end.By)?.Role == "bus" ? held with { End = end with { Outcome = Outcome.Broken } } : options.Bus.Request(request);


    /// <summary>A block code may get past later (a fault, git, a push, a route's wait or its abandoned landing) is looked at again after 1, 4 and 16
    /// minutes, then every 16: once a round, so a block written again before its recheck comes (a route's request ending) leaves the wake there is. A new
    /// candidate starts the count again.</summary>
    void Recheck(string id)
    {
        if (options.Bus.Pending(WakeKind, id).Count > 0) return;
        int n;
        lock (sync) n = rechecks[id] = rechecks.GetValueOrDefault(id) + 1;
        Due(id, clock.Now + Judgement.Delays[Math.Min(n, Judgement.Delays.Length) - 1]);
    }

    /// <summary>The land key for a line, the repository and the line told apart. Each part
    /// is escaped, its dots (which separate) included.</summary>
    static string LandKind(string repo, string line) => $"land.{Escape(repo)}.{Escape(line)}";

    static string Escape(string part) => Uri.EscapeDataString(part).Replace(".", "%2E");

    /// <summary>Writes why code could not act, once per reason: the wait began at the first.</summary>
    void Block(string id, Blocked why)
    {
        if (why.On is not ("lease" or "conflict")) Recheck(id);   // the line's key is waited for in the act; a conflict is decided (an abandoned route's line is read again while it is)
        if (Fold(id).Block is { } now && now.Step == why.Step && now.On == why.On && now.Why == why.Why && now.Paths.SequenceEqual(why.Paths)) return;
        Append(id, why);
    }

    // ---- the facts ----

    FactLog<LandingFact> Log(string id)
    {
        return logs.GetOrAdd(id, i => new FactLog<LandingFact>(folder, i, clock));
    }

    LandingState Fold(string id) => LandingState.Of(Log(id).Read().Select(e => (e.At, e.Fact)), Lookup);

    /// <summary>The landings: the logs whose first fact is `Land`. A log of an earlier build opens with something else, and is no landing: it is not acted on, timed or drawn.</summary>
    IEnumerable<string> LandingIds() =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, "*.jsonl").Select(f => Path.GetFileNameWithoutExtension(f)).Where(id => Log(id).Read().FirstOrDefault().Fact is Land) : [];

    void Append(string id, LandingFact fact) => Told(id, Log(id).Append(fact), fact);
    void Told(string id, long seq, LandingFact fact)
    {
        lock (sync) if (watchers.TryGetValue(id, out var list)) foreach (var channel in list) channel.Writer.TryWrite((seq, fact));
        rows.Refresh();
    }

    /// <summary>What a candidate must pass: the declared checks, the reader, and the review the policy makes this landing's (root, or a role), folded into a requirement or check of that name.</summary>
    IReadOnlyList<Need> Requirements(LandingState landing)
    {
        IReadOnlyList<Need> declared;
        try { declared = Declaration.At(options.Locate(new RepoId(landing.Land.Repo))).Requirements; }
        catch (DeclarationRefused) { return [new Need(Declaration.File)]; }   // a declaration refused holds this landing alone: a requirement nothing meets, its sentence the block's
        return landing.Candidate is null || options.Reviews.Resolver(new RepoId(landing.Land.Repo), landing.Land.Line, landing.Paths) is not { } role || declared.Any(n => n.Name == role) ? declared : [.. declared, new Need(role, Review: true)];   // a denial is a requirement nothing meets, so no look lands it
    }

    /// <summary>Whether a rule denies landing this landing's paths, asked with the landing and its candidate as the subject: the check writes one fact for each subject and rule, wherever it is first acted on.</summary>
    bool Denies(string id, LandingState landing) => options.Reviews.Resolver(new RepoId(landing.Land.Repo), landing.Land.Line, landing.Paths, once: $"{id}/{landing.Candidate!.Commit}") == IReviews.Denied;

    /// <summary>The agent of a reading, for the rows: its ender's, else (still open) the one now seated for its role.</summary>
    Func<RequestState, string?> AgentOf(LandingState landing) => state =>
        state.End is { } end ? options.Actors.Get(end.By)?.Agent
        : state.Asked.Answerer.StartsWith("role:", StringComparison.Ordinal) ? options.Seats.Of(state.Asked.Answerer["role:".Length..], new RepoId(landing.Land.Repo))?.Agent : null;

    const int TailBytes = 16 * 1024;

    /// <summary>What a check gave, the end of the output kept in the landing's folder, as a text that scrolls inside its own box; none for a requirement no check answered.</summary>
    Row? CheckOutput(string id, Row requirement)
    {
        var name = requirement.Id[(id.Length + 1)..];
        var keep = Path.Combine(folder, id);
        if (!Directory.Exists(keep) || new DirectoryInfo(keep).EnumerateFiles($"{Uri.EscapeDataString(name)}.*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() is not { } log) return null;
        string[] tail;
        using (var stream = new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            // Only the end of the log is read: a check that wrote a great deal costs one block, not its whole output, on every refresh.
            var from = Math.Max(0, stream.Length - TailBytes);
            stream.Seek(from, SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            var text = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            if (from > 0 && text.Count > 0) text.RemoveAt(0);   // the first is likely cut mid-line
            while (text.Count > 0 && text[^1].Length == 0) text.RemoveAt(text.Count - 1);
            tail = [.. text.TakeLast(FindingLines)];
        }
        return new Row($"{requirement.Id}/output", "output", 0, Text.Written(string.Join('\n', tail)), null, RowState.Idle, null, null, null, [], new Evidence("read", log.LastWriteTimeUtc, null), [], Shape.Well, id);
    }

    /// <summary>The session whose landing holds a key, or null where its holder is no landing of this unit.</summary>
    string? HolderLanding(string? holder) => holder is not null && Log(holder).Read().FirstOrDefault().Fact is Land ? holder : null;

    /// <summary>Whether a landing's row has left the window (it finished more than a day ago), as the last build of the rows found it: what was asked about the landing
    /// leaves with it.</summary>
    public bool Gone(string landing) => gone.Contains(landing);

    volatile IReadOnlySet<string> gone = new HashSet<string>();

    IReadOnlyList<Row> BuildRows()
    {
        var built = new List<Row>();
        var left = new HashSet<string>();
        foreach (var id in LandingIds())
        {
            LandingState landing;
            try { landing = Fold(id); }
            catch (InvalidOperationException) { continue; }   // a log with no Land is not a landing
            if ((landing.Landed is not null || landing.Stopped is not null) && clock.Now - (landing.Stopped is null ? landing.LandedAt : landing.StoppedAt) > Finished && left.Add(id)) continue;
            var queue = options.Scheduler.Of(LandKind(landing.Land.Repo, landing.Land.Line));
            var place = queue.FirstOrDefault(v => v.Holder == id)?.Place ?? 0;
            var requirements = Requirements(landing);
            var children = DeliveryRows.Requirements(id, landing, requirements, AgentOf(landing), options.Actors.Describe);
            if (Waiting(id, landing) is { } waits)   // a check or a reading not yet started says why, and until when it may wait
                children = [.. children.Select(c => c.Id == $"{id}/{waits.Name}" ? c with { State = RowState.Waiting, WaitsOn = new Text(waits.Why, null), Deadline = waits.Deadline } : c)];
            var outputs = children.Select(c => (c, Output: CheckOutput(id, c))).ToList();
            children = [.. outputs.Select(o => o.Output is null ? o.c : o.c with { Children = [o.Output.Id] })];
            var judged = Judgement.Of(landing, requirements);
            built.Add(DeliveryRows.Describe(id, landing, judged, place, children));
            if (DeliveryRows.Wait(id, judged, place > 0 ? HolderLanding(queue.FirstOrDefault(v => v.Place == place - 1)?.Holder) : null, place) is { } wait) built.Add(wait);
            built.AddRange(children);
            built.AddRange(outputs.Select(o => o.Output).OfType<Row>());
            built.AddRange(DeliveryRows.Actors(id, landing, requirements, AgentOf(landing)));
            if (DeliveryRows.Route(id, landing, options.Bus.Request) is { } call) built.Add(call);
        }
        gone = left;
        return built;
    }
}
