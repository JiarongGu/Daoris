using System.Runtime.CompilerServices;
using Daoris.Drivers;
using Daoris.Drivers.Tests;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using WorkUnit = Daoris.Work.Work;

namespace Daoris.Sessions.Tests;

/// <summary>A folder of a test's own under the test output's `scratch`, removed with it as far as it will go.</summary>
sealed class Scratch : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "scratch", Guid.NewGuid().ToString("N"));

    public Scratch() => Directory.CreateDirectory(Path);

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>The fleet over the stub, noting each start so a test can see what a part was given.</summary>
sealed class SpyAgents(IAgents inner) : IAgents
{
    public List<StartRequest> Started { get; } = [];
    public IReadOnlyList<AgentInfo> Known => inner.Known;
    public Task<Run> StartAsync(StartRequest request, CancellationToken ct) { lock (Started) Started.Add(request); return inner.StartAsync(request, ct); }
    public Ticket Admit(StartRequest request, Seating seat) => inner.Admit(request, seat);
    public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct) => inner.ReadUsageAsync(account, ct);
    public Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null) => inner.SignInAsync(account, ct, phase, asked);
}

/// <summary>Copies with no history (owner 12-09: the sessions' tests lay no repository): a copy is a slot folder under the root, a holder that holds one is given
/// it again, any other the first slot nobody holds (a new one where all are held); its head is always the base, so nothing a session does is a commit and
/// nothing lands. A restart (<see cref="Restart"/>) holds nothing, so a session takes its copy again, perhaps into another slot. The next takes can be made to
/// fail (<see cref="TakeFails"/>, one each, <see cref="Failures"/> counting those thrown) or to wait (<see cref="Hold"/>).</summary>
sealed class FolderCopies(string root) : ICopies
{
    public const string Base = "0000000000000000000000000000000000000000";
    readonly Dictionary<string, CopyLease> held = [];
    readonly List<string> slots = [];

    public readonly Queue<Exception> TakeFails = new();
    public readonly SemaphoreSlim Failures = new(0);
    /// <summary>While set and not complete, a session's take waits for it: a copy no free slot is there for.</summary>
    public Task? Hold { get; set; }

    /// <summary>The holders of the copies held now.</summary>
    public IReadOnlyList<string> Held() { lock (held) return [.. held.Keys]; }

    /// <summary>The host starts again: it holds no copy until one is taken.</summary>
    public void Restart() { lock (held) held.Clear(); }

    /// <summary>A copy taken at once for a holder that is no session (another taker meanwhile), past any hold or failure.</summary>
    public CopyLease Occupy(string holder) => Lease(new CopyRequest(new RepoId("r"), holder, "main", holder));

    public async Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct)
    {
        lock (TakeFails) if (TakeFails.TryDequeue(out var fail)) { Failures.Release(); throw fail; }
        if (Hold is { } hold) await hold.WaitAsync(ct);
        return Lease(request);
    }

    CopyLease Lease(CopyRequest request)
    {
        lock (held)
        {
            if (held.TryGetValue(request.Holder, out var lease)) return lease;
            var path = slots.FirstOrDefault(s => held.Values.All(h => h.Path != s));
            if (path is null)
            {
                slots.Add(path = Directory.CreateDirectory(Path.Combine(root, "slot-" + (slots.Count + 1))).FullName);
                // The one git a session still reads of its copy is who a commit in its own shell is by (CommitIdentity.In, in the builder's kind): a slot is an
                // empty repository made in-process, with no commit and no git process, until the builder's delivery half leaves the core (design 52's route, slice 4).
                LibGit2Sharp.Repository.Init(path);
            }
            return held[request.Holder] = new CopyLease($"{request.Holder}@{path}", request.Repo, request.Branch, path);
        }
    }

    /// <summary>Makes the next read of a copy's head fail once: a fault between a start's take and its first fact.</summary>
    public bool FailNextHead;

    /// <summary>The base, for a copy held now; a copy this host does not hold (a restart's) is refused as not held, as the real keeper refuses it.</summary>
    public Task<string> HeadOfAsync(CopyLease copy, CancellationToken ct)
    {
        if (FailNextHead)
        {
            FailNextHead = false;
            return Task.FromException<string>(new IOException("the head could not be read once"));
        }
        lock (held)
            return held.Values.Any(h => h.Id == copy.Id) ? Task.FromResult(Base)
                : Task.FromException<string>(new CopyRefusedException(new Words(CopyRefusedException.NotHeld), "the copy is not held"));
    }

    public Task ReturnAsync(CopyLease copy, CancellationToken ct)
    {
        lock (held) foreach (var holder in held.Where(h => h.Value.Id == copy.Id).Select(h => h.Key).ToList()) held.Remove(holder);
        return Task.CompletedTask;
    }

    public Task<string> StatusAsync(CopyLease copy, CancellationToken ct) => Task.FromResult($"## {copy.Branch}");   // clean: its branch alone, as a copy with no change says it
    public Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null) => Task.FromResult(new Proof(Landing.NotLanded, "nothing lands", Base, []));
    public Task<IReadOnlyList<string>> TidyAsync(RepoId repo, string line, IReadOnlyList<string> branches, IReadOnlyList<string> spare, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(branches);
    public Task<MergeResult> MergeResultAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null) => throw Lands();
    public Task<string> MergeToLineAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null, string? onTip = null) => throw Lands();
    public Task PushAsync(RepoId repo, string line, CancellationToken ct) => throw Lands();
    public Task FetchLineAsync(RepoId repo, string line, CancellationToken ct) => throw Lands();
    public Task<string> RemoteAsync(RepoId repo, CancellationToken ct) => throw Lands();
    public Task<LandedWork> WorkOfAsync(RepoId repo, string commit, string from, CancellationToken ct) => throw Lands();
    public Task<string> DiffAsync(CopyLease copy, bool staged, IReadOnlyList<string> paths, CancellationToken ct) => throw Lands();
    public Task<string> LogAsync(CopyLease copy, int count, IReadOnlyList<string> paths, CancellationToken ct) => throw Lands();
    public Task<string> CommitAsync(CopyLease copy, string message, CancellationToken ct) => throw Lands();
    public Task<Ran> ScriptAsync(CopyLease copy, string path, TimeSpan timeout, CancellationToken ct) => throw Lands();
    public IRowSource Rows { get; } = new NoRows("copy");

    static NotSupportedException Lands() => new("these copies hold no repository: nothing is committed, proved or landed");
}

/// <summary>A delivery that lands nothing: the line is `main`, no commit ever reaches it (the copies make none), a stop is kept, and a watch of a landing holds
/// nothing until its session lets it go (<see cref="WatchEnded"/> counts those let go: a session that is over holds none).</summary>
sealed class NoDelivery : IDelivery
{
    public readonly SemaphoreSlim WatchEnded = new(0);
    public readonly List<(SessionId Session, string Reason)> Stops = [];

    public string LineOf(RepoId repo) => "main";
    public Task LandAsync(SessionId session, RepoId repo, string commit, CancellationToken ct) => throw new NotSupportedException("nothing lands");
    public Task StopAsync(SessionId session, string reason, CancellationToken ct) { lock (Stops) Stops.Add((session, reason)); return Task.CompletedTask; }
    public Waiting Judge(SessionId session) => new(Step.Prove, "code", DateTimeOffset.MinValue, null);
    public Task LookAsync(CancellationToken ct) => Task.CompletedTask;
    public Task<Ran> CheckAsync(SessionId session, RepoId repo, string copyPath, string name, TimeSpan timeout, CancellationToken ct) => throw new NotSupportedException("no check is declared");
    public IRowSource Rows { get; } = new NoRows("landing");

    public async IAsyncEnumerable<LandingFact> Watch(SessionId session, [EnumeratorCancellation] CancellationToken ct)
    {
        try { await Task.Delay(Timeout.Infinite, ct); }
        catch (OperationCanceledException) { }
        finally { WatchEnded.Release(); }
        yield break;
    }
}

/// <summary>A row source of the kind that publishes nothing.</summary>
sealed class NoRows(string kind) : IRowSource
{
    readonly RowFeed feed = new(0);
    public string Kind => kind;
    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);
    public Task<Answer> PressAsync(Press press, CancellationToken ct) => Task.FromResult(new Answer(null, new Words("rows.refused.none")));
}

/// <summary>The real work, except that an exit can be made to fail once.</summary>
sealed class FlakyWork(IWork inner) : IWork
{
    public bool FailNextExit;
    /// <summary>When set, the next exit is written and then fails: a kill between the ledger session's exit and the session's close.</summary>
    public bool FailAfterExit;

    public async Task ExitAsync(SessionId session, string? landed, string? reason, Actor by, CancellationToken ct)
    {
        if (FailNextExit) { FailNextExit = false; throw new IOException("the close failed once"); }
        await inner.ExitAsync(session, landed, reason, by, ct);
        if (FailAfterExit) { FailAfterExit = false; throw new IOException("the line ended after the exit"); }
    }

    public Task<SaidId> SayAsync(string words, Actor by, CancellationToken ct) => inner.SayAsync(words, by, ct);
    public IReadOnlyDictionary<string, SessionWords> WordsOfSessions() => inner.WordsOfSessions();
    public IReadOnlyList<(SessionId Session, RepoId Repo)> Open() => inner.Open();
    public Task<Asked> AskAsync(Question question, Actor asker, CancellationToken ct) => inner.AskAsync(question, asker, ct);
    public long QuestionsEarlier(string subject) => inner.QuestionsEarlier(subject);
    public event Action? EarlierChanged { add => inner.EarlierChanged += value; remove => inner.EarlierChanged -= value; }
    public Task AnswerAsync(QuestionId id, Daoris.Kernel.Outcome outcome, string words, Actor by, CancellationToken ct, string? tier = null) => inner.AnswerAsync(id, outcome, words, by, ct, tier);
    public Task<QuestionAnswer> HeardAsync(Asked asked, CancellationToken ct) => inner.HeardAsync(asked, ct);
    public Task<bool> WithdrawAsync(Asked asked, Actor asker, CancellationToken ct) => inner.WithdrawAsync(asked, asker, ct);
    public Daoris.Access.Gate Access => inner.Access;
    public Task<PanelAnswer> PanelAsync(Question question, Actor asker, CancellationToken ct) => inner.PanelAsync(question, asker, ct);
    public IReadOnlyList<(SessionId Part, string Repo, string Title, DateTimeOffset Opened)> PartsOf(SessionId from) => inner.PartsOf(from);
    public (bool Exited, string? Landed, string? Reason) ExitOf(SessionId session) => inner.ExitOf(session);
    public event Action? Exited { add => inner.Exited += value; remove => inner.Exited -= value; }
    /// <summary>When set, the next part asked fails before it opens, as a write that throws does.</summary>
    public bool FailNextPart;
    /// <summary>When set, the next part asked is opened and then fails, as a start that throws after the answer does.</summary>
    public bool FailAfterPart;
    public async Task<Parted> PartAsync(PartAsk ask, Actor by, CancellationToken ct)
    {
        if (FailNextPart) { FailNextPart = false; throw new IOException("the part could not be opened"); }
        var parted = await inner.PartAsync(ask, by, ct);
        if (FailAfterPart) { FailAfterPart = false; throw new IOException("the part could not be started"); }
        return parted;
    }
    public Task<Reply> ReplyAsync(SessionId part, CancellationToken ct) => inner.ReplyAsync(part, ct);
    public string PlaceOf(RepoId? repo) => inner.PlaceOf(repo);
    public Task<Acted> ActAsync(ActAsk ask, Actor by, CancellationToken ct) => inner.ActAsync(ask, by, ct);
    public Task<QuestionAnswer> PutAsync(Question question, Actor by, CancellationToken ct, Action<Asked>? asked = null) => inner.PutAsync(question, by, ct, asked);
    public IReadOnlyList<IRowSource> Rows => inner.Rows;
}

/// <summary>The agents a session starts parts with, where the next <see cref="Fail"/> starts can be made to throw.</summary>
sealed class FlakyAgents(Func<IAgents> inner) : IAgents
{
    public int Fail;
    public Ticket Admit(StartRequest request, Seating seat) => inner().Admit(request, seat);
    public IReadOnlyList<AgentInfo> Known => inner().Known;
    public Task<Daoris.Drivers.Run> StartAsync(StartRequest request, CancellationToken ct) =>
        Fail > 0 ? Task.FromException<Daoris.Drivers.Run>(new IOException("the agent would not start", Fail--)) : inner().StartAsync(request, ct);
    public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct) => inner().ReadUsageAsync(account, ct);
    public Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null) => inner().SignInAsync(account, ct, phase, asked);
    public Task<InquiryAnswer> InquireAsync(Inquiry inquiry, CancellationToken ct) => Inquiries.AskAsync(this, inquiry, ct);
}

/// <summary>A repository `r` known by name alone (no git: the copies are folders and nothing lands), work over it, the stub agent behind an account, and sessions.</summary>
sealed class World : IDisposable
{
    public static readonly RepoId Id = new("r");
    public static CancellationToken Bound => Daoris.Kernel.Tests.Patience.Token;
    /// <summary>How long a wait in a test may take before it fails: a hang guard, not a speed check. Another project's suites on the same machine
    /// can make a step several times slower without anything being wrong, so it is long; a wait that is met returns at once.</summary>
    public static readonly TimeSpan Patience = Daoris.Kernel.Tests.Patience.Span;

    public readonly Scratch Scratch = new();
    /// <summary>What the sessions unit logged, and a count of it.</summary>
    public readonly List<string> Logged = [];
    public readonly SemaphoreSlim LoggedSignal = new(0);
    public readonly FakeClock Clock = new();
    /// <summary>The folder role holders run in, where a repository's checkout would be.</summary>
    public string Place => Directory.CreateDirectory(Scratch.Sub("place")).FullName;
    /// <summary>Whether the supervisor role is seated for the sessions (nobody holds it in Work, so what a session asks it stands vacant: root answers).</summary>
    public bool Supervised { get; set; }
    /// <summary>Where the sessions' repository sits for their seats, where not the default.</summary>
    public string? PlaceOverride { get; set; }
    /// <summary>The supervisor's questions the session asked, in order.</summary>
    public IReadOnlyList<Asked> Questions(SessionId session) => [.. Facts(session).Select(f => f switch { Requested { Topic: not "grant", Question: { } q, Request: { } r } => new Asked(q, r), Called { Question: { } q, Request: { } r } => new Asked(q, r), _ => null }).OfType<Asked>()];
    /// <summary>Root answers the session's last question to the supervisor (root's answer is the question's exit).</summary>
    public Task Answer(SessionId session, Outcome outcome, string words) => Work.AnswerAsync(Questions(session)[^1], outcome, words, Actors.Root, Bound);
    public Accounts Accounts { get; private set; }
    int hosts;
    public readonly AccountId A;
    public readonly AccountId? B;
    public readonly string StubHome;
    /// <summary>The copies as the sessions take them, kept across a restart as a home's are: the next takes can be made to throw (TakeFails, one each;
    /// Failures counts those thrown).</summary>
    public FolderCopies Copies;
    /// <summary>While set before a restart, every take of the host that starts waits for it (set its result to let them go).</summary>
    public TaskCompletionSource? HeldTakes;
    public NoDelivery Delivery = null!;
    public FlakyWork Work = null!;
    public AgentFleet Fleet = null!;
    public SpyAgents Spy = null!;
    public IActors Actors = null!;
    public readonly FlakyAgents Flaky;
    public SessionManager SessionManager = null!; public Bus Bus = null!;
    /// <summary>The account root picked for every session, if any.</summary>
    public AccountId? Pick { get; set; }
    /// <summary>What the builder role is cast to, wherever a repository sits; none: what the work unit's casting says.</summary>
    public Seat? BuilderCast { get; set; }
    /// <summary>An account of the second stub agent, signed in.</summary>
    public AccountId SignInSecond()
    {
        var account = Accounts.Add(TestAgents.StubSecond, Scratch.Sub("second-home"));
        return Fleet.SignInAsync(account, Bound).Result == true ? account : throw new InvalidOperationException("the second stub would not sign in");
    }
    /// <summary>What the machine reads, set by a test, and the one scheduler of the units over it (a restart makes a new one).</summary>
    public readonly TestMachine Machine = new();
    public Scheduler Scheduler { get; private set; } = null!;

    /// <summary>A session of Daoris's held and the memory read short: the next session asked waits on the machine. Disposing it gives the room back.</summary>
    public async Task<AdmissionLease> Busy()
    {
        var held = await Scheduler.TakeAsync(new Daoris.Kernel.AdmissionRequest(Daoris.Kernel.AdmissionRequest.Session, "someone else", "builder/stub", TimeSpan.FromMinutes(30)) { Repo = "r" }, Bound);
        Machine.Memory = 1;
        return held;
    }

    /// <summary>Until the session's row says its next part waits for the machine: the ticket's live reason, which no fact keeps.</summary>
    public Task<Row> Waiting(SessionId session) =>
        RowWhere(SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.WaitsOn?.Words?.Key == MachineWords.WaitsMemory);
    CancellationTokenSource holders = null!;

    /// <summary>The agent the reader role is cast to, where a test reads; the home's casting otherwise.</summary>
    public string? ReaderAgent { get; set; }

    /// <summary>A second account of the stub when asked.</summary>
    public World(bool second = false, string? reader = null)
    {
        ReaderAgent = reader;
        Flaky = new FlakyAgents(() => Spy);
        Copies = new FolderCopies(Scratch.Sub("root"));
        Accounts = new Accounts(new FileStore(Scratch.Sub("accounts")), Clock, TestAgents.All);
        StubHome = Scratch.Sub("stub-home");
        A = Accounts.Add(TestAgents.Stub, StubHome);
        if (second) B = Accounts.Add(TestAgents.Stub, Scratch.Sub("stub-home-b"));
        Open();
        foreach (var account in new[] { A, B }.OfType<AccountId>())
            if (Fleet.SignInAsync(account, Bound).Result != true) throw new InvalidOperationException("the stub would not sign in");
    }

    /// <summary>Every unit over the same folders: what the process starting again is.</summary>
    void Open()
    {
        Scheduler = new Scheduler(Machine, Clock);
        Copies.Hold = HeldTakes?.Task;
        var stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Drivers.Stub" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        Fleet = new AgentFleet(Accounts, new HeldProcesses(Scratch.Sub("held")), Clock, new AgentFleetOptions
        {
            Toolchain = TestAgents.Pointing(Scratch.Sub("toolchain-home"), stub, "stub", "stub-second"),
            Zone = TimeZoneInfo.Utc,
            OpenTimeout = Timeout.InfiniteTimeSpan, ReadTimeout = Timeout.InfiniteTimeSpan,   // the fleet's deadlines are on the clock the tests move for the sessions' own timers: none ends an agent's open or read
            Scheduler = Scheduler,
        });
        Spy = new SpyAgents(Fleet);
        var actors = new Actors(Path.Combine(Scratch.Sub("work"), "actors"), Clock);
        var work = new WorkUnit(new WorkOptions(Scratch.Sub("work"), new Bus(Path.Combine(Scratch.Sub("work"), "bus"), Clock, actors.Mint(ActorKind.Job, null, new ActorScope("bus"))), Clock, actors) { PlaceOf = repo => $"machine/{repo.Value}", Area = new CopyArea(), Start = (session, repo) => { if (!Quiet) _ = SessionManager.StartPart(session, repo); }, Scheduler = Scheduler });
        Delivery = new NoDelivery();
        // Work's bus runs its timers, and its role holders are run by Agents' inquirer over the same fleet: the composition wires the port.
        holders = new CancellationTokenSource();
        _ = Task.WhenAll(work.Bus.RunAsync(holders.Token), new HolderRunner(work, new AgentInquirer(Spy), Clock, new HolderOptions(_ => Place)).RunAsync(holders.Token)).ContinueWith(_ => { }, TaskScheduler.Default);
        Actors = work.Actors; Bus = work.Bus;
        Work = new FlakyWork(work);
        SessionManager = new SessionManager(new SessionManagerOptions(Work, Delivery, Copies, Flaky, Scratch.Sub("lines-state"), TestAgents.Stub, work.Actors)
        {
            Clock = Clock, Bus = work.Bus, Turn = () => work.Turn, Scheduler = Scheduler,
            AccountTag = id => Accounts.List().Single(a => a.Id == id).Tag,
            Accounts = new FleetAccounts(Accounts, _ => Pick),
            Seats = new BuilderCastOver(() => BuilderCast, () => Supervised, () => PlaceOverride, new Daoris.Work.Seats(work), () => ReaderAgent),
            Known = name => name is "other" or "r",
            Log = text => { lock (Logged) Logged.Add(text); LoggedSignal.Release(); },
        });
    }

    /// <summary>The host crashes and starts again over the same folders: nothing is released, the part processes are killed where they stand,
    /// and the sessions left behind write no more (their life is over), as a dead process writes nothing.</summary>
    public void Reopen()
    {
        SessionManager.Life.Cancel();
        holders.Cancel();
        foreach (var record in Directory.GetFiles(Scratch.Sub("held")))
        {
            try { System.Diagnostics.Process.GetProcessById(int.Parse(Path.GetFileNameWithoutExtension(record))).Kill(true); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or FormatException) { }
        }
        // The fleet that outlives the kill notes each death against its account, as a dead host would not: those strikes are not the crash's.
        // The restarted host reads a copy of the accounts as the kill left them, cleared of strikes; a strike the old fleet notes later, however
        // long a loaded machine takes to note it, lands in the folder nobody reads.
        Fleet.Dispose();
        var last = Scratch.Sub(hosts == 0 ? "accounts" : "accounts-" + hosts);
        var next = new FileStore(Scratch.Sub("accounts-" + ++hosts));
        var from = new FileStore(last);
        // Read under the lock each write of the old fleet holds: a file met half way through its replace is a file the copy would not see, and
        // the restarted host would find no accounts at all.
        foreach (var name in from.Names().Union(["accounts", "conversations"]))
        {
            using var held = from.Lock(name, TimeSpan.FromSeconds(10));
            if (from.Read<System.Text.Json.JsonElement?>(name) is { } json) next.Write(name, json);
        }
        Accounts = new Accounts(next, Clock, TestAgents.All);
        foreach (var account in Accounts.List()) Accounts.Switch(account.Id, true);
        Copies.Restart();
        Open();
    }

    /// <summary>The words a fold of a session's facts is handed where a test needs none of its own.</summary>
    public static readonly SessionWords Told = new("T", "B", "A");

    /// <summary>While set, a ledger session opened has no session started (the host's start is not made): what the test starts itself.</summary>
    bool Quiet;

    /// <summary>Words said and opened as a ledger session, with no session started.</summary>
    public async Task<SessionId> Session(string title, string brief, string ask = "Add a file.")
    {
        var said = await Work.SayAsync(ask, Actors.Root, Bound);
        Quiet = true;
        try { return (await Work.PartAsync(new PartAsk(Id, title, brief) { Said = said }, Actors.Root, Bound)).Session!; }
        finally { Quiet = false; }
    }

    public async Task<SessionId> Start(string title, string brief) => await SessionManager.StartAsync(await Session(title, brief), Id, Bound);

    /// <summary>Where a standing session works: a folder of its own, no repository.</summary>
    public string StandingHome => Directory.CreateDirectory(Path.Combine(Scratch.Path, "standing-home")).FullName;

    /// <summary>A standing session (a role's conversation with no copy, repository or ledger row) whose brief is the words given, serving one tool, `note`; stood again after a restart it resumes.</summary>
    public Task<SessionId> Stand(string brief, string id = "assistant") =>
        SessionManager.StandAsync(new StandingSession(id, "Assistant", "assistant", StandingHome, _ => [new Tool("note", "Keeps a note.", [], (_, _) => Task.FromResult("noted"))], () => brief), Bound);

    /// <summary>A standing session stood and spoken to: its first word opens its first part, briefed.</summary>
    public async Task<SessionId> Begin(string brief, string id = "assistant")
    {
        var session = await Stand(brief, id);
        await SessionManager.SayAsync(session, "begin", Level.Ordinary, Actors.Root, Bound);
        return session;
    }

    public IReadOnlyList<SessionFact> Facts(SessionId session) => SessionManager.Facts(session);


    public string Turns(SessionId session)
    {
        // Opened for sharing: the stub may be replacing the count as a turn begins.
        using var stream = new FileStream(Path.Combine(StubHome, "conversations", Facts(session).OfType<PartOpened>().First().Conversation), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(stream).ReadToEnd();
    }

    /// <summary>Waits for what the session's facts will show; a wait that never ends fails the test instead of hanging it.</summary>
    public async Task Until(SessionId session, Func<IReadOnlyList<SessionFact>, bool> done, string what)
    {
        using var stop = new CancellationTokenSource(Patience);
        while (!done(Facts(session)))
        {
            if (stop.IsCancellationRequested) throw new TimeoutException("never saw: " + what + "; the facts: " + string.Join(", ", Facts(session).Select(f => f is Waits w ? "Waits(" + w.Why + ")" : f is MoveFailed m ? "MoveFailed(" + m.Why + ")" : f is PartEnded e ? "PartEnded(" + e.How + ")" : f.GetType().Name)));
            await Task.Delay(25);
        }
    }

    /// <summary>Until the session's one timer on the bus is due at <paramref name="at"/>: what a "not before" asks, read where it is kept.</summary>
    public Task UntilDue(SessionId session, DateTimeOffset at) =>
        Until(session, _ => SessionManager.Options.Bus!.Pending("line.due@1", session.Value) is [var due] && due == at, $"the line's timer due at {at:u}");

    /// <summary>The first row of a kind that satisfies the test, from the snapshot or a later change.</summary>
    public static async Task<Row> RowWhere(IRowSource source, Func<Row, bool> match)
    {
        using var stop = new CancellationTokenSource(Patience);
        await foreach (var change in source.Watch(stop.Token))
            if (change is Upserted u && match(u.Row)) return u.Row;
        throw new InvalidOperationException("no row matched");
    }

    public IRowSource WorkRows(string kind) => Work.Rows.Single(r => r.Kind == kind);

    public void Dispose()
    {
        holders.Cancel();
        SessionManager.Dispose();
        Fleet.Dispose();
        Scratch.Dispose();
    }
}

/// <summary>The builder role cast to what a test sets; every other role as the casting under it says.</summary>
sealed class BuilderCastOver(Func<Seat?> builder, Func<bool> supervised, Func<string?> place, ISeats inner, Func<string?> reader) : ISeats
{
    public string PlaceOf(RepoId repo) => place() ?? inner.PlaceOf(repo);
    public SeatTable Read() => inner.Read();
    public Seat? Of(string role, RepoId repo) => role == CastRoles.Builder && builder() is { } row ? row : role == "reader" && reader() is { } agent ? new Seat(role, "machine", agent, "any") : role == "supervisor" && supervised() ? new Seat(role, "machine", "stub", "any") : inner.Of(role, repo);
}
