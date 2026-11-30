using System.Security.Cryptography;
using System.Text;
using LibGit2Sharp;

namespace Daoris.Delivery;

/// <summary>Reads a commit as a candidate, in-process through the library: its tree, and its change, the patch id against the line.
/// The change is what the commit adds to where it left the line, as git's patch id reads it: file names and the lines added and
/// removed with the spaces ignored, no context and no line numbers, so a replay on a moved line that applies cleanly is the same
/// change and one that was resolved by hand is not.</summary>
static class Candidates
{
    public static Candidate Describe(string mainPath, string line, string commit)
    {
        using var repo = new Repository(mainPath);
        var theirs = repo.Lookup<Commit>($"{commit}^{{commit}}") ?? throw new ArgumentException($"'{commit}' names no commit", nameof(commit));
        var tip = repo.Lookup<Commit>($"{line}^{{commit}}") ?? throw new ArgumentException($"line '{line}' names no commit", nameof(line));
        var common = repo.ObjectDatabase.FindMergeBase(tip, theirs);
        var patch = repo.Diff.Compare<Patch>(common?.Tree, theirs.Tree, new CompareOptions { ContextLines = 0 });

        var text = new StringBuilder();
        foreach (var entry in patch.OrderBy(e => e.Path, StringComparer.Ordinal))
        {
            text.Append($"{entry.Status} {entry.OldPath} {entry.Path} {entry.Mode}\n");
            if (entry.IsBinaryComparison) { text.Append(entry.Oid.Sha).Append('\n'); continue; }
            foreach (var row in entry.Patch.Split('\n').Where(l => l.Length > 0 && l[0] is '+' or '-' && !l.StartsWith("+++") && !l.StartsWith("---")))
                text.Append(row[0]).Append(string.Concat(row.Skip(1).Where(c => !char.IsWhiteSpace(c)))).Append('\n');
        }
        return new Candidate(theirs.Sha, theirs.Tree.Sha, Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(text.ToString()))));
    }
}
