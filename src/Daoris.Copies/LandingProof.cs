using Daoris.Kernel;
using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>Is a change on a line, by content: ancestry first, then a merge of the candidate into the line in memory. Landed when
/// the result is the line's own tree (generated paths taking the line's copy), not landed when it differs, unknown (with the conflict paths) on a conflict. A repository the
/// library cannot be trusted with, and any fault, answers unknown with its reason; nothing escapes.</summary>
static class LandingProof
{
    public static Proof Read(string path, string candidate, string line, PathGlobs generated, DateTimeOffset now)
    {
        var tip = "";
        try
        {
            using var repo = new Repository(path);
            if (Refusal(repo) is { } refused) return Unknown(refused, tip);
            if (repo.Lookup<Commit>($"{line}^{{commit}}") is not { } lineCommit) return Unknown($"line '{line}' names no commit", tip);
            tip = lineCommit.Sha;
            if (repo.Lookup<Commit>($"{candidate}^{{commit}}") is not { } candidateCommit)
                return Unknown($"'{candidate}' names no commit", tip);

            if (repo.ObjectDatabase.FindMergeBase(lineCommit, candidateCommit)?.Sha == candidateCommit.Sha)
                return new Proof(Landing.Landed, "ancestor", tip, []);

            var merged = Generated.Merge(repo, lineCommit, candidateCommit, generated, now);
            if (merged.Status == MergeTreeStatus.Conflicts)
            {
                var paths = Generated.ConflictPaths(merged);
                return new Proof(Landing.Unknown, "conflict", tip, paths);
            }
            return merged.Tree.Sha == lineCommit.Tree.Sha
                ? new Proof(Landing.Landed, "content", tip, [])
                : new Proof(Landing.NotLanded, "content", tip, []);
        }
        catch (Exception e)
        {
            return Unknown($"read failed: {e.Message}", tip);
        }
    }

    /// <summary>What the library cannot read faithfully: another object format, replaced objects, grafts, extensions it does not know.</summary>
    internal static string? Refusal(Repository repo)
    {
        if (repo.Config.Get<string>("extensions.objectformat")?.Value is { } format && format != "sha1")
            return $"object format {format} is not supported";
        var odd = repo.Config.Where(e => e.Key.StartsWith("extensions.", StringComparison.OrdinalIgnoreCase)
            && e.Key != "extensions.objectformat" && e.Key != "extensions.worktreeconfig").Select(e => e.Key).FirstOrDefault();
        if (odd is not null) return $"config {odd} is not supported";
        if (repo.Refs.Any(r => r?.CanonicalName.StartsWith("refs/replace/", StringComparison.Ordinal) == true)) return "replace refs are present";   // a ref deleted between the listing and its read is none
        if (File.Exists(Path.Combine(repo.Info.Path, "info", "grafts"))) return "grafts are present";
        return null;
    }

    static Proof Unknown(string how, string tip) => new(Landing.Unknown, how, tip, []);
}
