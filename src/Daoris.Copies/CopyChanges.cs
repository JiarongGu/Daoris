using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>What a held copy holds against its base, read in-process: the commits it has beyond where it was cut, and each file that differs (committed or not) with the
/// lines added and removed. The base is what the copy was cut from where that is known, else the main checkout's own head; the comparison is from the two's merge base.</summary>
internal static class CopyChanges
{
    const int MostCommits = 50, MostFiles = 200;

    internal sealed record Seen(IReadOnlyList<(string Sha, string Message, DateTimeOffset At)> Commits, IReadOnlyList<(string Path, int Added, int Removed)> Files)
    {
        public static readonly Seen None = new([], []);
    }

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
            if (from is null || repo.ObjectDatabase.FindMergeBase(from, tip) is not { } root) return Seen.None;
            var commits = repo.Commits.QueryBy(new CommitFilter { IncludeReachableFrom = tip, ExcludeReachableFrom = root, SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Reverse })
                .Take(MostCommits).Select(c => (c.Sha[..7], c.MessageShort, c.Author.When)).ToList();
            var patch = repo.Diff.Compare<Patch>(root.Tree, DiffTargets.Index | DiffTargets.WorkingDirectory);
            var files = patch.Take(MostFiles).Select(e => (e.Path, e.LinesAdded, e.LinesDeleted)).ToList();
            return new Seen(commits, files);
        }
        catch (Exception e) when (e is LibGit2SharpException or IOException or UnauthorizedAccessException) { return Seen.None; }
    }
}
