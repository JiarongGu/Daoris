using System.Collections.Concurrent;
using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>What a held copy holds against its base, read in-process: the commits it has beyond where it was cut, and each file that differs (committed or not) with the
/// lines added and removed, a binary one worded as such. The base is what the copy was cut from where that is known, else the main checkout's own head; the comparison is
/// from the two's merge base. The commits and the merge base are read once for a head and a base and kept: a copy's work changes the files long before it changes either,
/// so the repeated read costs the line counts alone (<see cref="PatchStats"/>, never a text patch).</summary>
internal static class CopyChanges
{
    const int MostCommits = 50, MostFiles = 200, BinarySniff = 8000;

    internal sealed record Seen(IReadOnlyList<(string Sha, string Message, DateTimeOffset At)> Commits, IReadOnlyList<(string Path, int Added, int Removed, bool Binary)> Files)
    {
        public static readonly Seen None = new([], []);
    }

    sealed record Kept(string Head, string Base, string Root, IReadOnlyList<(string Sha, string Message, DateTimeOffset At)> Commits);

    static readonly ConcurrentDictionary<string, Kept> Known = new(StringComparer.OrdinalIgnoreCase);

    public static Seen Read(string copy, string main, string? baseRef)
    {
        try
        {
            using var repo = new Repository(copy);
            if (repo.Head.Tip is not { } tip) return Seen.None;
            var from = baseRef is not null ? repo.Lookup<Commit>(baseRef) : null;
            if (from is null)
            {
                using var origin = new Repository(main);
                from = origin.Head.Tip is { } head ? repo.Lookup<Commit>(head.Sha) : null;
            }
            if (from is null) return Seen.None;
            if (!Known.TryGetValue(copy, out var kept) || kept.Head != tip.Sha || kept.Base != from.Sha)
            {
                if (repo.ObjectDatabase.FindMergeBase(from, tip) is not { } found) return Seen.None;
                var commits = repo.Commits.QueryBy(new CommitFilter { IncludeReachableFrom = tip, ExcludeReachableFrom = found, SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Reverse })
                    .Take(MostCommits).Select(c => (c.Sha[..7], c.MessageShort, c.Author.When)).ToList();
                Known[copy] = kept = new Kept(tip.Sha, from.Sha, found.Sha, commits);
            }
            var root = repo.Lookup<Commit>(kept.Root);
            var files = Files(repo.Diff.Compare<TreeChanges>(root.Tree, DiffTargets.Index | DiffTargets.WorkingDirectory, null, null, Renames),
                repo.Diff.Compare<PatchStats>(root.Tree, DiffTargets.Index | DiffTargets.WorkingDirectory, null, null, Renames), path => IsBinary(copy, root, path));
            return new Seen(kept.Commits, files);
        }
        catch (Exception e) when (e is LibGit2SharpException or IOException or UnauthorizedAccessException) { return Seen.None; }
    }

    /// <summary>A rename (git's own detection) is one file, `old → new`, and a deletion is listed with the lines it took away.</summary>
    static readonly CompareOptions Renames = new() { Similarity = SimilarityOptions.Renames };

    static IReadOnlyList<(string Path, int Added, int Removed, bool Binary)> Files(TreeChanges changes, PatchStats stats, Func<string, bool> binary) =>
        [.. changes.Take(MostFiles).Select(e => (Shown: e.Status == ChangeKind.Renamed ? $"{e.OldPath} → {e.Path}" : e.Path, Added: stats[e.Path]?.LinesAdded ?? 0, Removed: stats[e.Path]?.LinesDeleted ?? 0, e.Path))
            .Select(f => (f.Shown, f.Added, f.Removed, f.Added + f.Removed == 0 && binary(f.Path)))];

    /// <summary>What a landed commit brought: from its first parent where it is a merge, else from where its work began (the merge base with
    /// <paramref name="from"/>), read from the commits alone.</summary>
    public static LandedWork Landed(string main, string commit, string from)
    {
        using var repo = new Repository(main);
        var tip = repo.Lookup<Commit>(commit) ?? throw CopyWords.Refuse($"'{commit}' names no commit", CopyWords.RefusedRepository, ("reason", "no such commit"));
        var start = tip.Parents.Count() > 1 ? tip.Parents.First() : repo.Lookup<Commit>(from) is { } began ? repo.ObjectDatabase.FindMergeBase(began, tip) ?? began : tip.Parents.FirstOrDefault();
        var files = Files(repo.Diff.Compare<TreeChanges>(start?.Tree, tip.Tree, Renames), repo.Diff.Compare<PatchStats>(start?.Tree, tip.Tree, Renames),
            path => tip[path]?.Target is Blob blob ? blob.IsBinary : start?[path]?.Target is Blob was && was.IsBinary);
        return new LandedWork(tip.Sha, tip.MessageShort, [.. files.Select(f => new FileChange(f.Path, f.Added, f.Removed, f.Binary))]);
    }

    /// <summary>A file with no line counted that holds a zero byte near its start (git's own test) is binary; one deleted is judged by what it was.</summary>
    static bool IsBinary(string copy, Commit root, string path)
    {
        var file = Path.Combine(copy, path);
        var buffer = new byte[BinarySniff];
        int read;
        if (File.Exists(file))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            read = stream.Read(buffer, 0, buffer.Length);
        }
        else if (root[path]?.Target is Blob blob)
        {
            using var content = blob.GetContentStream();
            read = content.Read(buffer, 0, buffer.Length);
        }
        else return false;
        return Array.IndexOf(buffer, (byte)0, 0, read) >= 0;
    }
}
