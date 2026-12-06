using Daoris.Kernel;

namespace Daoris.Map;

public static class MapReport
{
    const int MostTypes = 10;

    /// <summary>What a repository uses and what uses it, each edge with its rung and evidence, what it consumes that nothing provides, and what was read of it: plain text for an assistant (no machine path is in it).
    /// A repository never read says so, which is not "nothing found".</summary>
    public static async Task<string> ReportAsync(this RepositoryMap map, RepoId repo, CancellationToken ct)
    {
        if (map.Coverage(repo) is not { } covered) return $"{repo.Value} is not analysed yet: what it uses and what uses it are not known";
        var (uses, usedBy, unmatched) = (await map.UsesAsync(repo, ct), await map.UsedByAsync(repo, ct), await map.UnmatchedAsync(repo, ct));
        var lines = new List<string>();
        lines.AddRange(uses.SelectMany(e => Edge($"{repo.Value} uses {e.Key.Provider.Value}", e)));
        if (uses.Count == 0) lines.Add($"{repo.Value} uses no repository found");
        lines.AddRange(usedBy.SelectMany(e => Edge($"{repo.Value} is used by {e.Key.Consumer.Value}", e)));
        if (usedBy.Count == 0) lines.Add($"{repo.Value} is used by no repository found");
        lines.AddRange(unmatched.Select(h => $"unmatched: {h.Surface.Kind} {h.Surface.Key} ({h.Evidence.Path}:{h.Evidence.Line})"));
        var readers = string.Join(", ", covered.Readers.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => $"{r.Key} {r.Value}"));
        var types = covered.Unread.OrderByDescending(t => t.Value).ThenBy(t => t.Key, StringComparer.Ordinal).ToList();
        lines.Add($"covered at {covered.Commit[..7]}: {(readers.Length == 0 ? "no file read" : readers)}; not understood: "
            + (types.Count == 0 ? "none" : string.Join(", ", types.Take(MostTypes).Select(t => $"{t.Key} {t.Value}")) + (types.Count > MostTypes ? $" and {types.Count - MostTypes} more types" : "")));
        lines.AddRange(covered.Unreadable.Select(u => $"unreadable: {u.Path} ({u.Why})"));
        return string.Join('\n', lines);
    }

    static IEnumerable<string> Edge(string head, Edge e)
    {
        var stale = e.Consumed.Concat(e.Provided).Where(x => x.Stale).Select(x => x.Path).Distinct().ToList();
        var notes = new List<string> { e.Rung.ToString().ToLowerInvariant() };
        if (e.Status == EdgeStatus.Suppressed) notes.Add(e.Evidenced ? "suppressed, still found" : "suppressed");
        if (e.Status == EdgeStatus.PinnedNoEvidence) notes.Add("no evidence now");
        if (e.Status == EdgeStatus.Added) notes.Add("added by the owner");
        if (e.Reason is not null && e.Status != EdgeStatus.Found) notes.Add(e.Reason);
        if (stale.Count > 0) notes.Add($"stale: {string.Join(" and ", stale)} changed since it was read");
        yield return $"{head}: {e.Key.Surface.Kind} {e.Key.Surface.Key} ({string.Join(", ", notes)})";
        if (e.Evidenced) yield return $"  consumed at {Where(e.Consumed)}; provided at {Where(e.Provided)}";
    }

    static string Where(IReadOnlyList<Evidence> evidence) => string.Join(", ", evidence.Select(x => $"{x.Path}:{x.Line} (commit {x.Commit[..7]})"));
}
