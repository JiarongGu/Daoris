using Daoris.Kernel;

namespace Daoris.Map;

public static class MapReport
{
    const int MostTypes = 10;

    /// <summary>What a repository uses and what uses it, each edge with its rung and evidence, what it consumes that nothing (or several) provide, and what was read of it: plain text for an assistant, worked out from what
    /// is kept (no git is asked; one view serves the whole report) and with no machine path in it. A repository never read says so, which is not "nothing found"; one the last refresh could not read says why.</summary>
    public static Task<string> ReportAsync(this RepositoryMap map, RepoId repo, CancellationToken ct)
    {
        var covered = map.Coverage(repo);
        if (covered is null) return Task.FromResult($"{repo.Value} is not analysed yet: what it uses and what uses it are not known");
        var view = map.Viewed();
        var (uses, usedBy) = (view.Edges.Where(e => e.Key.Consumer == repo).ToList(), view.Edges.Where(e => e.Key.Provider == repo).ToList());
        var lines = new List<string>();
        if (covered.Failure is not null) lines.Add($"{repo.Value}: not read: {covered.Failure}");
        if (covered.Moved) lines.Add($"{repo.Value}: the line moved since it was read; a refresh is due");
        lines.AddRange(uses.SelectMany(e => Edge($"{repo.Value} uses {e.Key.Provider.Value}", e)));
        if (uses.Count == 0) lines.Add($"{repo.Value} uses no repository found");
        lines.AddRange(usedBy.SelectMany(e => Edge($"{repo.Value} is used by {e.Key.Consumer.Value}", e)));
        if (usedBy.Count == 0) lines.Add($"{repo.Value} is used by no repository found");
        lines.AddRange(view.Unmatched.Where(h => h.Evidence.Repo == repo).Select(h => $"unmatched: {h.Surface.Kind} {h.Surface.Key} ({h.Evidence.Path}:{h.Evidence.Line})"));
        lines.AddRange(view.Ambiguous.Where(a => a.Consume.Evidence.Repo == repo).Select(a =>
            $"ambiguous: {a.Consume.Surface.Kind} {a.Consume.Surface.Key} ({a.Consume.Evidence.Path}:{a.Consume.Evidence.Line}) is provided by {string.Join(", ", a.Candidates.Select(c => c.Value).Order(StringComparer.Ordinal))}"));
        var readers = string.Join(", ", covered.Readers.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => $"{r.Key} {r.Value}"));
        var types = covered.Unread.OrderByDescending(t => t.Value).ThenBy(t => t.Key, StringComparer.Ordinal).ToList();
        if (covered.Commit.Length > 0)
            lines.Add($"covered at {covered.Commit[..7]}: {(readers.Length == 0 ? "no file read" : readers)}; not understood: "
                + (types.Count == 0 ? "none" : string.Join(", ", types.Take(MostTypes).Select(t => $"{t.Key} {t.Value}")) + (types.Count > MostTypes ? $" and {types.Count - MostTypes} more types" : ""))
                + (covered.Excluded > 0 ? $"; {covered.Excluded} files under excluded paths skipped" : ""));
        lines.AddRange(covered.Unreadable.Select(u => $"unreadable: {u.Path} ({u.Why})"));
        lines.AddRange(covered.Notes.Select(n => $"note: {n.Path}: {n.Why}"));
        return Task.FromResult(string.Join('\n', lines));
    }

    static IEnumerable<string> Edge(string head, Edge e)
    {
        var stale = e.Consumed.Concat(e.Provided).Where(x => x.Stale).Select(x => x.Path).Distinct().ToList();
        var notes = new List<string> { e.Rung.ToString().ToLowerInvariant() };
        if (e.Status == EdgeStatus.Suppressed) notes.Add(e.Evidenced ? "suppressed, still found" : "suppressed");
        if (e.Status == EdgeStatus.PinnedNoEvidence) notes.Add("no evidence now");
        if (e.Status == EdgeStatus.Added) notes.Add("added by a correction");
        if (e.Reason is not null && e.Status != EdgeStatus.Found) notes.Add(e.Reason);
        if (stale.Count > 0) notes.Add($"stale: {string.Join(" and ", stale)} changed since it was read");
        yield return $"{head}: {e.Key.Surface.Kind} {e.Key.Surface.Key} ({string.Join(", ", notes)})";
        if (e.Evidenced) yield return $"  consumed at {Where(e.Consumed)}; provided at {Where(e.Provided)}";
    }

    static string Where(IReadOnlyList<Evidence> evidence) => string.Join(", ", evidence.Select(x => $"{x.Path}:{x.Line} (commit {x.Commit[..7]})"));
}
