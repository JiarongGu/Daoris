using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Map;

/// <summary>What a map needs: where files are read (Copies' port), the registered repositories, a folder of its own and the clock. Line is a repository's main line (the declared one, else `main`); Kinds is the
/// workspace's open list of surface kinds, which it extends; Versions are the readers' (a changed one reads its files again); Scrub takes machine paths out of any text the map shows.</summary>
public sealed record MapOptions(ISnapshots Snapshots, Func<IReadOnlyList<RepoId>> Repositories, string State, IClock Clock)
{
    public Func<RepoId, string> Line { get; init; } = _ => "main";
    public IReadOnlyList<string> Kinds { get; init; } = RepositoryMap.StarterKinds;
    public IReadOnlyDictionary<string, int> Versions { get; init; } = Readers.Versions;
    public Func<string, string> Scrub { get; init; } = text => text;
}

/// <summary>Which registered repository depends on which, with evidence (`docs/rebuild/33-map.md`). What is kept per repository is the halves its files gave, read from the main line's commit by blob id, and it is thrown away freely;
/// edges are worked out from the kept halves at each query, never stored. The owner's corrections are facts in a log that a rebuild never touches. Nothing watches and a query asks git for nothing: a refresh (or a check of the line's tip)
/// is what notices a line moved, and marks the halves of the files that changed stale until they are read again.</summary>
public sealed class RepositoryMap
{
    public static readonly IReadOnlyList<string> StarterKinds = ["package", "api", "schema", "config", "infra"];

    sealed record FileRead(string Path, string Blob, string Reader, IReadOnlyList<Half> Halves, string? Failed, IReadOnlyList<string> Notes);
    sealed record Snapshot(string Commit, DateTimeOffset At, IReadOnlyList<string> Kinds, IReadOnlyDictionary<string, int> Versions, IReadOnlyList<string> Exclude, IReadOnlyList<FileRead> Files,
        IReadOnlyDictionary<string, int> Unread, int Excluded, string Seen, IReadOnlyList<string> Stale);
    internal sealed record View(IReadOnlyList<Edge> Edges, IReadOnlyList<Half> Halves, IReadOnlyList<Half> Unmatched, IReadOnlyList<Ambiguity> Ambiguous);

    readonly MapOptions o;
    readonly FileStore store;
    readonly FactLog<Correction> corrections;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly Dictionary<string, Snapshot> kept = [];
    readonly Dictionary<string, string> failures = [];
    readonly object sync = new();
    Task? flight;
    bool pending;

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

    void Keep(RepoId repo, Snapshot snapshot)
    {
        store.Write(repo.Value, snapshot);
        lock (kept) kept[repo.Value] = snapshot;
    }

    static bool Same(IReadOnlyDictionary<string, int> a, IReadOnlyDictionary<string, int> b) => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value);

    /// <summary>Asks for a refresh of every registered repository, from any trigger: one runs at a time and at most one more waits behind it, so a burst of triggers is one pass or two. The task ends when the burst has been read;
    /// what could not be read is told to <paramref name="log"/>, scrubbed.</summary>
    public Task Request(Action<string> log, CancellationToken life)
    {
        lock (sync)
        {
            if (flight is not null) { pending = true; return flight; }
            return flight = Task.Run(() => FlightAsync(log, life), CancellationToken.None);
        }
    }

    async Task FlightAsync(Action<string> log, CancellationToken life)
    {
        while (true)
        {
            try { foreach (var failure in await RefreshAllAsync(life)) log($"map: not read: {failure}"); }
            catch (OperationCanceledException) { lock (sync) { (pending, flight) = (false, null); } return; }
            catch (Exception e) { log($"map: {o.Scrub(e.Message)}"); }
            lock (sync)
            {
                if (!pending) { flight = null; return; }
                pending = false;
            }
        }
    }

    /// <summary>Looks at the line's tip: where it is not the commit that was read, the files whose blob differs (or that are gone) are marked stale, and the snapshot says a refresh is due. Reads no file. True where the line moved.</summary>
    public async Task<bool> CheckAsync(RepoId repo, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try { return (await SeeAsync(repo, false, ct)).Tip != Load(repo)?.Commit; }
        finally { gate.Release(); }
    }

    async Task<(string Tip, IReadOnlyList<SnapshotFile>? Files)> SeeAsync(RepoId repo, bool need, CancellationToken ct)
    {
        var line = o.Line(repo);
        var tip = await o.Snapshots.TipAsync(repo, line, ct) ?? throw new ArgumentException($"{repo.Value} has no branch {line}");
        var before = Load(repo);
        if (before is not null && before.Commit == tip)
        {
            if (before.Seen != tip) Keep(repo, before with { Seen = tip, Stale = [] });
            return (tip, null);
        }
        if (before is null && !need) return (tip, null);
        var files = await o.Snapshots.FilesAsync(repo, tip, ct);
        if (before is not null && before.Seen != tip)
        {
            var now = files.ToDictionary(f => f.Path, f => f.Blob);
            Keep(repo, before with { Seen = tip, Stale = [.. before.Files.Where(f => !now.TryGetValue(f.Path, out var blob) || blob != f.Blob).Select(f => f.Path)] });
        }
        return (tip, files);
    }

    /// <summary>Reads the repository's line at its tip: only the files a reader claims whose blob is not the one kept, or whose reader changed, or that could not be read (all of them where the workspace's kinds changed); what is
    /// gone is dropped, what is new is read. Returns how many files were read; none where nothing moved.</summary>
    public async Task<int> RefreshAsync(RepoId repo, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var (tip, listed) = await SeeAsync(repo, true, ct);
            var before = Load(repo);
            var kinds = before is not null && before.Kinds.SequenceEqual(o.Kinds);
            if (kinds && before!.Commit == tip && Same(before.Versions, o.Versions)) return 0;
            var files = listed ?? await o.Snapshots.FilesAsync(repo, tip, ct);
            var known = kinds ? before!.Files.ToDictionary(f => f.Path) : [];
            var exclude = await ExcludesAsync(repo, files, before, ct);
            var (read, excluded, reads, unread) = (0, 0, new List<FileRead>(), new Dictionary<string, int>());
            foreach (var file in files)
            {
                if (Readers.IsExcluded(file.Path, exclude)) excluded++;
                else if (Readers.Claim(file.Path) is not { } reader)
                {
                    var type = Path.GetExtension(file.Path) is { Length: > 0 } extension ? extension.ToLowerInvariant() : Path.GetFileName(file.Path);
                    unread[type] = unread.GetValueOrDefault(type) + 1;
                }
                else if (known.TryGetValue(file.Path, out var was) && was.Blob == file.Blob && was.Failed is null && before!.Versions.GetValueOrDefault(reader) == o.Versions.GetValueOrDefault(reader)) reads.Add(was);
                else { reads.Add(await ReadAsync(repo, file, reader, tip, ct)); read++; }
            }
            Keep(repo, new Snapshot(tip, o.Clock.Now, o.Kinds, o.Versions, exclude, reads, unread, excluded, tip, []));
            lock (failures) failures.Remove(repo.Value);
            return read;
        }
        finally { gate.Release(); }
    }

    /// <summary>The paths the repository's own declaration adds to the default exclusions: kept while its blob is the one read.</summary>
    async Task<IReadOnlyList<string>> ExcludesAsync(RepoId repo, IReadOnlyList<SnapshotFile> files, Snapshot? before, CancellationToken ct)
    {
        if (files.FirstOrDefault(f => f.Path == "daoris.json") is not { } declaration) return [];
        if (before?.Files.FirstOrDefault(f => f.Path == declaration.Path)?.Blob == declaration.Blob) return before.Exclude;
        try { return Readers.Excludes(await o.Snapshots.TextAsync(repo, declaration.Blob, ct)); }
        catch (CopyRefusedException) { return []; }
    }

    async Task<FileRead> ReadAsync(RepoId repo, SnapshotFile file, string reader, string tip, CancellationToken ct)
    {
        try
        {
            var (_, found, notes) = Readers.Read(file.Path, await o.Snapshots.TextAsync(repo, file.Blob, ct), o.Kinds)!.Value;
            return new FileRead(file.Path, file.Blob, reader, [.. found.Select(h => new Half(h.Side, h.Surface, new Evidence(repo, file.Path, h.Line, tip, file.Blob, reader)))], null, notes);
        }
        catch (Exception e) when (e is Unreadable or CopyRefusedException) { return new FileRead(file.Path, file.Blob, reader, [], o.Scrub(e.Message), []); }
    }

    /// <summary>Refreshes every registered repository (or only the named ones). One that cannot be read (a folder gone, no main line, git refusing) is recorded in its coverage and returned as `name: why` (scrubbed of
    /// machine paths), and the rest are read all the same.</summary>
    public async Task<IReadOnlyList<string>> RefreshAllAsync(CancellationToken ct, IReadOnlyList<RepoId>? only = null)
    {
        var failed = new List<string>();
        foreach (var repo in only is { Count: > 0 } ? only : o.Repositories())
        {
            try { await RefreshAsync(repo, ct); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                var why = o.Scrub(e.Message);
                lock (failures) failures[repo.Value] = why;
                failed.Add($"{repo.Value}: {why}");
            }
        }
        return failed;
    }

    /// <summary>The edges, halves, unmatched and ambiguous consumes, worked out now from what is kept: no git is asked and nothing is stored.</summary>
    internal View Viewed()
    {
        var halves = o.Repositories().SelectMany(r => Load(r) is { } s ? s.Files.SelectMany(f => f.Halves).Select(h => s.Stale.Contains(h.Evidence.Path) ? h with { Evidence = h.Evidence with { Stale = true } } : h) : []).ToList();
        var (found, unmatched, ambiguous) = Matcher.Match(halves);
        var last = new Dictionary<EdgeKey, Correction>();   // the owner's latest act on each edge; a restore leaves none
        foreach (var (_, _, c) in corrections.Read())
            if (c.Act == Act.Restore) last.Remove(c.Edge); else last[c.Edge] = c;
        var edges = new List<Edge>();
        foreach (var key in found.Keys.Concat(last.Keys).Distinct())
        {
            var (pairing, owner) = (found.GetValueOrDefault(key), last.GetValueOrDefault(key));
            IReadOnlyList<Evidence> consumed = pairing?.Consumed ?? [], provided = pairing?.Provided ?? [];
            Edge Made(Rung rung, EdgeStatus status) => new(key, rung, status, consumed, provided, owner?.Reason);
            if (owner?.Act == Act.Suppress) { if (pairing is not null) edges.Add(Made(pairing.Rung, EdgeStatus.Suppressed)); }
            else if (owner?.Act == Act.Pin) edges.Add(Made(Rung.Pinned, pairing is null ? EdgeStatus.PinnedNoEvidence : EdgeStatus.Pinned));
            else if (pairing is not null) edges.Add(Made(pairing.Rung, EdgeStatus.Found));
            else if (owner is not null) edges.Add(Made(Rung.Pinned, EdgeStatus.Added));
        }
        return new View([.. edges.OrderBy(e => e.Key.Consumer.Value, StringComparer.Ordinal).ThenBy(e => e.Key.Provider.Value, StringComparer.Ordinal)
            .ThenBy(e => e.Key.Surface.Kind, StringComparer.Ordinal).ThenBy(e => e.Key.Surface.Key, StringComparer.Ordinal)], halves, unmatched, ambiguous);
    }

    public Task<IReadOnlyList<Edge>> UsesAsync(RepoId repo, CancellationToken ct) => Task.FromResult<IReadOnlyList<Edge>>([.. Viewed().Edges.Where(e => e.Key.Consumer == repo)]);

    public Task<IReadOnlyList<Edge>> UsedByAsync(RepoId repo, CancellationToken ct) => Task.FromResult<IReadOnlyList<Edge>>([.. Viewed().Edges.Where(e => e.Key.Provider == repo)]);

    /// <summary>An edge's page: each edge between the two with both halves' evidence.</summary>
    public Task<IReadOnlyList<Edge>> BetweenAsync(RepoId consumer, RepoId provider, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Edge>>([.. Viewed().Edges.Where(e => e.Key.Consumer == consumer && e.Key.Provider == provider)]);

    /// <summary>Every half that consumes the surface, whether or not anything provides it.</summary>
    public Task<IReadOnlyList<Half>> ConsumersAsync(Surface surface, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Half>>([.. Viewed().Halves.Where(h => h.Side == Side.Consumes && h.Surface == surface)]);

    /// <summary>What the repository consumes that no repository provides: an outside dependency, or an edge no reader could see.</summary>
    public Task<IReadOnlyList<Half>> UnmatchedAsync(RepoId repo, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Half>>([.. Viewed().Unmatched.Where(h => h.Evidence.Repo == repo).OrderBy(h => h.Evidence.Path, StringComparer.Ordinal).ThenBy(h => h.Evidence.Line)]);

    /// <summary>What the repository consumes that several other repositories provide, with those candidates.</summary>
    public Task<IReadOnlyList<Ambiguity>> AmbiguousAsync(RepoId repo, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Ambiguity>>([.. Viewed().Ambiguous.Where(a => a.Consume.Evidence.Repo == repo)]);

    /// <summary>What was read of the repository at its last refresh, and whether the last one failed; null where it was never read and nothing failed (not analysed, which is not "nothing found").</summary>
    public Covered? Coverage(RepoId repo)
    {
        string? failure;
        lock (failures) failure = failures.GetValueOrDefault(repo.Value);
        if (Load(repo) is not { } s) return failure is null ? null : new Covered(repo, "", o.Clock.Now, new Dictionary<string, int>(), [], new Dictionary<string, int>(), 0, [], false, failure);
        return new Covered(repo, s.Commit, s.At, s.Files.Where(f => f.Failed is null).GroupBy(f => f.Reader).ToDictionary(g => g.Key, g => g.Count()),
            [.. s.Files.Where(f => f.Failed is not null).Select(f => new Refused(f.Path, f.Failed!))], s.Unread, s.Excluded,
            [.. s.Files.SelectMany(f => f.Notes.Select(n => new Refused(f.Path, n)))], s.Seen != s.Commit, failure);
    }

    /// <summary>Records the owner's correction of an edge, with who and why; analysis is never edited.</summary>
    public void Correct(Act act, EdgeKey edge, string reason, string by)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("a correction gives its reason");
        corrections.Append(new Correction(act, edge, reason, by));
    }

    /// <summary>Every correction of the edge, oldest first.</summary>
    public IReadOnlyList<Correction> History(EdgeKey edge) => [.. corrections.Read().Select(r => r.Fact).Where(c => c.Edge == edge)];
}
