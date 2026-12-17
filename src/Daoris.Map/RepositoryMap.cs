using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Map;

internal sealed record FileRead(string Path, string Blob, string Reader, int Version, IReadOnlyList<Found> Found,
    string? Failure, IReadOnlyList<string> Notes);

internal sealed record Snapshot(Repository Repository, Covered Coverage, MapDeclaration Declaration, string[] Kinds, FileRead[] Files)
{
    internal IEnumerable<Half> Halves => Files.SelectMany(file => file.Found.Select(f => new Half(f.Side, f.Surface,
        new(Repository.Name, file.Path, f.Line, Coverage.Commit!, file.Blob, file.Reader) { Stale = Coverage.Failure is not null })));
}

/// <summary>One fold over registration, snapshots and configuration facts for Map, Work and Views.
/// An edge is always derived. No query opens a checkout.</summary>
public sealed class RepositoryMap
{
    public static readonly IReadOnlyList<string> StarterKinds = ["package", "api", "schema", "config", "infra"];
    public static readonly IReadOnlySet<string> Watched = new HashSet<string>
        { ConfigurationService.Loaded, ConfigurationService.Changed, MapService.Scanned, MapService.Corrected };
    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
        { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    internal Repository[] Registered { get; private set; } = [];
    internal Dictionary<string, Snapshot> Kept { get; } = [];
    readonly List<Correction> history = [];
    readonly Dictionary<string, MapReport> reports = [];

    public bool Apply(Message message)
    {
        switch (message.Kind)
        {
            case ConfigurationService.Loaded or ConfigurationService.Changed:
                var body = JsonElement.Parse(message.Body);
                if (!body.TryGetProperty("repositories", out var listing)) return false;
                var next = listing.Deserialize<Repository[]>(Wire)!;
                if (Registered.SequenceEqual(next)) return false;
                Registered = next;
                foreach (var name in Kept.Keys.ToArray())
                    if (!next.Contains(Kept[name].Repository)) Kept.Remove(name);
                break;
            case MapService.Scanned:
                foreach (var snapshot in JsonSerializer.Deserialize<Snapshot[]>(message.Body, Wire)!)
                    if (Registered.Contains(snapshot.Repository)) Kept[snapshot.Repository.Name] = snapshot;
                break;
            case MapService.Corrected:
                history.Add(JsonSerializer.Deserialize<Correction>(message.Body, Wire)!);
                break;
            default: return false;
        }
        reports.Clear();
        return true;
    }

    public IEnumerable<string> Repositories => Registered.Select(r => r.Name);
    public Repository Registration(string name) => Registered.First(r => r.Name == name);

    // A missing workspace denotes the unnamed workspace, never a wildcard.
    internal bool InWorkspace(string name, IEnumerable<string> places)
    {
        if (Registered.FirstOrDefault(r => r.Name == name) is not { } repo) return false;
        var workspace = places.FirstOrDefault(p => p.StartsWith(Scope.Workspace("").Name, StringComparison.Ordinal));
        return workspace == (repo.Workspace is null ? null : Scope.Workspace(repo.Workspace).Name);
    }

    public (Covered Coverage, IReadOnlyList<string> Affected)? Impact(string name, string? workspace, string brief) =>
        InWorkspace(name, new Place(workspace).Names) && Full(name, brief) is { } report
            ? (report.Coverage, report.Affected) : null;

    public MapReport? Report(string name, string? brief = null, int page = 0, int locationPage = 0) =>
        Full(name, brief)?.Slice(page, _ => locationPage, includeSurfaces: true);

    public MapReport ForList(string name, int page, Func<EdgeKey, int> locations) =>
        Full(name)!.Slice(page, locations, includeSurfaces: false);

    internal MapReport? Full(string name, string? brief = null)
    {
        if (!reports.TryGetValue(name, out var report))
        {
            if (Registered.FirstOrDefault(r => r.Name == name) is not { } repo) return null;
            Match(Registered.Where(r => r.Workspace == repo.Workspace).ToArray());
            report = reports[name];
        }
        if (brief is null) return report;
        // A full stop ends a sentence. A dot inside a package name joins its parts.
        bool Mentions(Surface surface)
        {
            bool Part(int i, int step) => i >= 0 && i < brief.Length &&
                (char.IsLetterOrDigit(brief[i]) || brief[i] is '_' or '-' or '/' ||
                 (brief[i] == '.' && i + step >= 0 && i + step < brief.Length && char.IsLetterOrDigit(brief[i + step])));
            var key = surface.Key;
            for (int start = 0; brief.IndexOf(key, start, StringComparison.OrdinalIgnoreCase) is var at && at >= 0; start = at + 1)
            {
                int end = at + key.Length;
                if (!Part(at - 1, -1) && !Part(end, 1)) return true;
            }
            return false;
        }
        return Select(report, report.Surfaces.Where(Mentions).ToHashSet());
    }

    static MapReport Select(MapReport report, HashSet<Surface> surfaces)
    {
        var related = report.Uses.Concat(report.UsedBy).Where(edge => edge.Status != EdgeStatus.Suppressed && surfaces.Contains(edge.Key.Surface))
            .Select(edge => edge.Key.Consumer == report.Repository ? edge.Key.Provider : edge.Key.Consumer);
        return report with { Affected = [report.Repository, .. related.Distinct().Order(StringComparer.Ordinal)], Surfaces = [.. surfaces] };
    }

    void Match(Repository[] workspace)
    {
        var names = workspace.Select(r => r.Name).ToHashSet();
        var snapshots = Kept.Values.Where(s => names.Contains(s.Repository.Name)).OrderBy(s => s.Repository.Name, StringComparer.Ordinal).ToArray();
        var halves = snapshots.SelectMany(s => s.Halves).ToArray();
        var (found, unmatched, ambiguous) = Matcher.Match(halves);
        var acts = history.Where(c => names.Contains(c.Edge.Consumer) && names.Contains(c.Edge.Provider)).ToLookup(c => c.Edge);
        var edges = new List<Edge>();
        foreach (var key in found.Keys.Concat(acts.Select(a => a.Key)).Distinct())
        {
            var pairing = found.GetValueOrDefault(key);
            var corrections = acts[key].ToArray();
            var act = corrections.LastOrDefault()?.Act;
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
            edges.Add(new(key, rung, status.Value, pairing?.Consumed ?? [], pairing?.Provided ?? [], corrections));
        }
        var kinds = Kinds(snapshots.Select(s => s.Declaration));
        var uses = edges.ToLookup(e => e.Key.Consumer);
        var usedBy = edges.ToLookup(e => e.Key.Provider);
        var own = halves.ToLookup(h => h.Evidence.Repo);
        foreach (var name in names)
        {
            var coverage = Kept.GetValueOrDefault(name)?.Coverage ?? Empty(name);
            var surfaces = own[name].Select(h => h.Surface).Concat(uses[name].Concat(usedBy[name]).Select(e => e.Key.Surface));
            reports[name] = Select(new(name, coverage, [.. uses[name]], [.. usedBy[name]],
                [.. unmatched.Where(h => h.Evidence.Repo == name)], [.. ambiguous.Where(a => a.Consume.Evidence.Repo == name)],
                [], [], kinds, [.. names.Where(n => n != name)]), surfaces.ToHashSet());
        }
    }

    internal static Covered Empty(string name) => new(name, null, null, new Dictionary<string, int>(), [],
        new Dictionary<string, int>(), 0, [], null);

    internal static string[] Kinds(IEnumerable<MapDeclaration> declarations) =>
        [.. StarterKinds.Concat(declarations.SelectMany(d => d.Kinds)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
}
