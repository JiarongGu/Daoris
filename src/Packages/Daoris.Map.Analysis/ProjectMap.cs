namespace Daoris.Map;

/// <summary>Which project of a workspace depends on which, worked out from what was read of each and from what people corrected. Edges are always derived, so
/// neither a reading nor a correction is ever edited. Nothing is read here.</summary>
public sealed class ProjectMap
{
    readonly Dictionary<string, MapReport> reports = [];

    /// <summary>The projects of one workspace, each once. Corrections come in the order they were made, and the last one of an edge holds.</summary>
    public ProjectMap(IEnumerable<ProjectRead> projects, IEnumerable<Correction>? corrections = null)
    {
        var workspace = projects.ToDictionary(p => p.Coverage.Repo);
        var halves = workspace.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => p.Value.Halves).ToArray();
        var (found, unmatched, ambiguous) = Matcher.Match(halves);
        var acts = (corrections ?? []).Where(c => workspace.ContainsKey(c.Edge.Consumer) && workspace.ContainsKey(c.Edge.Provider)).ToLookup(c => c.Edge);
        var edges = new List<Edge>();
        foreach (var key in found.Keys.Concat(acts.Select(a => a.Key)).Distinct())
        {
            var pairing = found.GetValueOrDefault(key);
            var history = acts[key].ToArray();
            var act = history.LastOrDefault()?.Act;
            var status = act switch
            {
                CorrectionAct.Pin => pairing is null ? EdgeStatus.PinnedNoEvidence : EdgeStatus.Pinned,
                CorrectionAct.Add when pairing is null => EdgeStatus.Added,
                _ when pairing is null => (EdgeStatus?)null,
                CorrectionAct.Reject => EdgeStatus.Suppressed,
                _ => EdgeStatus.Found,
            };
            if (status is null) continue;
            var rung = act == CorrectionAct.Pin || pairing is null ? Rung.Pinned : pairing.Rung;
            edges.Add(new(key, rung, status.Value, pairing?.Consumed ?? [], pairing?.Provided ?? [], history));
        }
        var kinds = MapDeclaration.KindsOf(workspace.Values.Select(p => p.Declaration));
        var uses = edges.ToLookup(e => e.Key.Consumer);
        var usedBy = edges.ToLookup(e => e.Key.Provider);
        var own = halves.ToLookup(h => h.Evidence.Repo);
        foreach (var (name, project) in workspace)
        {
            var surfaces = own[name].Select(h => h.Surface).Concat(uses[name].Concat(usedBy[name]).Select(e => e.Key.Surface));
            reports[name] = Select(new(name, project.Coverage, [.. uses[name]], [.. usedBy[name]],
                [.. unmatched.Where(h => h.Evidence.Repo == name)], [.. ambiguous.Where(a => a.Consume.Evidence.Repo == name)],
                [], [], kinds, [.. workspace.Keys.Where(n => n != name)]), surfaces.ToHashSet());
        }
    }

    /// <summary>A project's dependencies, whole, or null for one that is not here. A brief is a text about a change: its surfaces are those it names by their
    /// whole key, and the projects affected are those joined through them.</summary>
    public MapReport? Report(string project, string? brief = null)
    {
        if (reports.GetValueOrDefault(project) is not { } report || brief is null) return reports.GetValueOrDefault(project);
        return Select(report, report.Surfaces.Where(surface => Mentions(brief, surface.Key)).ToHashSet());
    }

    static bool Mentions(string brief, string key)
    {
        // A full stop ends a sentence. A dot inside a package name joins its parts.
        bool Part(int i, int step) => i >= 0 && i < brief.Length &&
            (char.IsLetterOrDigit(brief[i]) || brief[i] is '_' or '-' or '/' ||
             (brief[i] == '.' && i + step >= 0 && i + step < brief.Length && char.IsLetterOrDigit(brief[i + step])));
        for (int start = 0; brief.IndexOf(key, start, StringComparison.OrdinalIgnoreCase) is var at && at >= 0; start = at + 1)
            if (!Part(at - 1, -1) && !Part(at + key.Length, 1)) return true;
        return false;
    }

    static MapReport Select(MapReport report, HashSet<Surface> surfaces)
    {
        var related = report.SelectedEdges(surfaces)
            .Select(edge => edge.Key.Consumer == report.Repository ? edge.Key.Provider : edge.Key.Consumer);
        return report with { Affected = [report.Repository, .. related.Distinct().Order(StringComparer.Ordinal)], Surfaces = [.. surfaces] };
    }
}
