using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>The one caller of git: the slots (one keeper per repository) and the proof. Local acts run through the library in-process.</summary>
public sealed class Copies : ICopies, ISnapshots, IDisposable
{
    readonly CopiesOptions options;
    readonly TimeProvider clock;
    readonly Scheduler scheduler;
    readonly object sync = new();
    readonly Dictionary<string, Keeper> keepers = [];
    readonly CopyRows rows;
    readonly Lazy<GitRunner> runner;
    readonly Lazy<HeldProcesses> scripts;
    /// <summary>The Node a builder's script runs under, resolved once: the toolchain keeps no Node of its own, so PATH's first, as the agents' programs find it.</summary>
    readonly Lazy<string> node = new(() => ProgramResolution.Resolve("node", [], Environment.GetEnvironmentVariable("PATH"), AppContext.BaseDirectory).File);

    /// <summary>Repositories this machine kept slots or a log for before are known at once; each is reconciled at its first use.</summary>
    public Copies(CopiesOptions options)
    {
        this.options = options;
        clock = options.Clock ?? TimeProvider.System;
        scheduler = options.Scheduler;
        runner = new Lazy<GitRunner>(() => new GitRunner(new HeldProcesses(Path.Combine(options.State, ".network", "held")), scheduler, TimeSpan.FromMinutes(2)));
        scripts = new Lazy<HeldProcesses>(() => new HeldProcesses(Path.Combine(options.State, ".scripts", "held")));
        rows = new CopyRows(StartAllAsync, Keepers, clock, options.OpenFolder);
        foreach (var folder in new[] { options.Root, options.State }.Where(Directory.Exists).SelectMany(Directory.GetDirectories))
            if (Valid(Path.GetFileName(folder))) For(new RepoId(Path.GetFileName(folder)));
    }

    public IRowSource Rows => rows;

    public Task<string?> TipAsync(RepoId repo, string line, CancellationToken ct) => Task.Run(() => SlotGit.Guard(() => Snapshots.Tip(Located(repo), line)), ct);

    public Task<IReadOnlyList<SnapshotFile>> FilesAsync(RepoId repo, string commit, CancellationToken ct) => Task.Run(() => SlotGit.Guard(() => Snapshots.Files(Located(repo), commit)), ct);

    public Task<string> TextAsync(RepoId repo, string blob, CancellationToken ct) => Task.Run(() => SlotGit.Guard(() => Snapshots.Text(Located(repo), blob)), ct);

    /// <summary>Lets go of every repository's keeper lock, as the end of the process would.</summary>
    public void Dispose()
    {
        foreach (var keeper in Keepers()) keeper.Dispose();
    }

    public Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null) =>
        Task.Run(() => LandingProof.Read(options.Locate(repo), candidate, line, generated ?? PathGlobs.None, clock.GetUtcNow()), ct);

    public Task<MergeResult> MergeResultAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null) =>
        Task.Run(() => LineMerge.Result(Located(repo), candidate, line, generated ?? PathGlobs.None, clock.GetUtcNow()), ct);

    public Task<string> MergeToLineAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null, string? onTip = null) =>
        Task.Run(() => LineMerge.Merge(Located(repo), candidate, line, generated ?? PathGlobs.None, clock.GetUtcNow(), onTip), ct);

    /// <summary>The network git, which the unit starts only here and in FetchLineAsync: the refspec names the branch in full, so a line is never read as an option.</summary>
    public Task PushAsync(RepoId repo, string line, CancellationToken ct) => NetworkAsync(repo, line, ["push", "origin", $"refs/heads/{line}:refs/heads/{line}"], ct);

    public async Task FetchLineAsync(RepoId repo, string line, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(await Task.Run(() => PushUrl(repo), ct))) return;   // no origin: nothing to fetch
        await NetworkAsync(repo, line, ["fetch", "--no-tags", "origin", $"+refs/heads/{line}:refs/remotes/origin/{line}"], ct);
        await Task.Run(() => LineMerge.FastForward(Located(repo), line, $"refs/remotes/origin/{line}"), ct);
    }

    async Task NetworkAsync(RepoId repo, string line, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var folder = Located(repo);
        if (line.Length == 0 || line.StartsWith('-')) throw CopyWords.Refuse($"'{line}' is not a branch name", CopyWords.RefusedRef, ("name", line));
        GitResult result;
        try { result = await runner.Value.RunAsync(folder, arguments, ct); }
        catch (FileNotFoundException e) { throw CopyWords.Refuse(e.Message, CopyWords.RefusedGit); }
        if (result.ExitCode != 0) throw CopyWords.Refuse($"git {arguments[0]} failed: {(result.TimedOut ? "timed out" : result.Error.Trim())}", CopyWords.RefusedGit);
    }

    public Task<string> RemoteAsync(RepoId repo, CancellationToken ct) => Task.Run(() =>
    {
        var url = PushUrl(repo);
        if (string.IsNullOrEmpty(url)) throw CopyWords.Refuse($"{repo.Value} has no push remote ('origin') to name to its route", CopyWords.RefusedGit);
        var address = Address(url) ?? throw CopyWords.Refuse($"the push remote of {repo.Value} is a path on this machine, which no plugin is told", CopyWords.RefusedGit);
        return address.Contains('@') ? throw CopyWords.Refuse($"the push remote of {repo.Value} keeps an '@' once its user-info is cut, which no plugin is told", CopyWords.RefusedGit) : address;
    }, ct);

    string? PushUrl(RepoId repo)
    {
        try
        {
            using var git = new LibGit2Sharp.Repository(Located(repo));
            return git.Network.Remotes["origin"]?.PushUrl;
        }
        catch (LibGit2Sharp.LibGit2SharpException e) { throw CopyWords.Refuse($"the push remote of {repo.Value} cannot be read: {e.Message}",CopyWords.RefusedGit); }
    }

    /// <summary>A remote's address with its user-info, query and fragment left out (`https://user:token@host/x?t=1` is `https://host/x`, `git@host:x` is
    /// `host:x`): the host part runs to the first `/`, since a password may hold a `#` or a `?`. Null where it names a path on this machine (`file://`, a
    /// drive, a folder) rather than a host. An `@` left in what it returns is user-info it could not tell apart, which the caller refuses.</summary>
    static string? Address(string url)
    {
        var scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0)
        {
            if (url[..scheme].Equals("file", StringComparison.OrdinalIgnoreCase)) return null;
            var start = scheme + 3;
            var end = url.IndexOf('/', start) is var cut and >= 0 ? cut : url.Length;
            var at = url.LastIndexOf('@', end - 1, end - start);
            var bare = at < 0 ? url : url[..start] + url[(at + 1)..];
            return bare.IndexOfAny(['?', '#'], start) is var tail and >= 0 ? bare[..tail] : bare;
        }
        var colon = url.IndexOf(':');   // scp's form, host:path; a drive letter is one character
        if (colon <= 1 || url[..colon].IndexOfAny(['/', '\\']) >= 0) return null;
        return url[(url.LastIndexOf('@', colon - 1) + 1)..];
    }

    public Task<LandedWork> WorkOfAsync(RepoId repo, string commit, string from, CancellationToken ct) =>
        Task.Run(() => SlotGit.Guard(() => CopyChanges.Landed(Located(repo), commit, from)), ct);

    public Task<IReadOnlyList<string>> TidyAsync(RepoId repo, string line, IReadOnlyList<string> branches, IReadOnlyList<string> spare, CancellationToken ct) =>
        For(repo).TidyAsync(line, branches, spare, commit => LandingProof.Read(Located(repo), commit, line, PathGlobs.None, clock.GetUtcNow()).Answer == Landing.Landed, ct);

    string Located(RepoId repo) =>
        Valid(repo.Value) ? options.Locate(repo) : throw CopyWords.Refuse($"'{repo.Value}' is not usable as a repository name", CopyWords.RefusedName, ("name", repo.Value));

    public Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct) => For(request.Repo).TakeAsync(request, ct);

    public Task<string> HeadOfAsync(CopyLease copy, CancellationToken ct) => For(copy.Repo).HeadOfAsync(copy, ct);

    public Task ReturnAsync(CopyLease copy, CancellationToken ct) => For(copy.Repo).ReturnAsync(copy, ct);

    public Task<string> StatusAsync(CopyLease copy, CancellationToken ct) => For(copy.Repo).OnHeldAsync(copy, BuilderTools.Status, ct);

    public Task<string> DiffAsync(CopyLease copy, bool staged, IReadOnlyList<string> paths, CancellationToken ct) =>
        For(copy.Repo).OnHeldAsync(copy, path => BuilderTools.Diff(path, staged, paths), ct);

    public Task<string> LogAsync(CopyLease copy, int count, IReadOnlyList<string> paths, CancellationToken ct) =>
        For(copy.Repo).OnHeldAsync(copy, path => BuilderTools.Log(path, count, paths), ct);

    public Task<string> CommitAsync(CopyLease copy, string message, CancellationToken ct) =>
        For(copy.Repo).OnHeldAsync(copy, path => SlotGit.Commit(path, copy.Branch, message, clock.GetUtcNow()), ct);

    /// <summary>The copy is checked as held under the keeper's gate, and the script runs outside it: a run of minutes never holds the repository's other acts.</summary>
    public async Task<Ran> ScriptAsync(CopyLease copy, string path, TimeSpan timeout, CancellationToken ct) =>
        await BuilderTools.RunAsync(scripts.Value, node.Value, options.LeastNode, await For(copy.Repo).OnHeldAsync(copy, folder => folder, ct), path, timeout, ct);

    static bool Valid(string name) => name.Length > 0 && !name.StartsWith('.') && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    Keeper For(RepoId repo)
    {
        if (!Valid(repo.Value)) throw CopyWords.Refuse($"'{repo.Value}' is not usable as a repository name", CopyWords.RefusedName, ("name", repo.Value));
        lock (sync)
        {
            if (keepers.TryGetValue(repo.Value, out var found)) return found;
            var keeper = new Keeper(repo, options, scheduler, clock);
            keeper.Changed += rows.Poke;
            return keepers[repo.Value] = keeper;
        }
    }

    IReadOnlyList<Keeper> Keepers()
    {
        lock (sync) return [.. keepers.Values];
    }

    /// <summary>Reconciles every known repository, so the rows start true. One that will not start is left out of them.</summary>
    async Task<IReadOnlyList<Keeper>> StartAllAsync()
    {
        var all = Keepers();
        foreach (var keeper in all.ToList())
        {
            try { await keeper.StartAsync(CancellationToken.None); }
            catch (CopyRefusedException) { }
        }
        return all;
    }
}
