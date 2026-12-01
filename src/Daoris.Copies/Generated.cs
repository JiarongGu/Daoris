using System.Text.RegularExpressions;
using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>The merge of a candidate into a line where the repository declares some paths generated: at a merge those take the line's copy,
/// so they never conflict, never differ in what a landing is judged by, and the proof of the merge result sees only the line's own.
/// A pattern with no `/` names a file at any depth; otherwise it is anchored at the top; `*` stops at a `/`, `**` does not, `?` is one character.</summary>
static class Generated
{
    public static bool Matches(IReadOnlyList<string> patterns, string path) => patterns.Any(p => ToRegex(p).IsMatch(path));

    static Regex ToRegex(string pattern)
    {
        var body = new System.Text.StringBuilder(pattern.Contains('/') ? "^" : "^(.*/)?");
        for (var i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*') { body.Append(".*"); i++; }
            else if (pattern[i] == '*') body.Append("[^/]*");
            else if (pattern[i] == '?') body.Append("[^/]");
            else body.Append(Regex.Escape(pattern[i].ToString()));
        }
        return new Regex(body.Append('$').ToString(), RegexOptions.CultureInvariant);
    }

    /// <summary>Merges <paramref name="theirs"/> into <paramref name="tip"/> in memory. Each generated path the two trees differ in is first set,
    /// in a commit made on theirs for the purpose, to the line's copy (or removed where the line has none), so the merge finds it unchanged.</summary>
    public static MergeTreeResult Merge(Repository repo, Commit tip, Commit theirs, IReadOnlyList<string> generated, DateTimeOffset now)
    {
        var options = new MergeTreeOptions { FindRenames = true };
        if (generated.Count == 0) return repo.ObjectDatabase.MergeCommits(tip, theirs, options);
        var definition = TreeDefinition.From(theirs.Tree);
        var changed = false;
        foreach (var change in repo.Diff.Compare<TreeChanges>(tip.Tree, theirs.Tree).Where(c => Matches(generated, c.Path)))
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
