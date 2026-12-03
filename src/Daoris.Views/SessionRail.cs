using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The cards of a session's rail, chosen and counted from the rows the units published about the line (they name it by Subject): its environment (repository, copy,
/// access, the parts, each again as a line of its own), the actors at work for it, the requirements its landing judges, what it has changed and Daoris's own calls, with the chip the bar wears below the rail's width, worded
/// from the same rows. Nothing here judges: a count is of rows' states and figures they carry, and a card nothing reports on says so apart from one that is empty.</summary>
static class SessionRail
{
    static readonly string[] Environment = ["repo", "folder", "access"];
    static readonly string[] Actors = ["reader", "holder", "process"];

    /// <summary>How many of a line's calls its card holds, the newest; and how many of its parts the Context, MCP and Usage cards hold, the newest.</summary>
    const int CallsShown = 50, PartsShown = 10;

    static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

    static Text Count(string key, params (string Name, long Value)[] args) => Text.Of(key, args.ToDictionary(a => a.Name, a => N(a.Value)));

    static long Figure(Row row, string name) => row.Figures is { } f && f.TryGetValue(name, out var n) ? n : 0;

    static IEnumerable<string> Ids(IEnumerable<Row> rows) => rows.Select(r => r.Id);

    static DateTimeOffset At(Row row) => row.Since ?? DateTimeOffset.MinValue;

    /// <summary>What one line stands at for the rail's Progress and Changes cards: its landing (the latest) standing for its requirements in the landing's own order (the landing card's rows,
    /// joined by Subject, never copied), the commits and files it changed and the checks line that counts the checks of the tree alone. The session's rail and an ask's, by repository, read it alike.</summary>
    internal sealed record Standing(Row? Landing, IReadOnlyList<Row> Requirements, int Done, bool Copy, IReadOnlyList<Row> Files, long Added, long Removed, Row? Checks, List<string> Changes, bool Landed);

    /// <summary>What the Changes card says over its rows: the figures where a copy reports (a held one, or a landed line's once its copy is returned); a line that
    /// landed with its copy still held, that they are read once it is returned; else that nothing reports them.</summary>
    static Text ChangesSaid(IReadOnlyList<Standing> stands) => stands.Any(s => s.Copy) ? Count("views.rail.changes", ("added", stands.Sum(s => s.Added)), ("removed", stands.Sum(s => s.Removed)))
        : Text.Of(stands.Any(s => s.Landed) ? "views.rail.changes.landing" : "views.rail.not-reported");

    internal static Standing Stand(string line, IReadOnlyCollection<Row> rows)
    {
        var mine = rows.Where(r => r.Subject == line).ToList();
        IEnumerable<Row> Kind(string kind) => mine.Where(r => r.Kind == kind);
        IEnumerable<Row> Class(string kind, string @class) => Kind(kind).Where(r => r.Class == @class);
        var landing = Kind("landing").OrderByDescending(At).FirstOrDefault();
        var requirements = landing is null ? [] : landing.Children.Select(c => rows.FirstOrDefault(r => r.Id == c)).OfType<Row>().ToList();
        var measured = requirements.Where(r => r.Class == "check").ToList();
        var copy = Class("fact", "folder").Any() || Kind("change").Any();   // a held copy reports its changes; a landed line, its commit's
        var files = Class("change", "file").OrderBy(r => r.Title.Authored, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var checks = measured.Count == 0 ? null : new Row($"rail/checks/{line}", "checks", 1, Count("views.rail.checks", ("done", measured.Count(g => g.State == RowState.Done)), ("total", measured.Count)), null,
            measured.All(g => g.State == RowState.Done) ? RowState.Done : RowState.Idle, null, null, null, [], new Evidence("measured", At(landing!), null), [], Shape.Fact, line);
        var changes = new List<string>([.. Ids(Class("change", "commit").OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)), .. Ids(files)]);
        if (checks is not null) changes.Add(checks.Id);
        changes.AddRange(Ids(Class("fact", "landed")));
        return new(landing, requirements, requirements.Count(r => r.State == RowState.Done), copy, files, files.Sum(f => Figure(f, "added")), files.Sum(f => Figure(f, "removed")), checks, changes,
            Class("fact", "landed").Any());
    }

    /// <summary>The rail of an ask's page: the Progress and Changes cards, one pair for each repository (in its order), each figured from the sessions in that repository alone, plus the checks lines.</summary>
    public static (Region Region, IReadOnlyList<Row> Extra) OfAsk(IEnumerable<IGrouping<string, string>> sessions, IReadOnlyCollection<Row> rows)
    {
        var sections = new List<Section>();
        var extra = new List<Row>();
        foreach (var repo in sessions.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var stands = repo.Select(line => Stand(line, rows)).ToList();
            var args = new Dictionary<string, string> { ["repo"] = repo.Key };
            var requirements = stands.SelectMany(s => s.Requirements).ToList();
            sections.Add(new Section($"rail/progress/{repo.Key}", "views.ask.rail.progress", Ids(requirements).ToList(), stands.Any(s => s.Landing is not null) ? Count("views.rail.progress", ("done", stands.Sum(s => s.Done)), ("total", requirements.Count)) : null, Draw: Shape.Requirement, Args: args));
            sections.Add(new Section($"rail/changes/{repo.Key}", "views.ask.rail.changes", [.. stands.SelectMany(s => s.Changes)], ChangesSaid(stands), Draw: Shape.Fact, Args: args));
            extra.AddRange(stands.Select(s => s.Checks).OfType<Row>());
        }
        return (new Region(Places.Beside, sections, [], "views.place.ask"), extra);
    }

    /// <summary>The rail region and the rows it makes itself (the checks line and the chip with its pieces).</summary>
    public static (Region Region, IReadOnlyList<Row> Extra) Of(string line, IReadOnlyCollection<Row> rows, IReadOnlyList<string> parts)
    {
        var mine = rows.Where(r => r.Subject == line).ToList();
        var partRows = parts.Select(p => rows.FirstOrDefault(r => r.Id == p)).OfType<Row>().ToList();
        IEnumerable<Row> Kind(string kind) => mine.Where(r => r.Kind == kind);

        var environment = Kind("fact").Where(r => Environment.Contains(r.Class)).OrderBy(r => Array.IndexOf(Environment, r.Class)).ThenBy(r => r.Id, StringComparer.Ordinal);
        var actors = Kind("reader").Concat(Kind("holder")).Concat(Kind("process")).Where(r => Actors.Contains(r.Kind)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var working = partRows.Concat(actors).Count(r => r.State == RowState.Working);

        var stand = Stand(line, rows);
        var (landing, requirements, done, checks, changes) = (stand.Landing, stand.Requirements, stand.Done, stand.Checks, stand.Changes);

        // Daoris's own calls on this line, oldest first: the tools it served and the permission asks (Lines), the requests its questions opened (Work; a landing's
        // questions name the landing), the route calls (Delivery). A call stands once, the requests it holds under it (a request of class `call` is a call's, so where
        // that call is no longer shown it is counted with it, not again); the card holds the newest fifty and says how many came before them, the line's own count
        // of the calls it no longer shows among them, and how many of the questions about the line Work no longer shows. It counts those still open.
        var landings = Kind("landing").Select(r => r.Id).ToHashSet();
        var about = rows.Where(r => r.Kind is "call" or "request" && (r.Subject == line || r.Subject is { } s && landings.Contains(s))).ToList();
        var held = about.SelectMany(r => r.Children).ToHashSet();
        var calls = about.Where(r => !held.Contains(r.Id) && r is not { Kind: "request", Class: "call" }).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var shown = calls.TakeLast(CallsShown).ToList();
        var before = calls.Count - shown.Count + Kind("line").Sum(r => Figure(r, "calls-earlier"));
        Row? Earlier(string what, string key, long count) => count == 0 ? null : new Row($"rail/{what}/earlier/{line}", "earlier", 1, Count(key, ("count", count)), null, RowState.Idle, null, null, null, [],
            new Evidence("measured", mine.Count == 0 ? DateTimeOffset.UnixEpoch : mine.Max(At), null), [], Shape.Fact, line);
        var earlier = Earlier("calls", "views.rail.calls.earlier", before);
        var asked = Earlier("questions", "views.questions.earlier", Kind("line").Sum(r => Figure(r, "questions-earlier")));

        // What each part's agent reports, a row a part (Lines states the figures and words them): the context, the servers Daoris gave (under each part's row) with
        // one line for the agent's own, the tokens, and the windows of the accounts the line ran on (Agents' rows under each account, each account's line ahead of
        // its windows). Each card holds the newest ten parts and says how many came before; where its newest part gives no figure, the card says what that row says.
        var asOf = new Evidence("measured", mine.Count == 0 ? DateTimeOffset.UnixEpoch : mine.Max(At), null);
        var extra = new List<Row>();
        List<Row> Parts(string kind)
        {
            var all = Kind(kind).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
            if (all.Count > PartsShown)
                extra.Add(new Row($"rail/{kind}/earlier/{line}", "earlier", 1, Count("views.rail.parts.earlier", ("count", all.Count - PartsShown)), null, RowState.Idle, null, null, null, [], asOf, [], Shape.Fact, line));
            return all;
        }
        IReadOnlyList<string> Held(string kind, IReadOnlyList<Row> all) =>
            [.. all.Count > PartsShown ? new[] { $"rail/{kind}/earlier/{line}" } : [], .. Ids(all.TakeLast(PartsShown))];
        Text Said(Row? newest, Text figure) => newest is null ? Text.Of("views.rail.not-reported") : newest.Figures is null ? newest.Detail ?? Text.Of("views.rail.not-reported") : figure;
        var context = Parts("context");
        var mcp = Parts("mcp");
        var servers = Kind("server").Select(r => r.Title.Authored ?? r.Id).Distinct(StringComparer.Ordinal).Count();
        var own = new Row($"rail/mcp/own/{line}", "fact", 1, Text.Of("views.rail.mcp.own"), null, RowState.Idle, null, null, null, [], asOf, [], Shape.Fact, line);
        var usage = Parts("usage");
        var accounts = Kind("fact").Where(r => r.Class == "account").OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)
            .Select(f => (Fact: f, Account: rows.FirstOrDefault(r => r.Id == f.Children.FirstOrDefault()))).Where(a => a.Account is not null).ToList();
        IEnumerable<Row> Windows(Row account) => account.Children.Select(c => rows.FirstOrDefault(r => r.Id == c)).OfType<Row>().Where(r => r.Kind == "window");
        var spent = usage.Sum(u => Figure(u, "input") + Figure(u, "cached") + Figure(u, "output"));
        var fullest = accounts.Count == 0 ? null : Windows(accounts[^1].Account!).MaxBy(w => Figure(w, "share"));
        var ring = fullest is null ? null : new Row($"ring/{line}", "ring", 1, Count("views.ring", ("share", Figure(fullest, "share"))), fullest.Title, fullest.State, null, null, fullest.Deadline, [],
            fullest.Evidence, ["rail/usage"], Shape.Line, line, Figures: new Dictionary<string, long> { ["share"] = Figure(fullest, "share") });

        var sections = new[]
        {
            new Section("rail/environment", "views.rail.environment", Ids(environment).ToList(), Draw: Shape.Fact),
            new Section("rail/agents", "views.rail.agents", [.. partRows.Select(p => p.Id), .. Ids(actors)], Count("views.rail.working", ("count", working)), Draw: Shape.Agent),
            new Section("rail/progress", "views.rail.card.progress", Ids(requirements).ToList(), landing is null ? null : Count("views.rail.progress", ("done", done), ("total", requirements.Count)), Draw: Shape.Requirement),
            new Section("rail/changes", "views.rail.card.changes", changes, ChangesSaid([stand]), Draw: Shape.Fact),
            new Section("rail/calls", "views.rail.card.calls", [.. Ids(new[] { earlier, asked }.OfType<Row>()), .. Ids(shown)], Count("views.rail.calls.open", ("count", calls.Count(c => c.State == RowState.Waiting)))),
            new Section("rail/context", "views.rail.card.context", Held("context", context), Said(context.LastOrDefault(), Count("views.rail.context", ("share", context.Count == 0 ? 0 : Figure(context[^1], "share")))), Draw: Shape.Fact),
            new Section("rail/mcp", "views.rail.card.mcp", [.. Held("mcp", mcp), .. partRows.Count == 0 ? [] : new[] { own.Id }], Said(mcp.LastOrDefault(), Count("views.rail.mcp", ("count", servers))), Draw: Shape.Fact),
            new Section("rail/usage", "views.rail.card.usage", [.. Held("usage", usage), .. accounts.SelectMany(a => Ids(Windows(a.Account!)).Prepend(a.Fact.Id))], usage.Any(u => u.Figures is not null)
                ? Text.Of("views.rail.tokens", new Dictionary<string, string> { ["total"] = spent.ToString("N0", CultureInfo.InvariantCulture) }) : Text.Of("views.rail.not-reported"), Draw: Shape.Fact),
        };

        // The chip: one piece for each card that has something to say, so the bar can word a card's figure where the rail is closed.
        var chipId = $"rail/chip/{line}";
        var pieces = new List<Row>();
        void Piece(string name, Text text) => pieces.Add(new Row($"{chipId}/{name}", "chip-piece", 1, text, null, RowState.Idle, null, null, null, [], new Evidence("measured", mine.Count == 0 ? DateTimeOffset.UnixEpoch : mine.Max(At), null), [], Shape.Line, line));
        if (landing is not null) Piece("progress", Count("views.rail.chip.progress", ("done", done), ("total", requirements.Count)));
        if (stand.Copy) Piece("changes", Count("views.rail.chip.changes", ("added", stand.Added), ("removed", stand.Removed)));
        if (working > 0) Piece("agents", Count("views.rail.chip.agents", ("count", working)));
        var chip = new Row(chipId, "chip", 1, Text.Of("views.rail.chip"), null, working > 0 ? RowState.Working : RowState.Idle, null, null, null, [],
            new Evidence("measured", mine.Count == 0 ? DateTimeOffset.UnixEpoch : mine.Max(At), null), [.. Ids(pieces)], Shape.Line, line);
        return (new Region(Places.Beside, sections, [chip.Id], "views.place.session"), [.. new[] { checks, earlier, asked }.OfType<Row>(), chip, .. pieces, own, .. extra, .. (ring is null ? [] : new[] { ring })]);
    }
}
