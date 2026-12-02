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
    public readonly Daoris.Copies.Copies Slots;
    public Delivery Delivery;
    public readonly Accounts Accounts;
    public readonly SpyAgents Spy;
    public readonly FakeAnswerers Answerers = new();
    public string? BuilderFamily = "stub";
    public Func<AgentId, IReadOnlyList<AccountId>> AccountsOf = _ => [];
    readonly AgentFleet fleet;
    readonly int heavy;
    readonly TimeSpan minute;
    /// <summary>The bus whose timers wake the runs, its waiter running, where the rig was made with one; none otherwise (a run is acted on when looked at).</summary>
    public readonly Bus? Bus;
    readonly Actor? self;
    readonly CancellationTokenSource running = new();

    public Rig(string? declaration = null, int max = 3, (string, string)[]? files = null, int heavy = 2, TimeSpan? minute = null, bool bus = false)
    {
        this.heavy = heavy;
        this.minute = minute ?? TimeSpan.FromMinutes(1);
        Repo = Repo.Seeded(Scratch, declaration, files);
        Slots = new Daoris.Copies.Copies(new CopiesOptions(_ => Repo.Folder, Scratch.Sub("root"), Scratch.Sub("copies-state")) { Max = max });
        Accounts = new Accounts(new FileStore(Scratch.Sub("accounts")), Clock, TestAgents.All);
        var stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Agents.Stub" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        fleet = new AgentFleet(Accounts, new HeldProcesses(Scratch.Sub("agent-records"), Clock), Clock, new AgentFleetOptions
        {
            Toolchain = TestAgents.Pointing(Scratch.Sub("toolchain-home"), stub, "stub", "stub-quiet"),
            Zone = TimeZoneInfo.Utc,
            OpenTimeout = TimeSpan.FromSeconds(60), ReadTimeout = TimeSpan.FromSeconds(60), QuietPoll = TimeSpan.FromMilliseconds(20),
        });
        Spy = new SpyAgents(fleet);
        if (bus)
        {
            var actors = new Actors(Scratch.Sub("actors"), Clock);
            Bus = new Bus(Scratch.Sub("bus"), Clock, actors.Mint(ActorKind.Job, null, false, new ActorScope("bus")));
            self = actors.Mint(ActorKind.Job, null, false, new ActorScope("delivery"));
            _ = Bus.RunAsync(running.Token).ContinueWith(_ => { }, TaskScheduler.Default);
        }
        Delivery = Open();
    }

    /// <summary>Who the reader role is cast to; nobody by default.</summary>
    public ICasting Casting { get; set; } = new NobodyCasts();

    /// <summary>What the delivery sees of the copies: a test wraps them to act between two of their calls.</summary>
    public Func<ICopies, ICopies> Wrap { get; set; } = copies => copies;

    /// <summary>The routes a declared landing goes through; none by default.</summary>
    public IRoutes? Routes { get; set; }

    public Leases Leases => new(new FileStore(Scratch.Sub("leases")), Clock);

    /// <summary>A delivery over the same folders: what a restart is. With a bus, the one before hears no timer more, as a process that ended.</summary>
    public Delivery Open()
    {
        if (Bus is not null) Delivery?.Dispose();
        Answerers.Facts = id => All(new RunId(id));
        return Delivery = new Delivery(new DeliveryOptions(Wrap(Slots), _ => Repo.Folder, Scratch.Sub("state"), Leases, Clock)
        {
            Agents = Spy, Answerers = Answerers, Casting = Casting, HeavyPlaces = heavy, Minute = minute, BuilderFamily = _ => BuilderFamily, AccountsOf = agent => AccountsOf(agent),
            Bus = Bus, Self = self, Routes = Routes,
        });
    }

    /// <summary>Until the run's one wake on the bus is due at <paramref name="at"/>: what a "not before" asks, read again as the bus tells of each timer set.</summary>
    public async Task UntilDue(RunId run, DateTimeOffset at)
    {
        using var set = new SemaphoreSlim(0);
        using var told = Bus!.Subscribe(new Subscriber("due-" + Guid.NewGuid().ToString("N")[..8], ["timer.set"], (p, _) =>
        {
            if (p.Subject == run.Value) set.Release();
            return Task.CompletedTask;
        }));
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        while (Bus.Pending("delivery.wake@1", run.Value) is not [var due] || due != at) await set.WaitAsync(stop.Token);
    }

    /// <summary>The timers set to wake the run that have neither fired nor been cancelled, as the bus's journal tells them.</summary>
    public int Pending(RunId run)
    {
        var told = Bus!.Journal().Where(p => p.Subject == run.Value).ToList();
        return told.Count(p => p.Kind == "timer.set@1") - told.Count(p => p.Kind is "delivery.wake@1" or "timer.cancelled@1");
    }

    public async Task<AccountId> SignIn(string name)
    {
        var id = Accounts.Add(new AgentId("stub"), name, Scratch.Sub("home-" + name));
        Assert.True(await fleet.SignInAsync(id, Bound));
        return id;
    }

    public string Home(string name) => Scratch.Sub("home-" + name);

    public string RunFolder(RunId run) => Path.Combine(Scratch.Sub("state"), "runs", run.Value);

    public FactLog<RunFact> Log(RunId run) => new(Path.Combine(Scratch.Sub("state"), "runs"), run.Value, Clock);

    public List<RunFact> All(RunId run) => [.. Log(run).Read().Select(e => e.Fact)];

    /// <summary>Until the run's facts hold <paramref name="count"/> that match, read from its own log as it grows: no look is asked for and nothing sleeps.</summary>
    public async Task UntilFact(RunId run, Func<RunFact, bool> match, int count = 1)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var seen = 0;
        await foreach (var fact in Delivery.Watch(run, stop.Token)) if (match(fact) && ++seen == count) return;
    }

    public string CopyPath(string branch)
    {
        var lines = Repo.Git("worktree", "list", "--porcelain").Split('\n');
        var at = Array.FindIndex(lines, l => l.Trim() == $"branch refs/heads/{branch}");
        return lines[..at].Last(l => l.StartsWith("worktree ", StringComparison.Ordinal))[9..].Trim();
    }

    /// <summary>Starts a run on a branch and commits one file in its copy, as the builder would; returns the commit.</summary>
    public async Task<(RunId Run, string Commit)> Build(string branch, string file, string text)
    {
        var run = await Delivery.StartAsync(Id, "quest " + branch, branch, Bound);
        return (run, Commit(branch, file, text));
    }

    /// <summary>One more commit in the copy that holds the branch.</summary>
    public string Commit(string branch, string file, string text) => Repo.CommitIn(CopyPath(branch), file, text, "work on " + branch);

    public async Task<List<RunFact>> Facts(RunId run, int count)
    {
        var facts = new List<RunFact>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var fact in Delivery.Watch(run, stop.Token))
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

    public void Dispose()
    {
        running.Cancel();
        if (Bus is not null) Delivery.Dispose();
        fleet.Dispose();
        Slots.Dispose();
        Scratch.Dispose();
    }
}

/// <summary>The copies, with something done right after each merge result is read: the line moving under a landing.</summary>
sealed class MovingCopies(ICopies inner, Action afterMergeResult) : ICopies
{
    public Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct) => inner.TakeAsync(request, ct);
    public Task<SaveId> SaveAsync(CopyLease copy, CancellationToken ct) => inner.SaveAsync(copy, ct);
    public Task<string> HeadOfAsync(CopyLease copy, CancellationToken ct) => inner.HeadOfAsync(copy, ct);
    public Task ReturnAsync(CopyLease copy, CancellationToken ct) => inner.ReturnAsync(copy, ct);
    public Task<CopyLease> RestoreAsync(SaveId save, string holder, CancellationToken ct) => inner.RestoreAsync(save, holder, ct);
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
    public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct) => inner.ReadUsageAsync(account, ct);
    public Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null) => inner.SignInAsync(account, ct, phase);
    public Task<InquiryAnswer> InquireAsync(Inquiry inquiry, CancellationToken ct) => Inquiries.AskAsync(this, inquiry, ct);   // through this wrapper's own start
}

/// <summary>A cast of one role to one agent with a model and effort, wherever a repository sits.</summary>
sealed class CastOnce(string role, Casted row) : ICasting
{
    public string PlaceOf(RepoId repo) => "machine";
    public Casted? Of(string asked, RepoId repo) => asked == role ? row : null;
}

/// <summary>The work unit's part, scripted: what the role's holder answers at once (null: only when the test gives it, as a role nobody holds
/// waits vacant), and whether the owner is asked. A question is about one candidate, as Work's are. Taken holds each receipt with the run's facts as they stood when
/// it was written; one taken before its answer is withdrawn, which a wait on it reads as refused.</summary>
sealed class FakeAnswerers : IAnswerers
{
    readonly Dictionary<string, TaskCompletionSource<HolderAnswer>> open = [];
    readonly Dictionary<string, string> last = [];   // each role's question asked last

    public HolderAnswer? Answer { get; set; }
    /// <summary>What a role answers at once where it is not the default.</summary>
    public Dictionary<string, HolderAnswer?> Roles { get; } = [];
    public bool Owner { get; set; }
    public List<string> Asked { get; } = [];
    public List<(string Why, string IfYes, string IfNo, string? Kind)> Words { get; } = [];
    public IReadOnlyList<string>? OwnerPaths { get; private set; }
    public Func<string, IReadOnlyList<RunFact>> Facts { get; set; } = _ => [];
    public List<(string Question, IReadOnlyList<RunFact> Facts)> Taken { get; } = [];

    /// <summary>The id of the question asked of a role about a candidate.</summary>
    public static string Id(string role, string commit) => $"q-{role}-{commit[..Math.Min(8, commit.Length)]}";

    /// <summary>The question, the same one until its receipt is written.</summary>
    TaskCompletionSource<HolderAnswer> Question(string id)
    {
        lock (open) return open.TryGetValue(id, out var q) ? q : open[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public Task<string?> AskAsync(RunId run, RepoId repo, string commit, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "", string? kind = null)
    {
        Asked.Add(role);
        Words.Add((why, ifYes, ifNo, kind));
        var answer = Roles.TryGetValue(role, out var held) ? held : Answer;
        var id = Id(role, commit);
        lock (open) last[role] = id;
        if (answer is not null) Question(id).TrySetResult(answer);
        return Task.FromResult<string?>(id);
    }

    public Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct) => Question(question).Task.WaitAsync(ct);

    public Task TakeAsync(RunId run, string question, CancellationToken ct)
    {
        lock (open)
        {
            if (open.Remove(question, out var q)) q.TrySetResult(new HolderAnswer(Outcome.Refused, "withdrawn by its asker"));
            Taken.Add((question, Facts(run.Value)));
        }
        return Task.CompletedTask;
    }

    /// <summary>The answer of a role, given now, to its question about the candidate named, else to the one it was asked last.</summary>
    public void Give(string role, HolderAnswer answer, string? commit = null)
    {
        string id;
        lock (open) id = commit is null ? last[role] : Id(role, commit);
        Question(id).TrySetResult(answer);
    }

    /// <summary>Where set, the landing is judged by it (a real policy) rather than by <see cref="Owner"/>.</summary>
    public IAnswerers? Judge { get; set; }

    public bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths)
    {
        OwnerPaths = paths;
        return Judge?.NeedsOwner(repo, line, paths) ?? Owner;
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
