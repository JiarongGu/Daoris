using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The cards of a session's rail, chosen and counted from the rows the units published about the line (they name it by Subject): its environment (repository, copy,
/// access, the parts, each again as a line of its own), the actors at work for it, the requirements its delivery run judges, what it has changed and Daoris's own calls, with the chip the bar wears below the rail's width, worded
/// from the same rows. Nothing here judges: a count is of rows' states and figures they carry, and a card nothing reports on says so apart from one that is empty.</summary>
static class SessionRail
{
    static readonly string[] Environment = ["repo", "folder", "access"];
    static readonly string[] Actors = ["reader", "holder", "process"];

    static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    static Text Count(string key, params (string Name, int Value)[] args) => Text.Of(key, args.ToDictionary(a => a.Name, a => N(a.Value)));

    static int Figure(Row row, string name) => row.Figures is { } f && f.TryGetValue(name, out var n) ? n : 0;

    static IEnumerable<string> Ids(IEnumerable<Row> rows) => rows.Select(r => r.Id);

    static DateTimeOffset At(Row row) => row.Since ?? DateTimeOffset.MinValue;

    /// <summary>The rail region and the rows it makes itself (the checks line and the chip with its pieces).</summary>
    public static (Region Region, IReadOnlyList<Row> Extra) Of(string line, IReadOnlyCollection<Row> rows, IReadOnlyList<string> parts)
    {
        var mine = rows.Where(r => r.Subject == line).ToList();
        var partRows = parts.Select(p => rows.FirstOrDefault(r => r.Id == p)).OfType<Row>().ToList();
        IEnumerable<Row> Kind(string kind) => mine.Where(r => r.Kind == kind);
        IEnumerable<Row> Class(string kind, string @class) => Kind(kind).Where(r => r.Class == @class);

        var environment = Kind("fact").Where(r => Environment.Contains(r.Class)).OrderBy(r => Array.IndexOf(Environment, r.Class)).ThenBy(r => r.Id, StringComparer.Ordinal);
        var actors = Kind("reader").Concat(Kind("holder")).Concat(Kind("process")).Where(r => Actors.Contains(r.Kind)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var working = partRows.Concat(actors).Count(r => r.State == RowState.Working);

        // The line's delivery run (the latest) stands for its requirements, in its own order; they are the run card's rows, joined by Subject, never copied.
        var run = Kind("run").OrderByDescending(At).FirstOrDefault();
        var requirements = run is null ? [] : run.Children.Select(c => rows.FirstOrDefault(r => r.Id == c)).OfType<Row>().ToList();
        var done = requirements.Count(r => r.State == RowState.Done);
        var gates = requirements.Where(r => r.Class == "gate").ToList();

        // Daoris's own calls on this line, oldest first: the tools it served and the permission asks (Lines), the requests its questions opened (Work; a run's
        // questions name the run), the route calls (Delivery). The card counts those still open.
        var runs = Kind("run").Select(r => r.Id).ToHashSet();
        var calls = rows.Where(r => r.Kind is "call" or "request" && (r.Subject == line || r.Subject is { } s && runs.Contains(s))).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();

        var copy = Class("fact", "folder").Any();
        var files = Class("change", "file").OrderBy(r => r.Title.Authored, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var added = files.Sum(f => Figure(f, "added"));
        var removed = files.Sum(f => Figure(f, "removed"));
        var checks = gates.Count == 0 ? null : new Row($"rail/checks/{line}", "checks", 1, Count("views.rail.checks", ("done", gates.Count(g => g.State == RowState.Done)), ("total", gates.Count)), null,
            gates.Count > 0 && gates.All(g => g.State == RowState.Done) ? RowState.Done : RowState.Idle, null, null, null, [], new Evidence("measured", At(run!), null), [], Shape.Fact, line);
        var changes = new List<string>([.. Ids(Class("change", "commit").OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)), .. Ids(files)]);
        if (checks is not null) changes.Add(checks.Id);
        changes.AddRange(Ids(Class("fact", "landed")));

        var sections = new[]
        {
            new Section("rail/environment", "views.rail.environment", Ids(environment).ToList(), Draw: Shape.Fact),
            new Section("rail/agents", "views.rail.agents", [.. partRows.Select(p => p.Id), .. Ids(actors)], Count("views.rail.working", ("count", working)), Draw: Shape.Agent),
            new Section("rail/progress", "views.rail.card.progress", Ids(requirements).ToList(), run is null ? null : Count("views.rail.progress", ("done", done), ("total", requirements.Count)), Draw: Shape.Requirement),
            new Section("rail/changes", "views.rail.card.changes", changes, copy ? Count("views.rail.changes", ("added", added), ("removed", removed)) : Text.Of("views.rail.not-reported"), Draw: Shape.Fact),
            new Section("rail/calls", "views.rail.card.calls", Ids(calls).ToList(), Count("views.rail.calls.open", ("count", calls.Count(c => c.State == RowState.Waiting)))),
        };

        // The chip: one piece for each card that has something to say, so the bar can word a card's figure where the rail is closed.
        var chipId = $"rail/chip/{line}";
        var pieces = new List<Row>();
        void Piece(string name, Text text) => pieces.Add(new Row($"{chipId}/{name}", "chip-piece", 1, text, null, RowState.Idle, null, null, null, [], new Evidence("measured", mine.Count == 0 ? DateTimeOffset.UnixEpoch : mine.Max(At), null), [], Shape.Line, line));
        if (run is not null) Piece("progress", Count("views.rail.chip.progress", ("done", done), ("total", requirements.Count)));
        if (copy) Piece("changes", Count("views.rail.chip.changes", ("added", added), ("removed", removed)));
        if (working > 0) Piece("agents", Count("views.rail.chip.agents", ("count", working)));
        var chip = new Row(chipId, "chip", 1, Text.Of("views.rail.chip"), null, working > 0 ? RowState.Working : RowState.Idle, null, null, null, [],
            new Evidence("measured", mine.Count == 0 ? DateTimeOffset.UnixEpoch : mine.Max(At), null), [.. Ids(pieces)], Shape.Line, line);
        return (new Region(Places.Beside, sections, [chip.Id]), [.. (checks is null ? [] : new[] { checks }), chip, .. pieces]);
    }
}
