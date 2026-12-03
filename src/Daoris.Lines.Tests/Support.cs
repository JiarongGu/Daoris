using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Daoris.Agents;
using Daoris.Agents.Tests;
using Channel = System.Threading.Channels.Channel;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Delivery.Tests;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using RunFact = Daoris.Delivery.RunFact;
using Slots = Daoris.Copies.Copies;
using DeliveryUnit = Daoris.Delivery.Delivery;
using WorkUnit = Daoris.Work.Work;

namespace Daoris.Lines.Tests;

/// <summary>A delivery that also lets a test say what a check answered, as the proof being built beside this unit will: every other call is
/// the real one's. Disposing it is the host's end, which ends the acts it carries.</summary>
sealed class WatchedDelivery(IDelivery inner) : IDelivery, IDisposable
{
    public void Dispose() => (inner as IDisposable)?.Dispose();

    readonly List<Channel<RunFact>> subscribers = [];

    public void Inject(RunFact fact)
    {
        lock (subscribers) foreach (var s in subscribers) s.Writer.TryWrite(fact);
    }

    public async IAsyncEnumerable<RunFact> Watch(RunId run, [EnumeratorCancellation] CancellationToken ct)
    {
        var merged = Channel.CreateUnbounded<RunFact>();
        lock (subscribers) subscribers.Add(merged);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ = Task.Run(async () =>
        {
            try { await foreach (var fact in inner.Watch(run, stop.Token)) merged.Writer.TryWrite(fact); }
            catch (OperationCanceledException) { }
        }, CancellationToken.None);
        try { await foreach (var fact in merged.Reader.ReadAllAsync(ct)) yield return fact; }
        finally
        {
            stop.Cancel();
            lock (subscribers) subscribers.Remove(merged);
        }
    }

    /// <summary>Failures the next starts throw, one each; Failures counts those thrown.</summary>
    public readonly Queue<Exception> StartFails = new();
    public readonly SemaphoreSlim Failures = new(0);
    public Task<RunId> StartAsync(RepoId repo, string quest, string branch, CancellationToken ct)
    {
        lock (StartFails) if (StartFails.TryDequeue(out var fail)) { Failures.Release(); return Task.FromException<RunId>(fail); }
        return inner.StartAsync(repo, quest, branch, ct);
    }
    public bool FailNextSubmit;
    public Task SubmitAsync(RunId run, string commit, CancellationToken ct) =>
        FailNextSubmit ? Task.Run(() => { FailNextSubmit = false; throw new IOException("the submit failed once"); }) : inner.SubmitAsync(run, commit, ct);
    public Task StopAsync(RunId run, string reason, CancellationToken ct) => inner.StopAsync(run, reason, ct);
    public Waiting Judge(RunId run) => inner.Judge(run);
    public Task LookAsync(CancellationToken ct) => inner.LookAsync(ct);
    public Task<Ran> CheckAsync(RunId run, string name, TimeSpan timeout, CancellationToken ct) => inner.CheckAsync(run, name, timeout, ct);
    public IRowSource Rows => inner.Rows;
}

/// <summary>The real work, except that a close can be made to fail once.</summary>
sealed class FlakyWork(IWork inner) : IWork
{
    public bool FailNextClose;

    public Task CloseAsync(QuestId quest, Closing closing, CancellationToken ct) =>
        FailNextClose ? Task.Run(() => { FailNextClose = false; throw new IOException("the close failed once"); }) : inner.CloseAsync(quest, closing, ct);

    public Task<AskId> AskAsync(string words, IReadOnlyList<Requirement> requirements, CancellationToken ct) => inner.AskAsync(words, requirements, ct);
    public Task<QuestId> PublishAsync(AskId ask, RepoId repo, string title, string brief, CancellationToken ct) => inner.PublishAsync(ask, repo, title, brief, ct);
    public Task<bool> TakeAsync(QuestId quest, string taker, CancellationToken ct) => inner.TakeAsync(quest, taker, ct);
    public Task<QuestionId> AskAsync(Question question, Actor asker, CancellationToken ct) => inner.AskAsync(question, asker, ct);
    public long QuestionsEarlier(string subject) => inner.QuestionsEarlier(subject);
    public event Action? EarlierChanged { add => inner.EarlierChanged += value; remove => inner.EarlierChanged -= value; }
    public Task AnswerAsync(QuestionId id, Daoris.Kernel.Outcome outcome, string words, Actor by, CancellationToken ct, string? tier = null) => inner.AnswerAsync(id, outcome, words, by, ct, tier);
    public Task<QuestionAnswer> AnsweredAsync(QuestionId id, CancellationToken ct) => inner.AnsweredAsync(id, ct);
    public Task<bool> TakeAnswerAsync(QuestionId id, Actor asker, CancellationToken ct) => inner.TakeAnswerAsync(id, asker, ct);
    public Daoris.Access.Gate Access => inner.Access;
    public Task<PanelAnswer> PanelAsync(Question question, Actor asker, CancellationToken ct) => inner.PanelAsync(question, asker, ct);
    public QuestId? PartOf(QuestId from, RepoId repo, string title) => inner.PartOf(from, repo, title);
    public IReadOnlyList<(QuestId Part, string Repo, string Title)> PartsOf(QuestId from) => inner.PartsOf(from);
    public Task<QuestId> AskPartAsync(QuestId from, RepoId repo, string title, string brief, string taker, CancellationToken ct) => inner.AskPartAsync(from, repo, title, brief, taker, ct);
    public Task<Reply> ReplyAsync(QuestId part, CancellationToken ct) => inner.ReplyAsync(part, ct);
    public IReadOnlyList<IRowSource> Rows => inner.Rows;
}

/// <summary>The agents a line starts parts with, where the next <see cref="Fail"/> starts can be made to throw.</summary>
sealed class FlakyAgents(Func<IAgents> inner) : IAgents
{
    public int Fail;
    public IReadOnlyList<AgentInfo> Known => inner().Known;
    public Task<Daoris.Agents.Run> StartAsync(StartRequest request, CancellationToken ct) =>
        Fail > 0 ? Task.FromException<Daoris.Agents.Run>(new IOException("the agent would not start", Fail--)) : inner().StartAsync(request, ct);
    public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct) => inner().ReadUsageAsync(account, ct);
    public Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null) => inner().SignInAsync(account, ct, phase);
    public Task<InquiryAnswer> InquireAsync(Inquiry inquiry, CancellationToken ct) => Inquiries.AskAsync(this, inquiry, ct);
}

/// <summary>The build role's supervisor, scripted: nobody unless Held; a held supervisor's answer is what the test gives (Answer). As Work does, an ask
/// about something returns the question asked before about it until the line takes that one, and a say is its own question whoever holds the role (one
/// nobody holds waits for its exit); Took holds what the line took.</summary>
sealed class RecordingSupervision : ISupervision
{
    readonly List<(string Role, LineId Line)> asked = [];
    readonly List<TaskCompletionSource<HolderAnswer>> open = [];
    readonly Dictionary<string, string> about = [];
    readonly HashSet<string> took = [];

    public bool Held { get; set; }

    /// <summary>What was asked so far, copied under the lock the asks are written under: a part's task may be asking as a test reads.</summary>
    public IReadOnlyList<(string Role, LineId Line)> Asked { get { lock (asked) return [.. asked]; } }

    public IReadOnlyCollection<string> Took { get { lock (asked) return [.. took]; } }

    public Task<string?> AskAsync(string role, string line, string question, CancellationToken ct, string? about = null)
    {
        lock (asked)
        {
            asked.Add((role, new LineId(line)));
            if (!Held) return Task.FromResult<string?>(null);
            if (about is not null && this.about.TryGetValue($"{line}/{about}", out var same) && !took.Contains(same)) return Task.FromResult<string?>(same);
            open.Add(new(TaskCreationOptions.RunContinuationsAsynchronously));
            var id = "q" + (open.Count - 1);
            if (about is not null) this.about[$"{line}/{about}"] = id;
            return Task.FromResult<string?>(id);
        }
    }

    public Task<string?> TellAsync(string role, string line, string words, CancellationToken ct) { lock (asked) { open.Add(new(TaskCreationOptions.RunContinuationsAsynchronously)); return Task.FromResult<string?>("q" + (open.Count - 1)); } }

    public Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct)
    {
        lock (asked) return open[int.Parse(question[1..], System.Globalization.CultureInfo.InvariantCulture)].Task.WaitAsync(ct);
    }

    public Task TakeAsync(string line, string question, CancellationToken ct)
    {
        lock (asked) took.Add(question);
        return Task.CompletedTask;
    }

    /// <summary>The supervisor (or the actor named, the owner at the question's exit) answers the last question asked.</summary>
    public void Answer(Outcome outcome, string words, string? by = null)
    {
        lock (asked) open.LastOrDefault()?.TrySetResult(new HolderAnswer(outcome, words, by));
    }
}

/// <summary>A scratch repository `r` on `main`, the real copies, delivery and work over it, the stub agent behind an account, and lines.</summary>
sealed class World : IDisposable
{
    public static readonly RepoId Id = new("r");
    public static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;
    public const string Trailer = "Co-Authored-By: Test Maker <maker@example.invalid>";

    public readonly Scratch Scratch = new();
    readonly Scratch otherScratch = new();
    /// <summary>What the lines unit logged, and a count of it.</summary>
    public readonly List<string> Logged = [];
    public readonly SemaphoreSlim LoggedSignal = new(0);
    Repo? other;
    /// <summary>Where a repository sits: `other` has a repository of its own, every other name is the one `r`.</summary>
    string Locate(string name) => name == "other" ? (other ??= Repo.Seeded(otherScratch, null, null)).Folder : Repo.Folder;
    public readonly FakeClock Clock = new();
    public readonly Repo Repo;
    public readonly RecordingSupervision Supervision = new();
    public Accounts Accounts { get; private set; }
    int hosts;
    public readonly AccountId A;
    public readonly AccountId? B;
    public readonly string StubHome;
    public Slots Copies = null!;
    public WatchedDelivery Delivery = null!;
    public FlakyWork Work = null!;
    public AgentFleet Fleet = null!;
    public SpyAgents Spy = null!;
    public IActors Actors = null!;
    public readonly FlakyAgents Flaky;
    public Lines Lines = null!;
    /// <summary>The account the owner picked for every line, if any.</summary>
    public AccountId? Pick { get; set; }
    /// <summary>What the builder role is cast to, wherever a repository sits; none: what the work unit's casting says.</summary>
    public Seat? BuilderCast { get; set; }
    /// <summary>An account of the quiet stub, the second stub agent, signed in.</summary>
    public AccountId SignInQuiet()
    {
        var account = Accounts.Add(TestAgents.StubQuiet, "q", Scratch.Sub("quiet-home"));
        return Fleet.SignInAsync(account, Bound).Result == true ? account : throw new InvalidOperationException("the quiet stub would not sign in");
    }
    readonly int max;
    CancellationTokenSource holders = null!;

    /// <summary>A repository with the declaration and files given (committed before the base); a second account of the stub when asked.</summary>
    public World(int max = 2, string? declaration = null, (string, string)[]? files = null, bool second = false)
    {
        this.max = max;
        Flaky = new FlakyAgents(() => Spy);
        Repo = Repo.Seeded(Scratch, declaration, files);
        Accounts = new Accounts(new FileStore(Scratch.Sub("accounts")), Clock, TestAgents.All);
        StubHome = Scratch.Sub("stub-home");
        A = Accounts.Add(TestAgents.Stub, "a", StubHome);
        if (second) B = Accounts.Add(TestAgents.Stub, "b", Scratch.Sub("stub-home-b"));
        Open();
        foreach (var account in new[] { A, B }.OfType<AccountId>())
            if (Fleet.SignInAsync(account, Bound).Result != true) throw new InvalidOperationException("the stub would not sign in");
    }

    /// <summary>Every unit over the same folders: what the process starting again is.</summary>
    void Open()
    {
        Copies = new Slots(new CopiesOptions(repo => Locate(repo.Value), Scratch.Sub("root"), Scratch.Sub("copies-state")) { Max = max });
        var stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Agents.Stub" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        Fleet = new AgentFleet(Accounts, new HeldProcesses(Scratch.Sub("held")), Clock, new AgentFleetOptions
        {
            Toolchain = TestAgents.Pointing(Scratch.Sub("toolchain-home"), stub, "stub", "stub-quiet"),
            Zone = TimeZoneInfo.Utc,
            OpenTimeout = TimeSpan.FromSeconds(60),
        });
        Spy = new SpyAgents(Fleet);
        // The composition: Work answers Delivery's port (nobody holds a role here, and no policy makes a landing the owner's).
        var actors = new Actors(Path.Combine(Scratch.Sub("work"), "actors"), Clock);
        var work = new WorkUnit(new WorkOptions(Scratch.Sub("work"), new Bus(Path.Combine(Scratch.Sub("work"), "bus"), Clock, actors.Mint(ActorKind.Job, null, false, new ActorScope("bus"))), Clock, actors));
        Delivery = new WatchedDelivery(new DeliveryUnit(new DeliveryOptions(Copies, repo => Locate(repo.Value), Scratch.Sub("runs"),
            new Leases(new FileStore(Scratch.Sub("leases")), Clock), Clock) { Agents = Spy, Inquirer = new AgentInquirer(Spy), Answerers = new Daoris.Work.Answerers(work, clock: Clock) }));
        // Work's bus runs its timers, and its role holders are run by Agents' inquirer over the same fleet: the composition wires the port.
        holders = new CancellationTokenSource();
        _ = Task.WhenAll(work.Bus.RunAsync(holders.Token), new HolderRunner(work, new AgentInquirer(Spy), Clock, new HolderOptions(_ => Repo.Folder)).RunAsync(holders.Token)).ContinueWith(_ => { }, TaskScheduler.Default);
        Actors = work.Actors;
        Work = new FlakyWork(work);
        Lines = new Lines(new LinesOptions(Work, Delivery, Copies, Flaky, Scratch.Sub("lines-state"), TestAgents.Stub, work.Actors)
        {
            Clock = Clock, Supervision = Supervision, Trailer = Trailer, Bus = work.Bus, Turn = () => work.Turn,
            AccountName = id => Accounts.List().Single(a => a.Id == id).Name,
            Accounts = new FleetAccounts(Accounts, _ => Pick),
            Seats = new BuilderCastOver(() => BuilderCast, new Daoris.Work.Seats(work)),
            Known = name => name is "other" or "r",
            Log = text => { lock (Logged) Logged.Add(text); LoggedSignal.Release(); },
        });
    }

    /// <summary>The host crashes and starts again over the same folders: nothing is released, the part processes are killed where they stand,
    /// and the lines left behind write no more (their life is over), as a dead process writes nothing.</summary>
    public void Reopen()
    {
        Delivery.Dispose();
        Lines.Life.Cancel();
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
        Copies.Dispose();
        Open();
    }

    /// <summary>The run's facts as its log holds them.</summary>
    public IReadOnlyList<RunFact> RunFacts(RunId run) =>
        [.. new FactLog<RunFact>(Path.Combine(Scratch.Sub("runs"), "runs"), run.Value, Clock).Read().Select(e => e.Fact)];

    /// <summary>An ask, published as a quest.</summary>
    public async Task<QuestId> Quest(string title, string brief, string ask = "Add a file.")
    {
        var asked = await Work.AskAsync(ask, [new Requirement("a file is added", null)], Bound);
        return await Work.PublishAsync(asked, Id, title, brief, Bound);
    }

    public async Task<LineId> Start(string title, string brief) => await Lines.StartAsync(await Quest(title, brief), Id, Bound);

    public IReadOnlyList<LineFact> Facts(LineId line) => Lines.Facts(line);

    public RunId RunOf(LineId line) => new(Facts(line).OfType<Started>().Single().Run);

    public string Turns(LineId line)
    {
        // Opened for sharing: the stub may be replacing the count as a turn begins.
        using var stream = new FileStream(Path.Combine(StubHome, "conversations", Facts(line).OfType<PartOpened>().First().Conversation), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(stream).ReadToEnd();
    }

    /// <summary>Waits for what the line's facts will show; a wait that never ends fails the test instead of hanging it.</summary>
    public async Task Until(LineId line, Func<IReadOnlyList<LineFact>, bool> done, string what)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        while (!done(Facts(line)))
        {
            if (stop.IsCancellationRequested) throw new TimeoutException("never saw: " + what + "; the facts: " + string.Join(", ", Facts(line).Select(f => f is Waits w ? "Waits(" + w.Why + ")" : f is MoveFailed m ? "MoveFailed(" + m.Why + ")" : f is PartEnded e ? "PartEnded(" + e.How + ")" : f.GetType().Name)));
            await Task.Delay(25);
        }
    }

    /// <summary>Until the line's one timer on the bus is due at <paramref name="at"/>: what a "not before" asks, read where it is kept.</summary>
    public Task UntilDue(LineId line, DateTimeOffset at) =>
        Until(line, _ => Lines.Options.Bus!.Pending("line.due@1", line.Value) is [var due] && due == at, $"the line's timer due at {at:u}");

    /// <summary>The first row of a kind that satisfies the test, from the snapshot or a later change.</summary>
    public static async Task<Row> RowWhere(IRowSource source, Func<Row, bool> match)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        await foreach (var change in source.Watch(stop.Token))
            if (change is Upserted u && match(u.Row)) return u.Row;
        throw new InvalidOperationException("no row matched");
    }

    public IRowSource WorkRows(string kind) => Work.Rows.Single(r => r.Kind == kind);

    public void Dispose()
    {
        holders.Cancel();
        Lines.Dispose();
        Fleet.Dispose();
        Copies.Dispose();
        Scratch.Dispose();
        otherScratch.Dispose();
    }
}

/// <summary>The builder role cast to what a test sets; every other role as the casting under it says.</summary>
sealed class BuilderCastOver(Func<Seat?> builder, ISeats inner) : ISeats
{
    public string PlaceOf(RepoId repo) => inner.PlaceOf(repo);
    public Seat? Of(string role, RepoId repo) => role == CastRoles.Builder && builder() is { } row ? row : inner.Of(role, repo);
}
