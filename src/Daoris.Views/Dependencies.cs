using Daoris.Kernel;
using Daoris.Map;
using Daoris.Runtime;
using Daoris.Work;

namespace Daoris.Views;

public sealed record Location(string Repo, string Path, int Line, string Commit, string Blob, string Source, Words Freshness)
{
    internal static Location Of(Map.Evidence e) =>
        new(e.Repo, e.Path, e.Line, e.Commit, e.Blob, e.Source, new(e.Stale ? "map.stale" : "map.fresh"));
}

public sealed record Decision(Words Action, Words Author, string Reason);
public sealed record Dependency(string Id, EdgeKey Edge, Words Rung, Words Freshness,
    IReadOnlyList<Location> Consumed, IReadOnlyList<Location> Provided, IReadOnlyList<Decision> History,
    int LocationPage, int LocationPages);
public sealed record Unresolved(Surface Surface, Location Location, IReadOnlyList<string> Candidates);
public sealed record Dependencies(Covered Coverage, IReadOnlyList<string> Uses, IReadOnlyList<string> UsedBy,
    IReadOnlyList<Unresolved> Unmatched, IReadOnlyList<Unresolved> Ambiguous,
    IReadOnlyList<string> Providers, IReadOnlyList<string> Kinds, int Page, int Pages);
public sealed record DraftImpact(IReadOnlyList<string> Affected, Words Coverage, string? Failure);
public sealed record BoardImpact(IReadOnlyList<string> Affected, Covered Coverage, IReadOnlyList<Dependency> Edges,
    int Page, int Pages)
{
    public Words Status => MapRows.Status(Coverage);
    internal long Version { get; init; }
}

/// <summary>Fold at record speed. Project only the latest snapshot on a Home paint.</summary>
sealed class MapRows
{
    readonly RepositoryMap map = new();
    List<Row>? rows;
    bool detailed;
    IReadOnlyDictionary<string, int>? shown;
    long version, seq;
    DateTimeOffset at;

    public bool Apply(Read read)
    {
        if (!map.Apply(read.Message.Message)) return false;
        (version, seq, at) = (Math.Max(read.Pos, version + 1), read.Message.Seq, read.Message.At);
        rows = null;
        return true;
    }

    // Going between a registration and its full map changes the same row even without a new fact.
    public List<Row> Rows(IReadOnlyDictionary<string, int>? pages, bool details)
    {
        if (!details) pages = null;
        if (details != detailed || !new HashSet<KeyValuePair<string, int>>(shown ?? none).SetEquals(pages ?? none))
            (rows, shown, detailed, version) = (null, pages, details, version + 1);
        return rows ??= Build(details);
    }

    // What a press may do rests on the whole map, also where no open place shows it, as from the console.
    public List<Row> Unshown() => Build(details: true);
    static readonly Dictionary<string, int> none = [];

    static Words Label<T>(T value) where T : struct, Enum =>
        new("map." + System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
    int Page(string id) => shown?.GetValueOrDefault(id) ?? 0;

    static string Id(string group, EdgeKey key) =>
        $"{group}/{key.Consumer}/{key.Provider}/{Uri.EscapeDataString(key.Surface.Kind)}/{Uri.EscapeDataString(key.Surface.Key)}";

    static Dependency Evidence(string group, Edge edge) =>
        new(Id(group, edge.Key), edge.Key, Label(edge.Rung), new(!edge.HasEvidence ? "map.noEvidence" : edge.Stale ? "map.stale" : "map.fresh"),
            [.. edge.Consumed.Select(Location.Of)], [.. edge.Provided.Select(Location.Of)],
            [.. edge.History.Select(h => new Decision(Label(h.Act), Words.Author(Entry.Message, h.By, h.Seat), h.Reason))],
            edge.LocationPage, edge.LocationPages);

    internal static Words Status(Covered coverage) => Status(coverage.Analysed, coverage.Failure);
    internal static Words Status(bool analysed, string? failure) =>
        new(failure is not null ? "map.failed" : analysed ? "map.analysed" : "map.pending");

    public DraftImpact? Preview(string repository, string? workspace, string brief)
    {
        var report = map.Impact(repository, workspace, brief);
        return report is null ? null : new(report.Affected, Status(report.Coverage), report.Coverage.Failure);
    }

    public BoardImpact? Impact(BoardItem task, BoardImpact? prior)
    {
        if (task.Plain) return null;
        if (prior?.Version == version) return prior;
        var id = $"impact/{task.Id}";
        var report = map.Impact(task.Repository, task.Workspace, Grounds.Assignment(task).Text)
            ?.EvidencePage(Page(id), key => Page(Id(id, key)));
        return report is null ? null : new(report.Affected, report.Coverage, [.. report.Uses.Select(e => Evidence(id, e))], report.Page, report.Pages)
            { Version = version };
    }

    List<Row> Build(bool details)
    {
        List<Row> result = [];
        List<string> repositories = [];
        foreach (var name in map.Repositories)
        {
            var id = $"map/{name}";
            var registration = new Row(id, "repository", version, new("map.title"), at, at, new(seq))
                { Text = name, Repository = map.Registration(name) };
            if (!details)
            {
                result.Add(registration);
                continue;
            }
            var report = map.ForList(name, Page(id), key => Page(Id(id, key)));
            repositories.Add(id);
            string End(Edge edge)
            {
                var key = edge.Key;
                var other = name == key.Consumer ? key.Provider : key.Consumer;
                var data = Evidence(id, edge);
                result.Add(new(data.Id, "dependency", version, new("map.title"), at, at, new(seq))
                {
                    Text = other, State = edge.Status is EdgeStatus.Pinned or EdgeStatus.Found ? null : Label(edge.Status),
                    Acts = [.. edge.Actions()],
                    Dependency = data,
                });
                return data.Id;
            }
            var coverage = report.Coverage;
            var list = new Dependencies(coverage, [.. report.Uses.Select(End)], [.. report.UsedBy.Select(End)],
                [.. report.Unmatched.Select(h => new Unresolved(h.Surface, Location.Of(h.Evidence), []))],
                [.. report.Ambiguous.Select(a => new Unresolved(a.Consume.Surface, Location.Of(a.Consume.Evidence), a.Candidates))],
                report.Others, report.Kinds, report.Page, report.Pages);
            result.Add(registration with
            {
                Dependencies = list, Children = [.. list.Uses, .. list.UsedBy],
                State = Status(coverage),
                Acts = list.Providers.Count == 0 ? ["refresh"] : ["refresh", "add"],
            });
        }
        if (repositories.Count != 0) result.Add(new("map", "map", version, new("map.title"), at, at, new(seq)) { Children = repositories });
        return result;
    }
}
