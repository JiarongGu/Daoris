using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>Makes a candidate part of a line on the repository's main checkout, through the library in-process: no program starts
/// and no hook runs. It changes the line only when the result can be put on disk too, so a checkout someone is working in, or a
/// line a copy holds, is refused and left as found.</summary>
static class LineMerge
{
    public static string Merge(string mainPath, string candidate, string line, DateTimeOffset now) => SlotGit.Guard(() =>
    {
        using var repo = SlotGit.OpenMain(mainPath);
        if (repo.Branches[line] is not { IsRemote: false } branch)
            throw CopyWords.Refuse($"'{line}' is not a branch of the repository", CopyWords.RefusedRef, ("name", line));
        var tip = branch.Tip;
        var theirs = SlotGit.Resolve(repo, candidate);
        var common = repo.ObjectDatabase.FindMergeBase(tip, theirs)?.Sha;
        if (common == theirs.Sha) return tip.Sha;
        if (HeldByACopy(repo, branch.CanonicalName))
            throw CopyWords.Refuse($"a copy has '{line}' checked out", CopyWords.RefusedLineHeld, ("line", line));

        var result = theirs;
        if (common != tip.Sha)
        {
            var merged = repo.ObjectDatabase.MergeCommits(tip, theirs, new MergeTreeOptions { FindRenames = true });
            if (merged.Status == MergeTreeStatus.Conflicts)
            {
                var paths = string.Join(", ", merged.Conflicts.Select(c => (c.Ancestor ?? c.Ours ?? c.Theirs).Path).Distinct().Order());
                throw CopyWords.Refuse($"the change conflicts with '{line}' in {paths}", CopyWords.RefusedConflict, ("paths", paths));
            }
            var who = new Signature("Daoris", "daoris@daoris.invalid", now);
            result = repo.ObjectDatabase.CreateCommit(who, who, $"merge {theirs.Sha[..8]} into {line}\n", merged.Tree, [tip, theirs], false);
        }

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
        return result.Sha;
    });

    static bool HeldByACopy(Repository repo, string reference)
    {
        var registry = Path.Combine(repo.Info.Path, "worktrees");
        return Directory.Exists(registry) && Directory.GetDirectories(registry).Select(d => Path.Combine(d, "HEAD")).Where(File.Exists)
            .Any(head => File.ReadAllText(head).Trim() == "ref: " + reference);
    }
}
