using System.Diagnostics;
using Daoris.Agents;
using Daoris.Agents.Tests;
using Daoris.Copies;
using Xunit;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery.Tests;

/// <summary>A folder under the worktree's ignored `_fixtures/`, never OS temp.</summary>
sealed class Scratch : IDisposable
{
    public string Path { get; }

    public Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx"))) root = System.IO.Path.GetDirectoryName(root)!;
        Path = System.IO.Path.Combine(root, "_fixtures", "delivery-tests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
    }

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>A scratch repository driven by the plain git command line (the tests' fixture maker, not the unit's way).</summary>
sealed class Repo
{
    public string Folder { get; }

    static readonly Dictionary<string, Lazy<string>> templates = [];
    static readonly List<Scratch> templateScratches = [];

    Repo(string folder) => Folder = folder;

    /// <summary>A repository with the declaration and files given committed, then the base commit, made as a file copy of one built once per
    /// process for those contents: a case that starts git two dozen times to lay the same history spent most of its seconds there.</summary>
    public static Repo Seeded(Scratch scratch, string? declaration, (string, string)[]? files)
    {
        var key = declaration + "\0" + string.Join("\0", (files ?? []).Select(f => f.Item1 + "\0" + f.Item2));
        Lazy<string> template;
        lock (templates)
        {
            if (!templates.TryGetValue(key, out template!))
            {
                templates[key] = template = new Lazy<string>(() =>
                {
                    var made = new Scratch();
                    lock (templateScratches)
                    {
                        if (templateScratches.Count == 0) AppDomain.CurrentDomain.ProcessExit += (_, _) => { foreach (var s in templateScratches) s.Dispose(); };
                        templateScratches.Add(made);
                    }
                    var repo = new Repo(made);
                    if (declaration is not null) repo.Commit("daoris.json", declaration, "declare");
                    foreach (var (file, text) in files ?? []) repo.Commit(file, text, "add " + file);
                    repo.Commit("a.txt", "one\n", "base");
                    return repo.Folder;
                }, LazyThreadSafetyMode.ExecutionAndPublication);
            }
        }
        var folder = scratch.Sub("repo");
        var from = template.Value;
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var to = System.IO.Path.Combine(folder, System.IO.Path.GetRelativePath(from, file));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        return new Repo(folder);
    }

    public Repo(Scratch scratch)
    {
        Folder = scratch.Sub("repo");
        Directory.CreateDirectory(Folder);
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "t");
        Git("config", "user.email", "t@example.invalid");
        Git("config", "commit.gpgsign", "false");
        Git("config", "core.autocrlf", "false");
    }

    public string Commit(string file, string text, string message) => CommitIn(Folder, file, text, message);

    public static string CommitIn(string folder, string file, string text, string message)
    {
        File.WriteAllText(System.IO.Path.Combine(folder, file), text);
        GitIn(folder, "add", "-A");
        GitIn(folder, "commit", "-q", "-m", message);
        return GitIn(folder, "rev-parse", "HEAD").Trim();
    }

    public string Git(params string[] args) => GitIn(Folder, args);

    public static string GitIn(string folder, params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList())
            info.Environment.Remove(name);
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(30_000)) { process.Kill(true); throw new TimeoutException($"git {string.Join(' ', args)}"); }
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.Result}");
        return output;
    }
}

/// <summary>A scratch repository `r` on the line `main` (a base commit, and the declaration when given), the copies over it, and a delivery.</summary>
sealed class Rig : IDisposable
{
    public static readonly RepoId Id = new("r");
    public static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;

    public readonly Scratch Scratch = new();
    public readonly FakeClock Clock = new();
    public readonly Repo Repo;
    readonly Scratch refusing = new();
    /// <summary>Where a repository sits: `bad` is one whose declaration is in the old form, every other name is the one `r`.</summary>
    string? badFolder;
    string Locate(RepoId repo) => repo.Value == "bad" ? badFolder ??= Repo.Seeded(refusing, """{ "gates": [ { "name": "checks", "run": "node gate.mjs" } ] }""", null).Folder : Repo.Folder;
    public readonly Daoris.Copies.Copies Slots;
    public Delivery Delivery;
    public readonly Accounts Accounts;
    public readonly SpyAgents Spy;
    public readonly FakeReviews Reviews;
    public readonly Actors Actors;
    public readonly FakePermits Permits = new();
    /// <summary>The session that made the session's work, which a reader minted with its id would share.</summary>
    public readonly Actor Maker;
    /// <summary>What the unit mints its readers through: a test wraps it to make a reader that answers from the makers' session.</summary>
    public Func<IActors, IActors> WrapActors { get; set; } = actors => actors;
    readonly AgentFleet fleet;
    public readonly TestMachine Machine = new();
    readonly TimeSpan minute;
    /// <summary>The bus every check and review is a request on. Its waiter runs only where the rig was made with `bus`: otherwise no timer fires and a session is acted on when looked at.</summary>
    public readonly Bus Bus;
    readonly Actor self;
    /// <summary>The bus's own actor: what ends a request nobody ended by its deadline.</summary>
    public readonly Actor BusActor;
    readonly CancellationTokenSource running = new();

    public Rig(string? declaration = null, (string, string)[]? files = null, TimeSpan? minute = null, bool bus = false, string? reader = null)
    {
        if (reader is not null) Seats = new CastOnce("reader", new Seat("reader", "machine", reader, "any"));
        this.minute = minute ?? TimeSpan.FromMinutes(1);
        Repo = Repo.Seeded(Scratch, declaration, files);
        Scheduler = new Scheduler(Machine, Clock);
        Slots = new Daoris.Copies.Copies(new CopiesOptions(_ => Repo.Folder, Scratch.Sub("root"), Scratch.Sub("copies-state"), Clock) { Scheduler = Scheduler });
        Accounts = new Accounts(new FileStore(Scratch.Sub("accounts")), Clock, TestAgents.All);
        var stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Agents.Stub" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        fleet = new AgentFleet(Accounts, new HeldProcesses(Scratch.Sub("agent-records")), Clock, new AgentFleetOptions
        {
            Toolchain = TestAgents.Pointing(Scratch.Sub("toolchain-home"), stub, "stub", "stub-quiet"),
            Zone = TimeZoneInfo.Utc,
            OpenTimeout = TimeSpan.FromSeconds(60), ReadTimeout = TimeSpan.FromSeconds(60), QuietPoll = TimeSpan.FromMilliseconds(20), Scheduler = Scheduler,
        });
        Spy = new SpyAgents(fleet);
        Actors = new Actors(Scratch.Sub("actors"), Clock);
        BusActor = Actors.Mint(ActorKind.Job, null, new ActorScope("bus"));
        Bus = new Bus(Scratch.Sub("bus"), Clock, BusActor);
        self = Actors.Mint(ActorKind.Job, null, new ActorScope("delivery"));
        Maker = Actors.Mint(ActorKind.Agent, null, new ActorScope("builder", "work", Agent: "stub"));   // the session of the runs the tests build on branch `work`: a reader minted with its id would share it
        Reviews = new FakeReviews(Bus, self, Clock);
        if (bus) _ = Bus.RunAsync(running.Token).ContinueWith(_ => { }, TaskScheduler.Default);
        Delivery = Open();
    }

    /// <summary>Who the reader role is cast to; nobody by default.</summary>
    public ISeats Seats { get; set; } = new NobodySeats();

    /// <summary>What the delivery sees of the copies: a test wraps them to act between two of their calls.</summary>
    public Func<ICopies, ICopies> Wrap { get; set; } = copies => copies;

    /// <summary>The routes a declared landing goes through; none by default.</summary>
    public IRoutes? Routes { get; set; }

    /// <summary>The one scheduler of the rig's units: it lives as long as the rig, and a delivery opened again asks the same.</summary>
    public readonly Scheduler Scheduler;

    /// <summary>Until the scheduler holds <paramref name="count"/> for the key (the one holding it and those waiting); it tells of each change.</summary>
    public Task UntilQueued(string key, int count) => Until(() => Scheduler.Of(key).Count >= count);

    /// <summary>The first row the delivery shows that satisfies <paramref name="match"/>: a snapshot first, then each change.</summary>
    public async Task<Daoris.Kernel.Rows.Row> RowWhere(Func<Daoris.Kernel.Rows.Row, bool> match)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await foreach (var change in Delivery.Rows.Watch(stop.Token))
            if (change is Daoris.Kernel.Rows.Upserted { Row: var row } && match(row)) return row;
        throw new InvalidOperationException("no row matched");
    }

    async Task Until(Func<bool> done)
    {
        var changed = new SemaphoreSlim(0);   // never disposed: a change told as the wait ends must find it
        void Told() => changed.Release();
        Scheduler.Changed += Told;
        try { while (!done()) await changed.WaitAsync(Bound); }
        finally { Scheduler.Changed -= Told; }
    }

    /// <summary>A delivery over the same folders: what a restart is. With a bus, the one before hears no timer more, as a process that ended.</summary>
    public Delivery Open()
    {
        Delivery?.Dispose();
        return Delivery = new Delivery(new DeliveryOptions(Wrap(Slots), Locate, Scratch.Sub("state"), Scheduler, Clock)
        {
            Reviews = Reviews, Permits = Permits, Seats = Seats, Minute = minute, Inquirer = new AgentInquirer(Spy),
            Bus = Bus, Self = self, Actors = WrapActors(Actors), Routes = Routes,
        });
    }

    /// <summary>Until the session's one wake on the bus is due at <paramref name="at"/>: what a "not before" asks, read again as the bus tells of each timer set.</summary>
    public async Task UntilDue(SessionId session, DateTimeOffset at)
    {
        using var set = new SemaphoreSlim(0);
        using var told = Bus.Subscribe(new Subscriber("due-" + Guid.NewGuid().ToString("N")[..8], ["timer.set"], (p, _) =>
        {
            if (p.Subject == session.Value) set.Release();
            return Task.CompletedTask;
        }));
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        while (Bus.Pending("delivery.wake@1", session.Value) is not [var due] || due != at) await set.WaitAsync(stop.Token);
    }

    /// <summary>The timers set to wake the session that have neither fired nor been cancelled, as the bus's journal tells them.</summary>
    public int Pending(SessionId session)
    {
        var told = Bus.Journal().Where(p => p.Subject == session.Value).ToList();
        return told.Count(p => p.Kind == "timer.set@1") - told.Count(p => p.Kind is "delivery.wake@1" or "timer.cancelled@1");
    }

    public async Task<AccountId> SignIn(string name)
    {
        var id = Accounts.Add(new AgentId("stub"), Scratch.Sub("home-" + name));
        Assert.True(await fleet.SignInAsync(id, Bound));
        return id;
    }

    public string Home(string name) => Scratch.Sub("home-" + name);

    public string LandingFolder(SessionId session) => Path.Combine(Scratch.Sub("state"), "landings", session.Value);

    public FactLog<LandingFact> Log(SessionId session) => new(Path.Combine(Scratch.Sub("state"), "landings"), session.Value, Clock);

    public List<LandingFact> All(SessionId session) => [.. Log(session).Read().Select(e => e.Fact)];

    /// <summary>The requests the session's facts name, in the order it opened them, as the bus holds them: the check or review, its answerer and its end.</summary>
    public List<(Requested Fact, RequestState State)> Requests(SessionId session, string? requirement = null) =>
        [.. All(session).OfType<Requested>().Where(r => requirement is null || r.Requirement == requirement).Select(r => (r, Bus.Request(r.Request)!))];

    /// <summary>The checks asked of a requirement (a review is counted apart).</summary>
    public List<(Requested Fact, RequestState State)> Checks(SessionId session, string requirement) => [.. Requests(session, requirement).Where(r => r.State.Asked.Kind == "check")];

    /// <summary>Until the session's facts hold <paramref name="count"/> that match, read from its own log as it grows: no look is asked for and nothing sleeps.</summary>
    public async Task UntilFact(SessionId session, Func<LandingFact, bool> match, int count = 1)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var seen = 0;
        await foreach (var fact in Delivery.Watch(session, stop.Token)) if (match(fact) && ++seen == count) return;
    }

    public string CopyPath(string branch)
    {
        var lines = Repo.Git("worktree", "list", "--porcelain").Split('\n');
        var at = Array.FindIndex(lines, l => l.Trim() == $"branch refs/heads/{branch}");
        return lines[..at].Last(l => l.StartsWith("worktree ", StringComparison.Ordinal))[9..].Trim();
    }

    /// <summary>Starts a session on a branch and commits one file in its copy, as the builder would; returns the commit.</summary>
    public async Task<(SessionId Run, string Commit)> Build(string branch, string file, string text)
    {
        var session = new SessionId(branch);
        await Take(session);
        return (session, Commit(branch, file, text));
    }

    /// <summary>The copies the sessions of a test hold, by branch: a session takes and returns its own (the first commit it lands is Delivery's only part).</summary>
    public readonly Dictionary<string, CopyLease> Held = [];

    public async Task<CopyLease> Take(SessionId session) =>
        Held[session.Value] = await Slots.TakeAsync(new CopyRequest(Id, session.Value, Delivery.LineOf(Id), session.Value), Bound);

    /// <summary>Until the session has ended (landed or stopped) and its act is over: what withdraws the requests it still had asked is done.</summary>
    public async Task UntilEnded(SessionId session)
    {
        await UntilFact(session, f => f is Landed or Stopped);
        await Delivery.LookAsync(Bound);
    }

    /// <summary>One more commit in the copy that holds the branch.</summary>
    public string Commit(string branch, string file, string text) => Repo.CommitIn(CopyPath(branch), file, text, "work on " + branch);

    public async Task<List<LandingFact>> Facts(SessionId session, int count)
    {
        var facts = new List<LandingFact>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var fact in Delivery.Watch(session, stop.Token))
            if (facts.Add2(fact).Count == count) break;
        return facts;
    }

    /// <summary>The first rows of the stream: the snapshot, whose size the caller knows.</summary>
    public async Task<List<Row>> Rows(int count)
    {
        var rows = new List<Row>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var change in Delivery.Rows.Watch(stop.Token))
            if (change is Upserted u && rows.Add2(u.Row).Count == count) break;
        return rows;
    }

    /// <summary>The rows of the stream, each as last sent, until they satisfy <paramref name="done"/>: what a gate's process leaves (its output) stands only once it ended, however long the load makes that.</summary>
    public async Task<List<Row>> RowsUntil(Func<IReadOnlyList<Row>, bool> done)
    {
        var rows = new Dictionary<string, Row>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await foreach (var change in Delivery.Rows.Watch(stop.Token))
        {
            if (change is Upserted u) rows[u.Row.Id] = u.Row;
            else if (change is Removed gone) rows.Remove(gone.Id);
            if (done([.. rows.Values])) break;
        }
        return [.. rows.Values];
    }

    public void Dispose()
    {
        running.Cancel();
        Delivery.Dispose();
        fleet.Dispose();
        Slots.Dispose();
        Scratch.Dispose();
        refusing.Dispose();
    }
}

/// <summary>The copies, with something done right after each merge result is read: the line moving under a landing.</summary>
sealed class MovingCopies(ICopies inner, Action afterMergeResult) : ICopies
{
    /// <summary>Failures the next takes throw, one each; Failures counts those thrown.</summary>
    public readonly Queue<Exception> TakeFails = new();
    public readonly SemaphoreSlim Failures = new(0);
    /// <summary>While set and not complete, a take waits for it: a copy no free slot is there for.</summary>
    public Task? Hold { get; set; }
    public async Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct)
    {
        lock (TakeFails) if (TakeFails.TryDequeue(out var fail)) { Failures.Release(); throw fail; }
        if (Hold is { } hold) { await hold; return await inner.TakeAsync(request, CancellationToken.None); }   // past the hold the take is inside Copies' make, which no cancel stops
        return await inner.TakeAsync(request, ct);
    }
    /// <summary>Makes the next read of a copy's head fail once: a fault between a start's take and its first fact.</summary>
    public bool FailNextHead;
    IOException Fail() { FailNextHead = false; return new IOException("the head could not be read once"); }
    public Task<string> HeadOfAsync(CopyLease copy, CancellationToken ct) =>
        FailNextHead ? Task.FromException<string>(Fail()) : inner.HeadOfAsync(copy, ct);
    public Task ReturnAsync(CopyLease copy, CancellationToken ct) => inner.ReturnAsync(copy, ct);
    public Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null) => inner.IsOnAsync(repo, candidate, line, ct, generated);
    public async Task<MergeResult> MergeResultAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null)
    {
        var result = await inner.MergeResultAsync(repo, candidate, line, ct, generated);
        afterMergeResult();
        return result;
    }
    public Task<string> MergeToLineAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null, string? onTip = null) => inner.MergeToLineAsync(repo, candidate, line, ct, generated, onTip);
    public Task PushAsync(RepoId repo, string line, CancellationToken ct) => inner.PushAsync(repo, line, ct);
    public Task FetchLineAsync(RepoId repo, string line, CancellationToken ct) => inner.FetchLineAsync(repo, line, ct);
    public Task<string> RemoteAsync(RepoId repo, CancellationToken ct) => inner.RemoteAsync(repo, ct);
    public Task<LandedWork> WorkOfAsync(RepoId repo, string commit, string from, CancellationToken ct) => inner.WorkOfAsync(repo, commit, from, ct);
    public Task<IReadOnlyList<string>> TidyAsync(RepoId repo, string line, IReadOnlyList<string> branches, IReadOnlyList<string> spare, CancellationToken ct) => inner.TidyAsync(repo, line, branches, spare, ct);
    public Task<string> StatusAsync(CopyLease copy, CancellationToken ct) => inner.StatusAsync(copy, ct);
    public Task<string> DiffAsync(CopyLease copy, bool staged, IReadOnlyList<string> paths, CancellationToken ct) => inner.DiffAsync(copy, staged, paths, ct);
    public Task<string> LogAsync(CopyLease copy, int count, IReadOnlyList<string> paths, CancellationToken ct) => inner.LogAsync(copy, count, paths, ct);
    public Task<string> CommitAsync(CopyLease copy, string message, CancellationToken ct) => inner.CommitAsync(copy, message, ct);
    public Task<Ran> ScriptAsync(CopyLease copy, string path, TimeSpan timeout, CancellationToken ct) => inner.ScriptAsync(copy, path, timeout, ct);
    public Daoris.Kernel.Rows.IRowSource Rows => inner.Rows;
}

/// <summary>The real fleet over the stub, noting each start so a test can see what the reader was given.</summary>
sealed class SpyAgents(IAgents inner) : IAgents
{
    public List<StartRequest> Started { get; } = [];
    public IReadOnlyList<AgentInfo> Known => inner.Known;
    public Task<Run> StartAsync(StartRequest request, CancellationToken ct) { Started.Add(request); return inner.StartAsync(request, ct); }
    public Ticket Admit(StartRequest request, Seating seat) => inner.Admit(request, seat);
    public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct) => inner.ReadUsageAsync(account, ct);
    public Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null) => inner.SignInAsync(account, ct, phase, asked);
}

/// <summary>The actors, but every agent minted is a session of the maker's own: a reader that is not its own session.</summary>
sealed class SameSession(IActors inner, Actor maker) : IActors
{
    public string Epoch => inner.Epoch;
    public Actor Root => inner.Root;
    public Actor Mint(ActorKind kind, Actor? startedBy, ActorScope scope) =>
        inner.Mint(kind, startedBy, scope) is var minted && kind == ActorKind.Agent ? minted with { Session = maker.Session } : minted;
    public void End(Actor actor, string why) => inner.End(actor, why);
    public Actor? Get(string id) => inner.Get(id);
    public Words Describe(string? id) => inner.Describe(id);
}

/// <summary>A seat of one role to one agent with a model and effort, wherever a repository sits.</summary>
/// <summary>The permits a rig gives: root holds every act, an actor named in <see cref="Closers"/> holds `close`, no other holds any.</summary>
sealed class FakePermits : IPermits
{
    public HashSet<string> Closers { get; } = [];
    public bool Holds(Actor by, string act, string place = "machine") => IsRoot(by) || act == Acts.Close && Closers.Contains(by.Id);
    static bool IsRoot(Actor by) => by.Kind == ActorKind.Root;
}

sealed class CastOnce(string role, Seat row) : ISeats
{
    public string PlaceOf(RepoId repo) => "machine";
    public Seat? Of(string asked, RepoId repo) => asked == role ? row : null;
}

/// <summary>What the work unit's holder or root said to a review: yes is a pass, no a red or a refusal.</summary>
sealed record Said(Outcome Outcome, string? Findings);

/// <summary>The work unit's part, scripted: what the role's holder answers at once (null: only when the test gives it, as a role nobody holds waits
/// vacant), and whether root is asked. A review is one bus request, as Work opens it (kind `review`, its subject the question), about one candidate
/// as Work's questions are; its answer is the request's end. Asked again about the same candidate it is the same request.</summary>
sealed class FakeReviews(Bus bus, Actor self, IClock clock) : IReviews
{
    readonly Dictionary<string, string> requests = [];   // each question's request, by its subject: the candidate and what it is asked for, as Work keys them
    readonly Dictionary<string, string> last = [];   // each role's question asked last

    public Said? Answer { get; set; }
    public Dictionary<string, Said?> Roles { get; } = [];   // what a role answers at once where it is not the default
    public bool Root { get; set; }
    public string? Role { get; set; }   // the role a review rule on a landing names; root's, when set, comes first
    public List<string> Asked { get; } = [];
    public List<(string Why, string IfYes, string IfNo, string? Kind)> Words { get; } = [];
    public IReadOnlyList<string>? RootPaths { get; private set; }

    /// <summary>The subject of the question asked of a role about a candidate: what it is asked for (a requirement, or the landing's decision) is part of it.</summary>
    public static string Id(string role, string commit, string? what = null) => $"q-{role}-{commit[..Math.Min(8, commit.Length)]}" + (what is null || what == role ? "" : "-" + what);

    public Task<string> AskAsync(SessionId session, RepoId repo, string commit, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "", string? kind = null, IReadOnlyList<string>? paths = null, string? requirement = null)
    {
        Asked.Add(role);
        Words.Add((why, ifYes, ifNo, kind));
        var id = Id(role, commit, kind == IReviews.Land ? "land" : requirement);
        string request;
        lock (requests)
        {
            last[role] = id;
            if (!requests.TryGetValue(id, out request!)) requests[id] = request = bus.Open(new Request(role, clock.Now + TimeSpan.FromDays(30), id, "review"), self);
        }
        var answer = Roles.TryGetValue(role, out var held) ? held : Answer;
        if (answer is not null) End(request, answer);
        return Task.FromResult(request);
    }

    void End(string request, Said said) => bus.End(request, said.Outcome, said.Findings ?? "", self);

    /// <summary>The answer of a role, given now, to its question about the candidate named, else to the one it was asked last.</summary>
    public void Give(string role, Said answer, string? commit = null, string? requirement = null)
    {
        string request;
        lock (requests) request = requests[commit is null ? last[role] : Id(role, commit, requirement)];
        End(request, answer);
    }

    /// <summary>The bus request of the question asked of a role about a candidate.</summary>
    public RequestState RequestOf(string role, string commit, string? what = null) { lock (requests) return bus.Request(requests[Id(role, commit, what)])!; }

    public int Recorded { get; private set; }

    /// <summary>What the policy says from the second look on, once a decision was asked for.</summary>
    public string? Then { get; set; }

    bool flipped;

    public string? Resolver(RepoId repo, string line, IReadOnlyList<string> paths, string? once = null)
    {
        RootPaths = paths;
        if (once is not null) Recorded++;
        var now = Root ? "root" : Role;
        if (once is not null && Then is not null && !flipped) { flipped = true; (Root, Role) = (false, Then); }   // a rule changed after the first decision
        return now;
    }
}

/// <summary>Requests as a pure fold of a session's facts reads them, without a bus: what a table of facts needs.</summary>
sealed class Requests
{
    readonly Dictionary<string, RequestState> all = [];

    public RequestState? Of(string id) => all.GetValueOrDefault(id);

    /// <summary>A request opened: a check bound to the key it judged, or a review (its subject a question's).</summary>
    public Requested Ask(string requirement, string commit, string kind = "check", string? key = null, string? answerer = null, DateTimeOffset? deadline = null)
    {
        var id = "rq-" + all.Count;
        var subject = kind == "check" ? $"r/{requirement}@{key}" : "n-" + id;
        all[id] = new RequestState(id, new Request(answerer ?? (kind == "check" ? "check:" + requirement : requirement), deadline ?? DateTimeOffset.MaxValue, subject, kind), null);
        return new Requested(requirement, id, commit);
    }

    public Requested End(Requested asked, Outcome outcome, DateTimeOffset at, string words = "", string by = "delivery", string? tier = null, string? evidence = null)
    {
        all[asked.Request] = all[asked.Request] with { End = new Reply(outcome, words, by, tier, at, evidence) };
        return asked;
    }
}

/// <summary>The process id a gate wrote in its copy, read only once the writer has let go and it parses: null until then. A read while the gate still
/// holds the file open is not a failure but a not-yet (the file is opened sharing every access).</summary>
static class GatePid
{
    public static int? Read(string? path)
    {
        if (path is null || !File.Exists(path)) return null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return int.TryParse(reader.ReadToEnd().Trim(), out var id) ? id : null;
        }
        catch (IOException) { return null; }
    }
}

static class ListExtensions
{
    public static List<T> Add2<T>(this List<T> list, T item) { list.Add(item); return list; }
}
