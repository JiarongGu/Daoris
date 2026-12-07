using System.Runtime.ExceptionServices;
using System.Text.Json.Serialization;
using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Map;

/// <summary>What a map needs: where files are read (Copies' port), the registered repositories, a folder of its own and the clock. Line is a repository's main line (the declared one, else `main`); Kinds is the
/// workspace's base surface kinds, extended by registered repositories' declarations; Versions are the readers' (a changed one reads its files again); Scrub takes machine paths out of any text the map shows.</summary>
public sealed record MapOptions(ISnapshots Snapshots, Func<IReadOnlyList<RepoId>> Repositories, string State, TimeProvider Clock)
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
    sealed record Snapshot(string Commit, DateTimeOffset At, IReadOnlyList<string> Kinds, IReadOnlyDictionary<string, int> Versions, [property: JsonRequired] MapDeclaration Declaration, IReadOnlyList<FileRead> Files,
        IReadOnlyDictionary<string, int> Unread, int Excluded, string Seen, IReadOnlyList<string> Stale);
    sealed record Scan(string Tip, IReadOnlyList<SnapshotFile>? Files, MapDeclaration Declaration, string? DeclarationText = null, string? DeclarationFailure = null);
    internal sealed record View(IReadOnlyList<Edge> Edges, IReadOnlyList<Half> Halves, IReadOnlyList<Half> Unmatched, IReadOnlyList<Ambiguity> Ambiguous, ILookup<EdgeKey, Correction> History);

    readonly MapOptions o;
    readonly FileStore store;
    readonly FactLog<Correction> corrections;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly Dictionary<string, Snapshot> kept = [];
    readonly Dictionary<string, string> failures = [];
    readonly object sync = new();
    IReadOnlyList<string> kinds;
    Task? flight;
    HashSet<RepoId>? pending = [];   // null is a request for the whole workspace

    public RepositoryMap(MapOptions options)
    {
        o = options;
        kinds = o.Kinds;
        store = new FileStore(Path.Combine(o.State, "snapshots"));
        corrections = new FactLog<Correction>(o.State, "corrections", o.Clock);
    }

    internal IReadOnlyList<RepoId> Repositories => o.Repositories();
    internal IReadOnlyList<string> Kinds => Volatile.Read(ref kinds);
    internal event Action? Changed;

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

    /// <summary>Asks for a refresh of a repository or the workspace. One batch runs and at most one waits behind it, merging repository requests or reading them all when asked. The task ends when the burst has been read;
    /// what could not be read is told to <paramref name="log"/>, scrubbed.</summary>
    public Task Request(Action<string> log, CancellationToken life, RepoId? repo = null)
    {
        lock (sync)
        {
            if (repo is null) pending = null;
            else pending?.Add(repo);
            return flight ??= Task.Run(() => FlightAsync(log, life), CancellationToken.None);
        }
    }

    async Task FlightAsync(Action<string> log, CancellationToken life)
    {
        while (true)
        {
            IReadOnlyList<RepoId>? only;
            lock (sync)
            {
                if (pending is { Count: 0 } || life.IsCancellationRequested) { (pending, flight) = ([], null); return; }
                only = pending?.ToArray();
                pending = [];
            }
            try { foreach (var failure in await RefreshAllAsync(life, only)) log($"map: not read: {failure}"); }
            catch (OperationCanceledException) when (life.IsCancellationRequested) { }
            catch (Exception e) { log($"map: {o.Scrub(e.Message)}"); }
        }
    }

    /// <summary>Looks at the line's tip: where it is not the commit that was read, the files whose blob differs (or that are gone) are marked stale, and the snapshot says a refresh is due. Reads no file. True where the line moved.</summary>
    public async Task<bool> CheckAsync(RepoId repo, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try { return (await SeeAsync(repo, false, ct)).Tip != Load(repo)?.Commit; }
        finally { gate.Release(); Changed?.Invoke(); }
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
        var result = (await RefreshBatchAsync([repo], ct))[repo];
        if (result.Error is not null) ExceptionDispatchInfo.Throw(result.Error);
        return result.Read;
    }

    async Task<Scan> ScanAsync(RepoId repo, CancellationToken ct)
    {
        var (tip, files) = await SeeAsync(repo, true, ct);
        var before = Load(repo);
        var was = before?.Files.FirstOrDefault(f => f.Path == "daoris.json");
        var blob = files is null ? was?.Blob : files.FirstOrDefault(f => f.Path == "daoris.json")?.Blob;
        if (blob is null) return new Scan(tip, files, MapDeclaration.Empty);
        if (was is { Failed: null } && was.Blob == blob && before!.Versions.GetValueOrDefault(was.Reader) == o.Versions.GetValueOrDefault(was.Reader))
            return new Scan(tip, files, before.Declaration);
        try
        {
            var text = await o.Snapshots.TextAsync(repo, blob, ct);
            return new Scan(tip, files, Readers.Options(text), text);
        }
        catch (CopyRefusedException e) { return new Scan(tip, files, MapDeclaration.Empty, DeclarationFailure: o.Scrub(e.Message)); }
    }

    async Task<int> ReadScanAsync(RepoId repo, Scan scan, IReadOnlyList<string> kinds, CancellationToken ct)
    {
        var before = Load(repo);
        var sameKinds = before is not null && before.Kinds.SequenceEqual(kinds);
        if (sameKinds && before!.Commit == scan.Tip && Same(before.Versions, o.Versions) && before.Files.All(f => f.Failed is null)) return 0;
        var files = scan.Files ?? await o.Snapshots.FilesAsync(repo, scan.Tip, ct);
        var known = sameKinds ? before!.Files.ToDictionary(f => f.Path) : [];
        var (read, excluded, reads, unread) = (0, 0, new List<FileRead>(), new Dictionary<string, int>());
        foreach (var file in files)
        {
            if (Readers.IsExcluded(file.Path, scan.Declaration.Exclude)) excluded++;
            else if (Readers.Claim(file.Path) is not { } reader)
            {
                var type = Path.GetExtension(file.Path) is { Length: > 0 } extension ? extension.ToLowerInvariant() : Path.GetFileName(file.Path);
                unread[type] = unread.GetValueOrDefault(type) + 1;
            }
            else if (known.TryGetValue(file.Path, out var was) && was.Blob == file.Blob && was.Failed is null && before!.Versions.GetValueOrDefault(reader) == o.Versions.GetValueOrDefault(reader)) reads.Add(was);
            else { reads.Add(await ReadAsync(repo, file, reader, scan, kinds, ct)); read++; }
        }
        Keep(repo, new Snapshot(scan.Tip, o.Clock.GetUtcNow(), kinds, o.Versions, scan.Declaration, reads, unread, excluded, scan.Tip, []));
        return read;
    }

    async Task<FileRead> ReadAsync(RepoId repo, SnapshotFile file, string reader, Scan scan, IReadOnlyList<string> kinds, CancellationToken ct)
    {
        if (reader == "declared" && scan.DeclarationFailure is { } failure) return new FileRead(file.Path, file.Blob, reader, [], failure, []);
        try
        {
            var text = (reader == "declared" ? scan.DeclarationText : null) ?? await o.Snapshots.TextAsync(repo, file.Blob, ct);
            var (_, found, notes) = Readers.Read(file.Path, text, kinds)!.Value;
            return new FileRead(file.Path, file.Blob, reader, [.. found.Select(h => new Half(h.Side, h.Surface, new Evidence(repo, file.Path, h.Line, scan.Tip, file.Blob, reader)))], null, notes);
        }
        catch (Exception e) when (e is Unreadable or CopyRefusedException) { return new FileRead(file.Path, file.Blob, reader, [], o.Scrub(e.Message), []); }
    }

    /// <summary>Refreshes every registered repository (or only the named ones). One that cannot be read (a folder gone, no main line, git refusing) is recorded in its coverage and returned as `name: why` (scrubbed of
    /// machine paths), and the rest are read all the same.</summary>
    public async Task<IReadOnlyList<string>> RefreshAllAsync(CancellationToken ct, IReadOnlyList<RepoId>? only = null)
    {
        var results = await RefreshBatchAsync(only, ct);
        return [.. results.Where(r => r.Value.Error is not null).Select(r => $"{r.Key.Value}: {o.Scrub(r.Value.Error!.Message)}")];
    }

    async Task<Dictionary<RepoId, (int Read, Exception? Error)>> RefreshBatchAsync(IReadOnlyList<RepoId>? only, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var registered = o.Repositories();
            var results = new Dictionary<RepoId, (int Read, Exception? Error)>();
            var scans = new Dictionary<RepoId, Scan>();
            void Failed(RepoId repo, Exception e)
            {
                lock (failures) failures[repo.Value] = o.Scrub(e.Message);
                results[repo] = (0, e);
            }
            async Task ScanEach(IEnumerable<RepoId> repos)
            {
                foreach (var repo in repos)
                {
                    ct.ThrowIfCancellationRequested();
                    try { scans[repo] = await ScanAsync(repo, ct); }
                    catch (Exception e) when (e is not OperationCanceledException) { Failed(repo, e); }
                }
            }
            IReadOnlyList<string> KindsDeclared() => [.. o.Kinds.Concat(registered.SelectMany(r => scans.GetValueOrDefault(r)?.Declaration.Kinds ?? Load(r)?.Declaration.Kinds ?? [])
                .Order(StringComparer.Ordinal)).Distinct(StringComparer.OrdinalIgnoreCase)];
            await ScanEach(only is { Count: > 0 } ? only : registered);
            var activeKinds = KindsDeclared();
            // A kind change can give a meaning to an unchanged consume in another repository, or take it away.
            var others = registered.Where(r => !scans.ContainsKey(r) && !results.ContainsKey(r)).ToList();
            if (others.Any(r => Load(r) is { } s && !s.Kinds.SequenceEqual(activeKinds)))
            {
                await ScanEach(others);
                activeKinds = KindsDeclared();
            }
            foreach (var (repo, scan) in scans)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    results[repo] = (await ReadScanAsync(repo, scan, activeKinds, ct), null);
                    lock (failures) failures.Remove(repo.Value);
                }
                catch (Exception e) when (e is not OperationCanceledException) { Failed(repo, e); }
            }
            Volatile.Write(ref kinds, activeKinds);
            return results;
        }
        finally { gate.Release(); Changed?.Invoke(); }
    }

    /// <summary>The edges, halves, unmatched and ambiguous consumes, worked out now from what is kept: no git is asked and nothing is stored.</summary>
    internal View Viewed()
    {
        var halves = o.Repositories().SelectMany(r => Load(r) is { } s ? s.Files.SelectMany(f => f.Halves).Select(h => s.Stale.Contains(h.Evidence.Path) ? h with { Evidence = h.Evidence with { Stale = true } } : h) : []).ToList();
        var (found, unmatched, ambiguous) = Matcher.Match(halves);
        var history = corrections.Read().ToLookup(c => c.Fact.Edge, c => c.Fact);
        var last = history.Select(h => h.Last()).Where(c => c.Act != Act.Restore).ToDictionary(c => c.Edge);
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
            .ThenBy(e => e.Key.Surface.Kind, StringComparer.Ordinal).ThenBy(e => e.Key.Surface.Key, StringComparer.Ordinal)], halves, unmatched, ambiguous, history);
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
        if (Load(repo) is not { } s) return failure is null ? null : new Covered(repo, "", o.Clock.GetUtcNow(), new Dictionary<string, int>(), [], new Dictionary<string, int>(), 0, [], false, failure);
        return new Covered(repo, s.Commit, s.At, s.Files.GroupBy(f => f.Reader).ToDictionary(g => g.Key, g => g.Count(f => f.Failed is null)),
            [.. s.Files.Where(f => f.Failed is not null).Select(f => new Refused(f.Path, f.Failed!))], s.Unread, s.Excluded,
            [.. s.Files.SelectMany(f => f.Notes.Select(n => new Refused(f.Path, n)))], s.Seen != s.Commit, failure);
    }

    /// <summary>Records the owner's correction of an edge, with who and why; analysis is never edited.</summary>
    public void Correct(Act act, EdgeKey edge, string reason, string by)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("a correction gives its reason");
        corrections.Append(new Correction(act, edge, reason, by));
        Changed?.Invoke();
    }

    /// <summary>Every correction of the edge, oldest first.</summary>
    public IReadOnlyList<Correction> History(EdgeKey edge) => [.. corrections.Read().Select(r => r.Fact).Where(c => c.Edge == edge)];
}
