using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>Makes a candidate part of a line, or brings the line up to origin's, on the repository's main checkout, through the library in-process: no program starts
/// and no hook runs. It changes the line only when the result can be put on disk too, so a checkout someone is working in, or a
/// line a copy holds, is refused and left as found.</summary>
static class LineMerge
{
    /// <summary>What a merge would make, without moving the line: the commit (unreferenced where it is a new merge) and its tree, or the
    /// conflicting paths. The line's tip is what it was made against.</summary>
    public static MergeResult Result(string mainPath, string candidate, string line, PathGlobs generated, DateTimeOffset now) => SlotGit.Guard(() =>
    {
        using var repo = SlotGit.OpenTrusted(mainPath);
        var (tip, theirs) = Ends(repo, candidate, line, out _);
        var (result, paths) = Combine(repo, tip, theirs, line, generated, now);
        return result is null ? new MergeResult("", "", tip.Sha, paths) : new MergeResult(result.Sha, result.Tree.Sha, tip.Sha, []);
    });

    static (Commit Tip, Commit Theirs) Ends(Repository repo, string candidate, string line, out Branch branch)
    {
        if (repo.Branches[line] is not { IsRemote: false } found)
            throw CopyWords.Refuse($"'{line}' is not a branch of the repository", CopyWords.RefusedRef, ("name", line));
        branch = found;
        return (found.Tip, SlotGit.Resolve(repo, candidate));
    }

    /// <summary>The commit the line would stand at: the candidate on a fast-forward, the tip where the candidate is in it, else a merge
    /// commit; null with the conflicting paths where the two cannot be merged.</summary>
    static (Commit? Result, List<string> Paths) Combine(Repository repo, Commit tip, Commit theirs, string line, PathGlobs generated, DateTimeOffset now)
    {
        var common = repo.ObjectDatabase.FindMergeBase(tip, theirs)?.Sha;
        if (common == theirs.Sha) return (tip, []);
        if (common == tip.Sha) return (theirs, []);
        var merged = Generated.Merge(repo, tip, theirs, generated, now);
        if (merged.Status == MergeTreeStatus.Conflicts) return (null, Generated.ConflictPaths(merged));
        var who = new Signature("Daoris", "daoris@daoris.invalid", now);
        return (repo.ObjectDatabase.CreateCommit(who, who, $"merge {theirs.Sha[..8]} into {line}\n", merged.Tree, [tip, theirs], false), []);
    }

    /// <summary>Makes the candidate part of the line. OnTip, where given, is the tip the caller proved the result at: the line standing
    /// elsewhere refuses as moved and changes nothing. The check is the last read before the line is written.</summary>
    public static string Merge(string mainPath, string candidate, string line, PathGlobs generated, DateTimeOffset now, string? onTip = null) => SlotGit.Guard(() =>
    {
        using var repo = SlotGit.OpenTrusted(mainPath);
        var (tip, theirs) = Ends(repo, candidate, line, out var branch);
        if (onTip is not null && tip.Sha != onTip)
            throw CopyWords.Refuse($"'{line}' moved to {tip.Sha[..8]} since it was proved", CopyWords.RefusedMoved, ("line", line));
        if (repo.ObjectDatabase.FindMergeBase(tip, theirs)?.Sha == theirs.Sha) return tip.Sha;
        var (result, conflicts) = Combine(repo, tip, theirs, line, generated, now);
        if (result is null)
        {
            var paths = string.Join(", ", conflicts);
            throw CopyWords.Refuse($"the change conflicts with '{line}' in {paths}", CopyWords.RefusedConflict, ("paths", paths));
        }
        Move(repo, branch, tip, result, line);
        return result.Sha;
    });

    /// <summary>Moves the line to <paramref name="target"/> where the line is behind it, as a merge moves it, and leaves it where it is level or
    /// ahead; a line that diverged from it is never moved: it refuses, saying so.</summary>
    public static void FastForward(string mainPath, string line, string target) => SlotGit.Guard(() =>
    {
        using var repo = SlotGit.OpenTrusted(mainPath);
        var (tip, theirs) = Ends(repo, target, line, out var branch);
        var common = repo.ObjectDatabase.FindMergeBase(tip, theirs)?.Sha;
        if (common == theirs.Sha) return 0;
        if (common != tip.Sha)
            throw CopyWords.Refuse($"'{line}' here (at {tip.Sha[..8]}) and origin's (at {theirs.Sha[..8]}) have diverged, so it is not moved: bring the two together and it is read again",
                CopyWords.RefusedDiverged, ("line", line));
        Move(repo, branch, tip, theirs, line);
        return 0;
    });

    /// <summary>Puts the line at <paramref name="result"/>, and its files with it where it is checked out here; refuses, changing nothing, where a copy
    /// holds it or its checkout has anything of anyone's in the way.</summary>
    static void Move(Repository repo, Branch branch, Commit tip, Commit result, string line)
    {
        if (HeldByACopy(repo, branch.CanonicalName))
            throw CopyWords.Refuse($"a copy has '{line}' checked out", CopyWords.RefusedLineHeld, ("line", line));
        if (repo.Info.IsBare || repo.Head.CanonicalName != branch.CanonicalName) repo.Refs.UpdateTarget(repo.Refs[branch.CanonicalName], result.Id);
        else
        {
            // The reset below rewrites the files: it must find nothing of anyone's in its way, ignored files included.
            if (repo.Info.CurrentOperation != CurrentOperation.None
                || repo.RetrieveStatus(new StatusOptions { IncludeUntracked = true, RecurseUntrackedDirs = true }).Any(e => e.State is not (FileStatus.Unaltered or FileStatus.Ignored))
                || repo.Diff.Compare<TreeChanges>(tip.Tree, result.Tree).Where(c => c.Status is ChangeKind.Added or ChangeKind.Renamed or ChangeKind.Copied)
                    .Any(c => File.Exists(Path.Combine(repo.Info.WorkingDirectory, c.Path)) && repo.Ignore.IsPathIgnored(c.Path)))
                throw CopyWords.Refuse("the line's own checkout has uncommitted work, an open operation or an ignored file in the way", CopyWords.RefusedCheckout);
            repo.Reset(ResetMode.Hard, result);   // moves the line and the files together
        }
    }

    static bool HeldByACopy(Repository repo, string reference)
    {
        var registry = Path.Combine(repo.Info.Path, "worktrees");
        return Directory.Exists(registry) && Directory.GetDirectories(registry).Select(d => Path.Combine(d, "HEAD")).Where(File.Exists)
            .Any(head => File.ReadAllText(head).Trim() == "ref: " + reference);
    }
}
