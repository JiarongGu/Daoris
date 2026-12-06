using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Map;

/// <summary>What a map needs: where files are read (Copies' port), the registered repositories, a folder of its own and the clock. Line is a repository's main line (the declared one, else `main`); Kinds is the
/// workspace's open list of surface kinds, which it extends.</summary>
public sealed record MapOptions(ISnapshots Snapshots, Func<IReadOnlyList<RepoId>> Repositories, string State, IClock Clock)
{
    public Func<RepoId, string> Line { get; init; } = _ => "main";
    public IReadOnlyList<string> Kinds { get; init; } = RepositoryMap.StarterKinds;
}

/// <summary>Which registered repository depends on which, with evidence (`docs/rebuild/33-map.md`). Derived state is a snapshot per repository, read from the main line's commit by blob id and thrown away freely;
/// the owner's corrections are facts in a log that a rebuild never touches. Nothing watches: a refresh reads, a query checks the line's tip first and marks what moved stale.</summary>
public sealed class RepositoryMap
{
    public static readonly IReadOnlyList<string> StarterKinds = ["package", "api", "schema", "config", "infra"];

    sealed record FileRead(string Path, string Blob, string Reader, IReadOnlyList<Half> Halves, string? Failed);
    sealed record Snapshot(string Commit, DateTimeOffset At, IReadOnlyList<string> Kinds, IReadOnlyList<FileRead> Files, IReadOnlyDictionary<string, int> Unread);
    sealed record Standing(bool Added, bool Suppressed, bool Pinned, string? Reason);
    sealed record View(IReadOnlyList<Edge> Edges, IReadOnlyList<Half> Halves, IReadOnlyList<Half> Unmatched);

    readonly MapOptions o;
    readonly FileStore store;
    readonly FactLog<Correction> corrections;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly Dictionary<string, Snapshot> kept = [];

    public RepositoryMap(MapOptions options)
    {
        o = options;
        store = new FileStore(Path.Combine(o.State, "snapshots"));
        corrections = new FactLog<Correction>(o.State, "corrections", o.Clock);
    }

    Snapshot? Load(RepoId repo)
    {
        lock (kept) return kept.TryGetValue(repo.Value, out var found) ? found : store.Read<Snapshot>(repo.Value) is { } read ? kept[repo.Value] = read : null;
    }

    /// <summary>Reads the repository's line at its tip: only the files a reader claims whose blob is not the one kept (all of them where the workspace's kinds changed). Returns how many files were read;
    /// none where the line has not moved.</summary>
    public async Task<int> RefreshAsync(RepoId repo, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var line = o.Line(repo);
            var tip = await o.Snapshots.TipAsync(repo, line, ct) ?? throw new ArgumentException($"{repo.Value} has no branch {line}");
            var before = Load(repo);
            var same = before is not null && before.Kinds.SequenceEqual(o.Kinds);
            if (same && before!.Commit == tip) return 0;
            var known = same ? before!.Files.ToDictionary(f => f.Path) : [];
            var (files, unread, read) = (new List<FileRead>(), new Dictionary<string, int>(), 0);
            foreach (var file in await o.Snapshots.FilesAsync(repo, tip, ct))
            {
                if (Readers.Claim(file.Path) is not { } reader)
                {
                    var type = Path.GetExtension(file.Path) is { Length: > 0 } extension ? extension.ToLowerInvariant() : Path.GetFileName(file.Path);
                    unread[type] = unread.GetValueOrDefault(type) + 1;
                }
                else if (known.TryGetValue(file.Path, out var was) && was.Blob == file.Blob) files.Add(was);
                else { files.Add(await ReadAsync(repo, file, reader, tip, ct)); read++; }
            }
            var made = new Snapshot(tip, o.Clock.Now, o.Kinds, files, unread);
            store.Write(repo.Value, made);
            lock (kept) kept[repo.Value] = made;
            return read;
        }
        finally { gate.Release(); }
    }

    async Task<FileRead> ReadAsync(RepoId repo, SnapshotFile file, string reader, string tip, CancellationToken ct)
    {
        try
        {
            var (_, found) = Readers.Read(file.Path, await o.Snapshots.TextAsync(repo, file.Blob, ct), o.Kinds)!.Value;
            return new FileRead(file.Path, file.Blob, reader, [.. found.Select(h => new Half(h.Side, h.Surface, new Evidence(repo, file.Path, h.Line, tip, file.Blob, reader)))], null);
        }
        catch (Exception e) when (e is Unreadable or CopyRefusedException) { return new FileRead(file.Path, file.Blob, reader, [], e.Message); }
    }

    /// <summary>Refreshes every registered repository (or only the named ones); the ones that could not be read are returned, each with why, and stay as they were.</summary>
    public async Task<IReadOnlyList<string>> RefreshAllAsync(CancellationToken ct, IReadOnlyList<RepoId>? only = null)
    {
        var failed = new List<string>();
        foreach (var repo in only is { Count: > 0 } ? only : o.Repositories())
        {
            try { await RefreshAsync(repo, ct); }
            catch (Exception e) when (e is ArgumentException or CopyRefusedException) { failed.Add($"{repo.Value}: {e.Message}"); }
        }
        return failed;
    }

    /// <summary>What each repository read has not caught up with: the files whose blob at the line's tip is not the one read (or that are gone). A line that has not moved is no comparison of files at all.</summary>
    async Task<Dictionary<string, HashSet<string>>> StaleAsync(CancellationToken ct)
    {
        var stale = new Dictionary<string, HashSet<string>>();
        foreach (var repo in o.Repositories())
        {
            if (Load(repo) is not { } snapshot) continue;
            try
            {
                if (await o.Snapshots.TipAsync(repo, o.Line(repo), ct) is not { } tip || tip == snapshot.Commit) continue;
                var now = (await o.Snapshots.FilesAsync(repo, tip, ct)).ToDictionary(f => f.Path, f => f.Blob);
                stale[repo.Value] = [.. snapshot.Files.Where(f => !now.TryGetValue(f.Path, out var blob) || blob != f.Blob).Select(f => f.Path)];
            }
            catch (CopyRefusedException) { }
        }
        return stale;
    }

    async Task<View> ViewAsync(CancellationToken ct)
    {
        var stale = await StaleAsync(ct);
        var halves = o.Repositories().SelectMany(r => (Load(r)?.Files ?? []).SelectMany(f => f.Halves)
            .Select(h => stale.TryGetValue(r.Value, out var paths) && paths.Contains(h.Evidence.Path) ? h with { Evidence = h.Evidence with { Stale = true } } : h)).ToList();
        var (found, unmatched) = Matcher.Match(halves);
        var standing = new Dictionary<EdgeKey, Standing>();
        foreach (var (_, _, c) in corrections.Read())
        {
            var was = standing.GetValueOrDefault(c.Edge) ?? new Standing(false, false, false, null);
            standing[c.Edge] = c.Act switch
            {
                Act.Add => was with { Added = true, Reason = c.Reason },
                Act.Suppress => was with { Suppressed = true, Pinned = false, Reason = c.Reason },
                Act.Pin => was with { Pinned = true, Suppressed = false, Reason = c.Reason },
                _ => new Standing(false, false, false, null),
            };
        }
        var edges = new List<Edge>();
        foreach (var key in found.Keys.Concat(standing.Keys).Distinct())
        {
            var (pairing, owner) = (found.GetValueOrDefault(key), standing.GetValueOrDefault(key));
            IReadOnlyList<Evidence> consumed = pairing?.Consumed ?? [], provided = pairing?.Provided ?? [];
            Edge Made(Rung rung, EdgeStatus status) => new(key, rung, status, consumed, provided, owner?.Reason);
            if (owner is { Suppressed: true }) { if (pairing is not null || owner.Added) edges.Add(Made(pairing?.Rung ?? Rung.Pinned, EdgeStatus.Suppressed)); }
            else if (owner is { Pinned: true }) edges.Add(Made(Rung.Pinned, pairing is null ? EdgeStatus.PinnedNoEvidence : EdgeStatus.Pinned));
            else if (pairing is not null) edges.Add(Made(pairing.Rung, EdgeStatus.Found));
            else if (owner is { Added: true }) edges.Add(Made(Rung.Pinned, EdgeStatus.Added));
        }
        return new View([.. edges.OrderBy(e => e.Key.Consumer.Value, StringComparer.Ordinal).ThenBy(e => e.Key.Provider.Value, StringComparer.Ordinal)
            .ThenBy(e => e.Key.Surface.Kind, StringComparer.Ordinal).ThenBy(e => e.Key.Surface.Key, StringComparer.Ordinal)], halves, unmatched);
    }

    public async Task<IReadOnlyList<Edge>> UsesAsync(RepoId repo, CancellationToken ct) => [.. (await ViewAsync(ct)).Edges.Where(e => e.Key.Consumer == repo)];

    public async Task<IReadOnlyList<Edge>> UsedByAsync(RepoId repo, CancellationToken ct) => [.. (await ViewAsync(ct)).Edges.Where(e => e.Key.Provider == repo)];

    /// <summary>An edge's page: each edge between the two with both halves' evidence.</summary>
    public async Task<IReadOnlyList<Edge>> BetweenAsync(RepoId consumer, RepoId provider, CancellationToken ct) =>
        [.. (await ViewAsync(ct)).Edges.Where(e => e.Key.Consumer == consumer && e.Key.Provider == provider)];

    /// <summary>Every half that consumes the surface, whether or not anything provides it.</summary>
    public async Task<IReadOnlyList<Half>> ConsumersAsync(Surface surface, CancellationToken ct) =>
        [.. (await ViewAsync(ct)).Halves.Where(h => h.Side == Side.Consumes && string.Equals(h.Surface.Kind, surface.Kind, StringComparison.OrdinalIgnoreCase) && string.Equals(h.Surface.Key, surface.Key, StringComparison.OrdinalIgnoreCase))];

    /// <summary>What the repository consumes that no repository provides: an outside dependency, or an edge no reader could see.</summary>
    public async Task<IReadOnlyList<Half>> UnmatchedAsync(RepoId repo, CancellationToken ct) =>
        [.. (await ViewAsync(ct)).Unmatched.Where(h => h.Evidence.Repo == repo).OrderBy(h => h.Evidence.Path, StringComparer.Ordinal).ThenBy(h => h.Evidence.Line)];

    /// <summary>What was read of the repository at its last refresh; null where it was never read (not analysed, which is not "nothing found").</summary>
    public Covered? Coverage(RepoId repo) => Load(repo) is not { } s ? null : new Covered(repo, s.Commit, s.At,
        s.Files.Where(f => f.Failed is null).GroupBy(f => f.Reader).ToDictionary(g => g.Key, g => g.Count()),
        [.. s.Files.Where(f => f.Failed is not null).Select(f => new Refused(f.Path, f.Failed!))], s.Unread);

    /// <summary>Records the owner's correction of an edge, with who and why; analysis is never edited.</summary>
    public void Correct(Act act, EdgeKey edge, string reason, string by)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("a correction gives its reason");
        corrections.Append(new Correction(act, edge, reason, by));
    }

    /// <summary>Every correction of the edge, oldest first.</summary>
    public IReadOnlyList<Correction> History(EdgeKey edge) => [.. corrections.Read().Select(r => r.Fact).Where(c => c.Edge == edge)];
}
