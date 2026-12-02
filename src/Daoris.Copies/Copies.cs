using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>The one caller of git: the slots (one keeper per repository) and the proof. Local acts run through the library in-process.</summary>
public sealed class Copies : ICopies, IDisposable
{
    readonly CopiesOptions options;
    readonly IClock clock;
    readonly object sync = new();
    readonly Dictionary<string, Keeper> keepers = [];
    readonly CopyRows rows;
    readonly Lazy<GitRunner> runner;

    /// <summary>Repositories this machine kept slots or a log for before are known at once; each is reconciled at its first use.</summary>
    public Copies(CopiesOptions options)
    {
        this.options = options;
        clock = options.Clock ?? new SystemClock();
        runner = new Lazy<GitRunner>(() => new GitRunner(new HeldProcesses(Path.Combine(options.State, ".network", "held"), clock),
            new Leases(new FileStore(Path.Combine(options.State, ".network", "leases")), clock), TimeSpan.FromMinutes(2)));
        rows = new CopyRows(StartAllAsync, Keepers, clock, options.OpenFolder);
        foreach (var folder in new[] { options.Root, options.State }.Where(Directory.Exists).SelectMany(Directory.GetDirectories))
            if (Valid(Path.GetFileName(folder))) For(new RepoId(Path.GetFileName(folder)));
    }

    public IRowSource Rows => rows;

    /// <summary>Lets go of every repository's keeper lock, as the end of the process would.</summary>
    public void Dispose()
    {
        foreach (var keeper in Keepers()) keeper.Dispose();
    }

    public Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null) =>
        Task.Run(() => LandingProof.Read(options.Locate(repo), candidate, line, generated ?? PathGlobs.None, clock.Now), ct);

    public Task<MergeResult> MergeResultAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null) =>
        Task.Run(() => LineMerge.Result(Located(repo), candidate, line, generated ?? PathGlobs.None, clock.Now), ct);

    public Task<string> MergeToLineAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null, string? onTip = null) =>
        Task.Run(() => LineMerge.Merge(Located(repo), candidate, line, generated ?? PathGlobs.None, clock.Now, onTip), ct);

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
        try { result = await runner.Value.RunAsync(folder, arguments, GitUse.Write, $"{arguments[0]} {line}", ct); }
        catch (FileNotFoundException e) { throw CopyWords.Refuse(e.Message, CopyWords.RefusedGit); }
        if (result.ExitCode != 0) throw CopyWords.Refuse($"git {arguments[0]} failed: {(result.TimedOut ? "timed out" : WithoutUserInfo(result.Error.Trim()))}", CopyWords.RefusedGit);
    }

    static readonly System.Text.RegularExpressions.Regex UserInfo = new(@"\b([A-Za-z][A-Za-z0-9+.-]*://)[^\s/@'""]+@");

    /// <summary>Git's words, or a host's it relays, with the user-info of every address in them cut (`https://user:token@host/x` is said `https://host/x`)
    /// before they become a refusal that a row, a log or an agent reads (D389).</summary>
    static string WithoutUserInfo(string words) => UserInfo.Replace(words, "$1");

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
        catch (LibGit2Sharp.LibGit2SharpException e) { throw CopyWords.Refuse($"the push remote of {repo.Value} cannot be read: {WithoutUserInfo(e.Message)}", CopyWords.RefusedGit); }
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

    string Located(RepoId repo) =>
        Valid(repo.Value) ? options.Locate(repo) : throw CopyWords.Refuse($"'{repo.Value}' is not usable as a repository name", CopyWords.RefusedName, ("name", repo.Value));

    public Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct) => For(request.Repo).TakeAsync(request, ct);

    public Task<SaveId> SaveAsync(CopyLease copy, CancellationToken ct) => For(copy.Repo).SaveAsync(copy, ct);

    public Task<string> HeadOfAsync(CopyLease copy, CancellationToken ct) => For(copy.Repo).HeadOfAsync(copy, ct);

    public Task ReturnAsync(CopyLease copy, CancellationToken ct) => For(copy.Repo).ReturnAsync(copy, ct);

    public Task<CopyLease> RestoreAsync(SaveId save, string holder, CancellationToken ct)
    {
        var cut = save.Value.IndexOf('/');
        if (cut < 1) throw CopyWords.Refuse($"'{save.Value}' is not a save", CopyWords.RefusedSave);
        return For(new RepoId(save.Value[..cut])).RestoreAsync(save.Value[(cut + 1)..], holder, ct);
    }

    static bool Valid(string name) => name.Length > 0 && !name.StartsWith('.') && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    Keeper For(RepoId repo)
    {
        if (!Valid(repo.Value)) throw CopyWords.Refuse($"'{repo.Value}' is not usable as a repository name", CopyWords.RefusedName, ("name", repo.Value));
        lock (sync)
        {
            if (keepers.TryGetValue(repo.Value, out var found)) return found;
            var keeper = new Keeper(repo, options, clock);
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
