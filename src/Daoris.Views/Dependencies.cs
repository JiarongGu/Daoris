using Daoris.Kernel;
using Daoris.Map;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record Location(string Repo, string Path, int Line, string Commit, string Blob, string Source, Words Freshness)
{
    internal static Location Of(Map.Evidence e) =>
        new(e.Repo, e.Path, e.Line, e.Commit, e.Blob, e.Source, new(e.Stale ? "map.stale" : "map.fresh"));
}

public sealed record Decision(Words Action, Words Author, string Reason);
public sealed record Dependency(EdgeKey Edge, Words Rung, Words Freshness,
    IReadOnlyList<Location> Consumed, IReadOnlyList<Location> Provided, IReadOnlyList<Decision> History,
    int LocationPage, int LocationPages);
public sealed record Unresolved(Surface Surface, Location Location, IReadOnlyList<string> Candidates);
public sealed record Dependencies(Covered Coverage, IReadOnlyList<string> Uses, IReadOnlyList<string> UsedBy,
    IReadOnlyList<Unresolved> Unmatched, IReadOnlyList<Unresolved> Ambiguous,
    IReadOnlyList<string> Providers, IReadOnlyList<string> Kinds, int Page, int Pages);

/// <summary>Fold at record speed. Project only the latest snapshot on a Home paint.</summary>
sealed class MapRows
{
    readonly RepositoryMap map = new();
    List<Row>? rows;
    IReadOnlyDictionary<string, int>? shown;
    long version, seq;
    DateTimeOffset at;

    public bool Apply(Read read)
    {
        if (!map.Apply(read.Message.Message)) return false;
        (version, seq, at) = (read.Pos, read.Message.Seq, read.Message.At);
        rows = null;
        return true;
    }

    public List<Row> Rows(IReadOnlyDictionary<string, int>? pages)
    {
        if (shown != pages) rows = null;
        shown = pages;
        return rows ??= Build();
    }

    List<Row> Build()
    {
        List<Row> result = [];
        List<string> repositories = [];
        static Words Label<T>(T value) where T : struct, Enum =>
            new("map." + System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
        int Page(string id) => shown?.GetValueOrDefault(id) ?? 0;
        foreach (var name in map.Repositories)
        {
            var id = $"map/{name}";
            string Id(EdgeKey key) =>
                $"{id}/{key.Consumer}/{key.Provider}/{Uri.EscapeDataString(key.Surface.Kind)}/{Uri.EscapeDataString(key.Surface.Key)}";
            var report = map.ForList(name, Page(id), key => Page(Id(key)));
            repositories.Add(id);
            string End(Edge edge)
            {
                var key = edge.Key;
                var other = name == key.Consumer ? key.Provider : key.Consumer;
                var row = Id(key);
                var history = edge.History.Select(h => new Decision(Label(h.Act), Words.Author(Entry.Message, h.By), h.Reason));
                result.Add(new(row, "dependency", version, new("map.title"), at, at, new(seq))
                {
                    Text = other, State = edge.Status is EdgeStatus.Pinned or EdgeStatus.Found ? null : Label(edge.Status),
                    Acts = [.. edge.Actions()],
                    Dependency = new(key, Label(edge.Rung), new(!edge.HasEvidence ? "map.noEvidence" : edge.Stale ? "map.stale" : "map.fresh"),
                        [.. edge.Consumed.Select(Location.Of)], [.. edge.Provided.Select(Location.Of)], [.. history],
                        edge.LocationPage, edge.LocationPages),
                });
                return row;
            }
            var coverage = report.Coverage;
            var list = new Dependencies(coverage, [.. report.Uses.Select(End)], [.. report.UsedBy.Select(End)],
                [.. report.Unmatched.Select(h => new Unresolved(h.Surface, Location.Of(h.Evidence), []))],
                [.. report.Ambiguous.Select(a => new Unresolved(a.Consume.Surface, Location.Of(a.Consume.Evidence), a.Candidates))],
                report.Others, report.Kinds, report.Page, report.Pages);
            result.Add(new(id, "repository", version, new("map.title"), at, at, new(seq))
            {
                Text = name, Repository = map.Registration(name), Dependencies = list, Children = [.. list.Uses, .. list.UsedBy],
                State = new(coverage.Failure is not null ? "map.failed" : coverage.Commit is null ? "map.pending" : "map.analysed"),
                Acts = list.Providers.Count == 0 ? ["refresh"] : ["refresh", "add"],
            });
        }
        if (repositories.Count != 0) result.Add(new("map", "map", version, new("map.title"), at, at, new(seq)) { Children = repositories });
        return result;
    }
}
