using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>Where runs keep their facts and how their repositories are found. Leases is the machine's queue (the land lease is one of its kinds).</summary>
public sealed record DeliveryOptions(ICopies Copies, Func<RepoId, string> Locate, string State, Leases Leases, IClock? Clock = null)
{
    /// <summary>Starts the checks; null keeps one under State.</summary>
    public HeldProcesses? Held { get; init; }
    /// <summary>The way a reading agent is asked a question; null: a reading is root's, as for a seat nobody holds.</summary>
    public IInquirer? Inquirer { get; init; }
    /// <summary>The reviews whose record is Work's question: a role's or the owner's review of a landing, a landing's decision, and root's card for a check not given.</summary>
    public required IReviews Reviews { get; init; }
    /// <summary>Every check and review is a request on this bus, ended by whoever answers; its end wakes the run, and its timers wake it too.</summary>
    public required Bus Bus { get; init; }
    /// <summary>The minted job actor that opens the checks, ends a declared one, and sets the run's timers.</summary>
    public required Actor Self { get; init; }
    /// <summary>The actors of the home: a reader is minted as a session of its own, and the sessions that made a run's work are read through them.</summary>
    public required IActors Actors { get; init; }
    /// <summary>Whether a presser holds an act: a press that stops a run holds `close`, as it declines the work with nothing landed.</summary>
    public required IPermits Permits { get; init; }
    /// <summary>The actors that made a run's work (a line's parts): none of their sessions answers a check or a review of it; none known, no reader starts and a check is root's.</summary>
    public Func<RunId, IReadOnlyList<string>>? Makers { get; init; }
    /// <summary>Who each role a check names is cast to: the reading is of that seat's agent, account, model and effort, read afresh at each ask.</summary>
    public ISeats Seats { get; init; } = new NobodySeats();
    /// <summary>How many checks marked heavy run at once on this machine.</summary>
    public int HeavyPlaces { get; init; } = 2;
    /// <summary>What one declared minute lasts when a deadline is enforced.</summary>
    public TimeSpan Minute { get; init; } = TimeSpan.FromMinutes(1);
    /// <summary>The routes plugins serve, for a repository whose declaration lands through one (`delivery.route`); with none, such a run waits on `route`.</summary>
    public IRoutes? Routes { get; init; }
}

/// <summary>Runs, one fact log each (nothing else is stored). Code acts on a run when something wakes it: a candidate submitted, a holder's answer,
/// a timer on the bus (a broken answer's retry, a block looked at again), a stop, or the start's one look at each open run. It lands a candidate
/// whose requirements all pass, under the line's land lease, and returns the copy of a run that landed or stopped; where it cannot, it writes why.
/// One act per run at a time; a wake while it acts acts once more after it.</summary>
public sealed partial class Delivery : IDelivery, IDisposable
{
    static readonly TimeSpan Finished = TimeSpan.FromDays(1);
    /// <summary>The bus timer that wakes a run, its subject the run.</summary>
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
    readonly Dictionary<string, FactLog<RunFact>> logs = [];
    readonly Dictionary<string, CancellationTokenSource> stops = [];   // what ends the check or reader a look is running for a run
    readonly Dictionary<string, Acting> acting = [];   // the runs an act is carrying out now
    readonly HashSet<string> waiting = [];   // each request (a route's, a review's) whose end is waited on
    readonly Dictionary<string, int> rechecks = [];   // the looks again in a row at a run's block
    readonly Dictionary<string, List<Channel<(long Seq, RunFact Fact)>>> watchers = [];
    readonly CancellationTokenSource life = new();
    readonly IDisposable? woken;

    public Delivery(DeliveryOptions options)
    {
        this.options = options;
        clock = options.Clock ?? new SystemClock();
        held = options.Held ?? new HeldProcesses(Path.Combine(options.State, "processes"));
        folder = Path.Combine(options.State, "runs");
        rows = new DeliveryRows(BuildRows, SendBackAsync, (id, by) => options.Permits.Holds(by, Acts.Close, options.Seats.PlaceOf(new RepoId(Fold(id).Taken.Repo))), clock);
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
        woken?.Dispose();
    }

    public IRowSource Rows => rows;

    public async Task<RunId> StartAsync(RepoId repo, string quest, string branch, CancellationToken ct)
    {
        var id = new RunId("run-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(quest)))[..12]);
        if (Log(id.Value).Read().FirstOrDefault().Fact is Taken) return id;
        var declaration = Declaration.At(options.Locate(repo));
        var copy = await options.Copies.TakeAsync(new CopyRequest(repo, branch, declaration.Line, id.Value), ct);
        Append(id.Value, new Taken(repo.Value, quest, branch, declaration.Line, copy.Id, copy.Path));
        return id;
    }

    public async Task SubmitAsync(RunId run, string commit, CancellationToken ct)
    {
        var state = Fold(run.Value);
        if (state.Stopped is not null || state.Landed is not null) throw new InvalidOperationException("the run has ended");
        var (candidate, paths) = await Task.Run(() => Candidates.Describe(options.Locate(new RepoId(state.Taken.Repo)), state.Taken.Line, commit), ct);
        if (state.Candidate?.Commit == candidate.Commit) return;
        Append(run.Value, new Submitted(candidate, paths));
        Withdraw(run.Value);   // what the run asked about the candidate before is no longer wanted
        lock (sync) rechecks.Remove(run.Value);
        Due(run.Value, clock.Now);   // the candidate wakes its run
    }

    public async Task StopAsync(RunId run, string reason, CancellationToken ct)
    {
        var state = Fold(run.Value);
        if (state.Stopped is null && state.Landed is null) Append(run.Value, new Stopped(reason));
        lock (sync) { if (stops.TryGetValue(run.Value, out var running)) running.Cancel(); }   // ends the check's process tree, or the reader
        await ActAsync(run.Value, ct);   // an act in flight acts once more when what it runs has ended, and returns the copies
    }

    /// <summary>The requirement of the red the owner's stop of a run writes.</summary>
    public const string OwnerStop = "stopped";

    /// <summary>A press that stops a run, by whoever pressed it: its candidate goes back to its builder as a red naming who stopped it, what proves or lands it ends, and what it asked is withdrawn. The run
    /// waits on Build for the next candidate; only the line's own stop ends the run.</summary>
    async Task SendBackAsync(string id, Actor by, CancellationToken ct)
    {
        if (Fold(id) is { Stopped: null, Landed: null, Red: null, Candidate: { } candidate })
        {
            var who = by.Kind == ActorKind.Owner ? "The owner" : by.Role ?? by.Id;   // worded by who pressed
            Append(id, new Red(OwnerStop, $"{who} stopped this run before it landed. Go on as {who} says next; whatever you commit is submitted again.", candidate.Commit));
        }
        lock (sync) { if (stops.TryGetValue(id, out var running)) running.Cancel(); }   // ends the check's process tree, or the reader
        await ActAsync(id, ct);   // takes what the run asked, owed now
    }

    public Waiting Judge(RunId run) => Judgement.Of(Fold(run.Value), Requirements(Fold(run.Value)));

    public async IAsyncEnumerable<RunFact> Watch(RunId run, [EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<(long Seq, RunFact Fact)>();
        lock (sync) (watchers.TryGetValue(run.Value, out var list) ? list : watchers[run.Value] = []).Add(channel);
        try
        {
            var seen = 0L;
            foreach (var (seq, _, fact) in Log(run.Value).Read()) { seen = seq; yield return fact; }
            await foreach (var (seq, fact) in channel.Reader.ReadAllAsync(ct))
                if (seq > seen) yield return fact;
        }
        finally { lock (sync) watchers[run.Value].Remove(channel); }
    }

    /// <summary>Acts once at each run: what the start does, so each open run is judged once; a wake does it for one run.</summary>
    public async Task LookAsync(CancellationToken ct)
    {
        await Task.WhenAll(RunIds().Select(id => ActAsync(id, ct)));
        rows.Refresh();
    }

    // ---- acts ----

    /// <summary>A wake of one run: its act runs on its own, or once more after the one in flight.</summary>
    void Wake(string id) => _ = ActAsync(id, life.Token).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.NotOnRanToCompletion);

    /// <summary>The run's act, or the one in flight, which then acts once more: it ends when nothing woke the run while it acted. It acts for the unit's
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
            if (state.Freed) return;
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
                        else if (state.Stopped is null && Judgement.Of(state, Requirements(state)).Step == Step.Land) await LandAsync(id, state, linked.Token);
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested && !ct.IsCancellationRequested) { }   // stopped: Return follows
                finally { lock (sync) stops.Remove(id); }
            }
            state = Fold(id);
            if (state.Landed is null && state.Stopped is null) return;
            Withdraw(id);   // a landing or a stop in this act ends what it still had asked
            step = state.Stopped is null ? Step.Return : Step.Stopped;
            await ReturnAsync(id, state, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)   // a cancellation not of the unit's end is a fault too
        {
            Block(id, new Blocked(step, e is CopyRefusedException ? "git" : "fault", e.Message, []));
        }
        finally { rows.Refresh(); }
    }

    // ---- what wakes a run ----

    /// <summary>A wake of the run at a time, on the bus's timer: the run's one, which a sooner one already set stands for; none without a bus.</summary>
    void Due(string id, DateTimeOffset at)
    {
        options.Bus.Wake(WakeKind, id, at, options.Self);
    }

    /// <summary>Ends, as withdrawn, each request the run no longer waits on (a superseded candidate's, an ended run's); one answered stands, and a review's question is withdrawn (Work hears the end).</summary>
    void Withdraw(string id)
    {
        foreach (var request in Fold(id).Stale ?? []) options.Bus.End(request, Outcome.Refused, Withdrawn, options.Self, evidence: Withdrawn);
    }

    /// <summary>The request as the bus holds it, except that the bus's own end of a check (an orphan past its term) is a broken answer, never a timeout of the check; a review's timeout stays one.</summary>
    RequestState? Lookup(string request) =>
        options.Bus.Request(request) is { Asked.Kind: CheckKind, End: { Outcome: Outcome.TimedOut } end } held && options.Actors.Get(end.By)?.Role == "bus" ? held with { End = end with { Outcome = Outcome.Broken } } : options.Bus.Request(request);

    IReadOnlyList<string> Makers(string id) => options.Makers?.Invoke(new RunId(id)) ?? [];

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

    async Task ReturnAsync(string id, RunState run, CancellationToken ct)
    {
        var copy = new CopyLease(run.Taken.CopyId, new RepoId(run.Taken.Repo), run.Taken.Branch, run.Taken.CopyPath);
        try { await options.Copies.ReturnAsync(copy, ct); }
        catch (CopyRefusedException e) when (e.Reason.Key == CopyRefusedException.NotHeld) { }   // freed before a restart cut the fact short
        Append(id, new Returned());
    }

    /// <summary>The land lease's kind for a line, the repository and the line told apart. It names a file in the lease store, so each part
    /// is escaped to characters a file name may hold on every system (a `:` is not one on Windows) and its dots, which separate.</summary>
    static string LandKind(string repo, string line) => $"land.{Escape(repo)}.{Escape(line)}";

    static string Escape(string part) => Uri.EscapeDataString(part).Replace(".", "%2E");

    /// <summary>Writes why code could not act, once per reason: the wait began at the first.</summary>
    void Block(string id, Blocked why)
    {
        if (why.On is not ("lease" or "conflict")) Recheck(id);   // a lease is waited for in the act; a conflict is decided (an abandoned route's line is read again while it is)
        if (Fold(id).Block is { } now && now.Step == why.Step && now.On == why.On && now.Why == why.Why && now.Paths.SequenceEqual(why.Paths)) return;
        Append(id, why);
    }

    // ---- the facts ----

    FactLog<RunFact> Log(string id)
    {
        lock (sync) return logs.TryGetValue(id, out var log) ? log : logs[id] = new FactLog<RunFact>(folder, id, clock);
    }

    RunState Fold(string id) => RunState.Of(Log(id).Read().Select(e => (e.At, e.Fact)), Lookup);

    IEnumerable<string> RunIds() =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, "*.jsonl").Select(f => Path.GetFileNameWithoutExtension(f)) : [];

    void Append(string id, RunFact fact)
    {
        var seq = Log(id).Append(fact);
        lock (sync)
            if (watchers.TryGetValue(id, out var list))
                foreach (var channel in list) channel.Writer.TryWrite((seq, fact));
        rows.Refresh();
    }

    /// <summary>What a candidate must pass: the declared checks, the reader, and the review the policy makes this landing's (the owner, or a role), folded into a requirement or check of that name.</summary>
    IReadOnlyList<Need> Requirements(RunState run)
    {
        IReadOnlyList<Need> declared;
        try { declared = Declaration.At(options.Locate(new RepoId(run.Taken.Repo))).Requirements; }
        catch (DeclarationRefused) { return [new Need(Declaration.File)]; }   // a declaration refused holds this run alone: a requirement nothing meets, its sentence the block's
        return run.Candidate is null || options.Reviews.Resolver(new RepoId(run.Taken.Repo), run.Taken.Line, run.Paths) is not { } role || declared.Any(n => n.Name == role) ? declared : [.. declared, new Need(role, Review: true)];   // a denial is a requirement nothing meets, so no look lands it
    }

    /// <summary>Whether a rule denies landing this run's paths, asked with the run and its candidate as the subject: the check writes one fact for each subject and rule, wherever it is first acted on.</summary>
    bool Denies(string id, RunState run) => options.Reviews.Resolver(new RepoId(run.Taken.Repo), run.Taken.Line, run.Paths, once: $"{id}/{run.Candidate!.Commit}") == IReviews.Denied;

    /// <summary>The agent of a reading, for the rows: its ender's, else (still open) the one now seated for its role.</summary>
    Func<RequestState, string?> AgentOf(RunState run) => state =>
        state.End is { } end ? options.Actors.Get(end.By)?.Agent
        : state.Asked.Answerer.StartsWith("role:", StringComparison.Ordinal) ? options.Seats.Of(state.Asked.Answerer["role:".Length..], new RepoId(run.Taken.Repo))?.Agent : null;

    const int TailBytes = 16 * 1024;

    /// <summary>What a check gave, the end of the output kept in the run's folder, as a text that scrolls inside its own box; none for a requirement no check answered.</summary>
    Row? CheckOutput(string run, Row requirement, string quest)
    {
        var name = requirement.Id[(run.Length + 1)..];
        var keep = Path.Combine(folder, run);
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
        return new Row($"{requirement.Id}/output", "output", 0, Text.Written(string.Join('\n', tail)), null, RowState.Idle, null, null, null, [], new Evidence("read", log.LastWriteTimeUtc, null), [], Shape.Well, quest);
    }

    /// <summary>The quest a run delivers, or null where the holder of a lease is no run of this unit.</summary>
    string? QuestOf(string? run)
    {
        if (run is null) return null;
        try { return Fold(run).Taken.Quest; }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>Whether a run's row has left the window (it finished more than a day ago), as the last build of the rows found it: what was asked about the run
    /// leaves with it.</summary>
    public bool Gone(string run) => gone.Contains(run);

    volatile IReadOnlySet<string> gone = new HashSet<string>();

    IReadOnlyList<Row> BuildRows()
    {
        var built = new List<Row>();
        var left = new HashSet<string>();
        foreach (var id in RunIds())
        {
            RunState run;
            try { run = Fold(id); }
            catch (InvalidOperationException) { continue; }   // a log with no copy taken is not a run
            if (run.Freed && clock.Now - run.FreedAt > Finished && left.Add(id)) continue;
            var queue = options.Leases.Of(LandKind(run.Taken.Repo, run.Taken.Line));
            var place = queue.FirstOrDefault(v => v.Holder == id)?.Place ?? 0;
            var requirements = Requirements(run);
            var children = DeliveryRows.Requirements(id, run, requirements, AgentOf(run), options.Actors.Describe);
            var outputs = children.Select(c => (c, Output: CheckOutput(id, c, run.Taken.Quest))).ToList();
            children = [.. outputs.Select(o => o.Output is null ? o.c : o.c with { Children = [o.Output.Id] })];
            var judged = Judgement.Of(run, requirements);
            built.Add(DeliveryRows.Describe(id, run, judged, place, children));
            if (DeliveryRows.Wait(id, run, judged, place > 0 ? QuestOf(queue.FirstOrDefault(v => v.Place == place - 1)?.Holder) : null, place) is { } wait) built.Add(wait);
            built.AddRange(children);
            built.AddRange(outputs.Select(o => o.Output).OfType<Row>());
            built.AddRange(DeliveryRows.Actors(id, run, requirements, AgentOf(run)));
            if (DeliveryRows.Route(id, run, options.Bus.Request) is { } call) built.Add(call);
        }
        gone = left;
        return built;
    }
}
