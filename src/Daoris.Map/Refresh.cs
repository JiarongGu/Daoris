using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal.Protocol;

namespace Daoris.Map;

/// <summary>Read declarations before other halves. A second pass reaches unchanged peers
/// only when the workspace vocabulary changes. Keep locations and reader output, never source text.</summary>
sealed class Refresh(RecordWrites writes, Repository[] registered, Dictionary<string, Snapshot> kept, CancellationToken ct)
{
    sealed record Scan(CommitTree Tree, string Tip, Dictionary<string, string>? Files, MapDeclaration Options, string? Text, string? Failure);
    readonly Dictionary<string, Scan> scans = [];
    readonly Dictionary<string, Snapshot> results = [];
    readonly List<ILease> leases = [];

    async Task<T> ReadFileAsync<T>(Func<Task<T>> read)
    {
        var by = writes.Deadline;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try { return await read(); }
            catch (HalFault e) when (e.Fault == Fault.Busy && writes.Clock.GetUtcNow() + writes.Backoff < by)
            {
                await Task.Delay(writes.Backoff, writes.Clock, ct);
            }
        }
    }

    public async Task<Snapshot[]> ReadAsync(HashSet<string> requested)
    {
        try
        {
            foreach (var group in registered.GroupBy(r => r.Workspace))
            {
                var workspace = group.ToArray();
                if (!workspace.Any(r => requested.Contains(r.Name))) continue;
                string[] Kinds() => RepositoryMap.Kinds(workspace.Select(r => scans.GetValueOrDefault(r.Name)?.Options
                    ?? kept.GetValueOrDefault(r.Name)?.Declaration ?? MapDeclaration.Empty));
                foreach (var r in workspace.Where(r => requested.Contains(r.Name))) await OpenAsync(r);
                var kinds = Kinds();
                if (workspace.Any(r => !requested.Contains(r.Name) &&
                    (!kept.TryGetValue(r.Name, out var other) || !kinds.SequenceEqual(other.Kinds))))
                {
                    foreach (var r in workspace.Where(r => !requested.Contains(r.Name))) await OpenAsync(r);
                    kinds = Kinds();
                }
                foreach (var r in workspace)
                    if (scans.TryGetValue(r.Name, out var scan))
                        results[r.Name] = await AnalyseAsync(r, scan, kinds);
            }
            return [.. results.Values];
        }
        finally { foreach (var lease in leases) lease.Dispose(); }
    }

    static string Why(Exception e) => e switch
    {
        HalFault fault => $"File read failed ({fault.Fault}).",
        InvalidDataException or Unreadable => e.Message,
        TimeoutException => "The file service did not answer.",
        _ => $"Could not read Git data ({e.GetType().Name}).",
    };

    async Task OpenAsync(Repository repo)
    {
        var prior = kept.GetValueOrDefault(repo.Name);
        try
        {
            var hal = new HalClient(writes.Handle);
            var opened = await writes.RetryAsync(() => hal.OpenLeaseAsync(MapService.Git(repo), writes.Deadline, cancel: ct), ct,
                repeat: MapService.Retry);
            var lease = opened.OrThrow()!;
            leases.Add(lease);
            var tree = new CommitTree(lease, ct);
            var tip = await ReadFileAsync(() => tree.TipAsync(repo.Line));
            if (prior?.Coverage.Commit == tip && prior.Coverage.Failure is null &&
                prior.Coverage.Readers.Keys.SequenceEqual(Readers.Versions.Keys) &&
                prior.Files.All(f => Reusable(f, f.Reader, f.Blob)))
            {
                scans[repo.Name] = new(tree, tip, null, prior.Declaration, null, null);
                return;
            }
            var files = await ReadFileAsync(() => tree.FilesAsync(tip));
            MapDeclaration options = MapDeclaration.Empty;
            string? text = null, failure = null;
            if (files.TryGetValue("daoris.json", out var blob))
            {
                var last = prior?.Files.FirstOrDefault(f => f.Path == "daoris.json");
                if (Reusable(last, "declared", blob)) options = prior!.Declaration;
                else
                {
                    try { options = Readers.Options(text = await ReadFileAsync(() => tree.TextAsync(blob))); }
                    catch (Exception e) when (e is not OperationCanceledException) { failure = Why(e); }
                }
            }
            scans[repo.Name] = new(tree, tip, files, options, text, failure);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            var old = prior ?? new(repo, RepositoryMap.Empty(repo.Name), MapDeclaration.Empty, [], []);
            results[repo.Name] = old with { Coverage = old.Coverage with { Failure = Why(e) } };
        }
    }

    static bool Reusable(FileRead? last, string reader, string blob) => last is { Failure: null } &&
        last.Reader == reader && last.Blob == blob && last.Version == Readers.Versions[reader];

    async Task<Snapshot> AnalyseAsync(Repository repo, Scan scan, string[] kinds)
    {
        var prior = kept.GetValueOrDefault(repo.Name);
        var sameKinds = prior?.Kinds.SequenceEqual(kinds) == true;
        if (scan.Files is null && sameKinds)
            return prior! with { Coverage = prior!.Coverage with { At = writes.Clock.GetUtcNow() } };
        var previous = prior?.Files.ToDictionary(f => f.Path);
        var files = new List<FileRead>();
        var unread = scan.Files is null ? new Dictionary<string, int>(prior!.Coverage.Unread) : new Dictionary<string, int>();
        var readers = Readers.Versions.Keys.ToDictionary(r => r, _ => 0);
        int excluded = scan.Files is null ? prior!.Coverage.Excluded : 0;
        foreach (var (path, blob) in scan.Files ?? prior!.Files.ToDictionary(f => f.Path, f => f.Blob))
        {
            ct.ThrowIfCancellationRequested();
            if (Readers.IsExcluded(path, scan.Options.Exclude)) { excluded++; continue; }
            if (Readers.Claim(path) is not { } reader)
            {
                var type = Path.GetExtension(path);
                unread[type] = unread.GetValueOrDefault(type) + 1;
                continue;
            }
            var last = previous?.GetValueOrDefault(path);
            // Only declarations interpret a workspace kind. Rebind all reused evidence to this tip.
            if (Reusable(last, reader, blob) && (reader != "declared" || sameKinds)) files.Add(last!);
            else
            {
                try
                {
                    var declaration = reader == "declared";
                    if (declaration && scan.Failure is not null) throw new Unreadable(scan.Failure);
                    var text = declaration && scan.Text is not null ? scan.Text : await ReadFileAsync(() => scan.Tree.TextAsync(blob));
                    var read = Readers.Read(path, text, kinds)!.Value;
                    files.Add(new(path, blob, reader, Readers.Versions[reader], read.Halves, null, read.Notes));
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    files.Add(new(path, blob, reader, Readers.Versions[reader], [], Why(e), []));
                    continue;
                }
            }
            readers[reader]++;
        }
        var coverage = new Covered(repo.Name, scan.Tip, writes.Clock.GetUtcNow(), readers,
            [.. files.Where(f => f.Failure is not null).Select(f => new FileIssue(f.Path, f.Failure!))], unread, excluded,
            [.. files.SelectMany(f => f.Notes.Select(n => new FileIssue(f.Path, n)))], null);
        return new(repo, coverage, scan.Options, kinds, [.. files]);
    }
}
