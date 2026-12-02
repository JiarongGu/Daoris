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
    public const string BriefFile = "AGENTS.md";

    public static (Candidate Candidate, IReadOnlyList<string> Paths) Describe(string mainPath, string line, string commit)
    {
        using var repo = new Repository(mainPath);
        var (theirs, patch) = Against(repo, line, commit, 0);
        var text = new StringBuilder();
        foreach (var entry in patch.OrderBy(e => e.Path, StringComparer.Ordinal))
        {
            text.Append($"{entry.Status} {entry.OldPath} {entry.Path} {entry.Mode}\n");
            if (entry.IsBinaryComparison) { text.Append(entry.Oid.Sha).Append('\n'); continue; }
            foreach (var row in entry.Patch.Split('\n').Where(l => l.Length > 0 && l[0] is '+' or '-' && !l.StartsWith("+++") && !l.StartsWith("---")))
                text.Append(row[0]).Append(string.Concat(row.Skip(1).Where(c => !char.IsWhiteSpace(c)))).Append('\n');
        }
        var change = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        return (new Candidate(theirs.Sha, theirs.Tree.Sha, change), [.. patch.SelectMany(e => new[] { e.Path, e.OldPath }).Distinct().Order(StringComparer.Ordinal)]);
    }

    /// <summary>The change as a reader sees it: the patch against where the commit left the line, cut at <paramref name="max"/> characters.</summary>
    public static string Patch(string mainPath, string line, string commit, int max)
    {
        using var repo = new Repository(mainPath);
        var text = Against(repo, line, commit, 3).Patch.Content;
        return text.Length <= max ? text : text[..max] + $"\n[the change goes on for {text.Length - max} more characters]\n";
    }

    /// <summary>The repository's brief as the line holds it, not as the candidate would have it: a branch cannot rewrite what judges it.</summary>
    public static string Brief(string mainPath, string line, int max)
    {
        using var repo = new Repository(mainPath);
        var text = (repo.Lookup<Commit>($"{line}^{{commit}}")?[BriefFile]?.Target as Blob)?.GetContentText().Trim() ?? "";
        return text.Length <= max ? text : text[..max];
    }

    static (Commit Theirs, Patch Patch) Against(Repository repo, string line, string commit, int context)
    {
        var theirs = repo.Lookup<Commit>($"{commit}^{{commit}}") ?? throw new ArgumentException($"'{commit}' names no commit", nameof(commit));
        var tip = repo.Lookup<Commit>($"{line}^{{commit}}") ?? throw new ArgumentException($"line '{line}' names no commit", nameof(line));
        var common = repo.ObjectDatabase.FindMergeBase(tip, theirs);
        return (theirs, repo.Diff.Compare<Patch>(common?.Tree, theirs.Tree, new CompareOptions { ContextLines = context }));
    }
}
