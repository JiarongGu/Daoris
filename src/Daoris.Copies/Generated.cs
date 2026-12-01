using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>The merge of a candidate into a line where the repository declares some paths generated: at a merge those take the line's copy,
/// so they never conflict, never differ in what a landing is judged by, and the proof of the merge result sees only the line's own. A generated
/// file the candidate adds that the line does not have is dropped at the merge: the line regenerates what it holds, and the candidate's copy
/// is never taken in.</summary>
static class Generated
{
    /// <summary>Merges <paramref name="theirs"/> into <paramref name="tip"/> in memory. Each generated path the two trees differ in is first set,
    /// in a commit made on theirs for the purpose, to the line's copy (or removed where the line has none), so the merge finds it unchanged.</summary>
    public static MergeTreeResult Merge(Repository repo, Commit tip, Commit theirs, PathGlobs generated, DateTimeOffset now)
    {
        var options = new MergeTreeOptions { FindRenames = true };
        if (generated.Count == 0) return repo.ObjectDatabase.MergeCommits(tip, theirs, options);
        var definition = TreeDefinition.From(theirs.Tree);
        var changed = false;
        foreach (var change in repo.Diff.Compare<TreeChanges>(tip.Tree, theirs.Tree).Where(c => generated.Matches(c.Path)))
        {
            if (tip[change.Path] is { } entry) definition.Add(change.Path, entry); else definition.Remove(change.Path);
            changed = true;
        }
        if (!changed) return repo.ObjectDatabase.MergeCommits(tip, theirs, options);
        var who = new Signature("Daoris", "daoris@daoris.invalid", now);
        var taken = repo.ObjectDatabase.CreateCommit(who, who, "the line's copy of the generated paths\n", repo.ObjectDatabase.CreateTree(definition), [theirs], false);
        return repo.ObjectDatabase.MergeCommits(tip, taken, options);
    }

    public static List<string> ConflictPaths(MergeTreeResult merged) =>
        merged.Conflicts.Select(c => (c.Ancestor ?? c.Ours ?? c.Theirs).Path).Distinct().Order().ToList();
}
