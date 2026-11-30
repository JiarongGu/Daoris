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

    /// <summary>Repositories this machine kept slots or a log for before are known at once; each is reconciled at its first use.</summary>
    public Copies(CopiesOptions options)
    {
        this.options = options;
        clock = options.Clock ?? new SystemClock();
        rows = new CopyRows(StartAllAsync, Keepers, clock);
        foreach (var folder in new[] { options.Root, options.State }.Where(Directory.Exists).SelectMany(Directory.GetDirectories))
            if (Valid(Path.GetFileName(folder))) For(new RepoId(Path.GetFileName(folder)));
    }

    public IRowSource Rows => rows;

    /// <summary>Lets go of every repository's keeper lock, as the end of the process would.</summary>
    public void Dispose()
    {
        foreach (var keeper in Keepers()) keeper.Dispose();
    }

    public Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct) =>
        Task.Run(() => LandingProof.Read(options.Locate(repo), candidate, line), ct);

    public Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct) => For(request.Repo).TakeAsync(request, ct);

    public Task<SaveId> SaveAsync(CopyLease copy, CancellationToken ct) => For(copy.Repo).SaveAsync(copy, ct);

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
            keeper.Changed += rows.Refresh;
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
