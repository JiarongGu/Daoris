using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The panes of the right panel, chosen and counted from the rows the units published about the place (they name a line by Subject). A main session has Sessions (the sessions she handed out) and Decisions; a session
/// has Changes, Checks, Agents and Decisions; Home has Machine and Usage; Settings has none. Each pane is a section of class `pane` that states its state (the dot on its tab and, while the panel is shut, on the strip's toggle),
/// and the chip the bar wears below the panel's width is worded from the same rows. Nothing here judges: a count is of rows' states and figures they carry, and a pane nothing reports on says so apart from one that is empty.</summary>
static class SessionRail
{
    /// <summary>The panes of each kind of place, in the order of their tabs: the one list the kept tab is checked against.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Panes = new Dictionary<string, string[]>
    {
        ["main"] = ["sessions", "decisions"], ["session"] = ["changes", "checks", "agents", "decisions"], ["home"] = ["machine", "usage"],
    };

    internal const string PaneClass = "pane";

    static readonly string[] Actors = ["reader", "holder", "process"];

    /// <summary>How many of a line's calls its pane holds, the newest.</summary>
    const int CallsShown = 50;

    static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

    static Text Count(string key, params (string Name, long Value)[] args) => Text.Of(key, args.ToDictionary(a => a.Name, a => N(a.Value)));

    static long Figure(Row row, string name) => row.Figures is { } f && f.TryGetValue(name, out var n) ? n : 0;

    static IEnumerable<string> Ids(IEnumerable<Row> rows) => rows.Select(r => r.Id);

    static DateTimeOffset At(Row row) => row.Since ?? DateTimeOffset.MinValue;

    static Text NotReported => Text.Of("views.rail.not-reported");

    static Section Pane(string name, IEnumerable<string> members, Text? detail, RowState state, Shape? draw = null) => new($"pane/{name}", $"views.pane.{name}", [.. members], detail, State: state, Draw: draw, Class: PaneClass);

    /// <summary>A pane's dot: amber where something waits on root, accent where something works, none else.</summary>
    internal static RowState Dot(IEnumerable<RowState> states) { var all = states.ToList(); return all.Contains(RowState.NeedsYou) ? RowState.NeedsYou : all.Contains(RowState.Working) ? RowState.Working : RowState.Idle; }

    /// <summary>What one line stands at for the Checks and Changes panes and the chip: its landing (the latest) standing for its requirements in the landing's own order (the landing's rows, joined by Subject, never copied),
    /// and the commits and files it changed, with the panes' member lists.</summary>
    sealed record Standing(Row? Landing, IReadOnlyList<Row> Requirements, bool Copy, bool Landed, long Added, long Removed, bool Changed, List<string> Changes);

    static Standing Stand(string line, IReadOnlyCollection<Row> rows)
    {
        var mine = rows.Where(r => r.Subject == line).ToList();
        IEnumerable<Row> Class(string kind, string @class) => mine.Where(r => r.Kind == kind && r.Class == @class);
        var landing = mine.Where(r => r.Kind == "landing").OrderByDescending(At).FirstOrDefault();
        var files = Class("change", "file").OrderBy(r => r.Title.Authored, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var commits = Class("change", "commit").OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        return new(landing, landing is null ? [] : [.. landing.Children.Select(c => rows.FirstOrDefault(r => r.Id == c)).OfType<Row>()], Class("fact", "folder").Any() || mine.Any(r => r.Kind == "change"), Class("fact", "landed").Any(),
            files.Sum(f => Figure(f, "added")), files.Sum(f => Figure(f, "removed")), files.Count + commits.Count > 0, [.. Ids(Class("fact", "folder")), .. Ids(commits), .. Ids(files), .. Ids(Class("fact", "landed"))]);
    }

    /// <summary>What Changes says: the figures where rows state them; a line that landed, that they are read once its copy is returned (its held copy no longer differs, so "nothing changed" would be false); a copy that differs in nothing, that nothing changed; else that nothing reports them.</summary>
    static Text ChangesSaid(Standing s) => s.Changed ? Count("views.rail.changes", ("added", s.Added), ("removed", s.Removed)) : Text.Of(s.Landed ? "views.rail.changes.landing" : s.Copy ? "views.pane.changes.none" : "views.rail.not-reported");

    /// <summary>A session's panes and the rows they make themselves (the chip with its pieces, the ring, Decisions' earlier counts and its audit link, the accounts' windows).</summary>
    public static (Region Region, IReadOnlyList<Row> Extra) Of(string line, IReadOnlyCollection<Row> rows, IReadOnlyList<string> parts)
    {
        var mine = rows.Where(r => r.Subject == line).ToList();
        IEnumerable<Row> Kind(string kind) => mine.Where(r => r.Kind == kind);
        var asOf = new Evidence("measured", mine.Count == 0 ? DateTimeOffset.UnixEpoch : mine.Max(At), null);
        var partRows = parts.Select(p => rows.FirstOrDefault(r => r.Id == p)).OfType<Row>().ToList();
        var actors = Kind("reader").Concat(Kind("holder")).Concat(Kind("process")).Where(r => Actors.Contains(r.Kind)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var working = partRows.Concat(actors).Count(r => r.State == RowState.Working);

        // Each account the line ran on opens on its windows (Agents' rows under the account, its own line ahead of them), the newest account last; the ring under the composer shows the fullest of the newest.
        var accounts = Kind("fact").Where(r => r.Class == "account").OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)
            .Select(f => (Fact: f, Account: rows.FirstOrDefault(r => r.Id == f.Children.FirstOrDefault()))).Where(a => a.Account is not null).ToList();
        IEnumerable<Row> Windows(Row account) => account.Children.Select(c => rows.FirstOrDefault(r => r.Id == c)).OfType<Row>().Where(r => r.Kind == "window");
        var fullest = accounts.Count == 0 ? null : Windows(accounts[^1].Account!).MaxBy(w => Figure(w, "share"));
        var ring = fullest is null ? null : new Row($"ring/{line}", "ring", 1, Count("views.ring", ("share", Figure(fullest, "share"))), fullest.Title, fullest.State, null, null, fullest.Deadline, [],
            fullest.Evidence, ["pane/agents"], Shape.Line, line, Figures: new Dictionary<string, long> { ["share"] = Figure(fullest, "share") });
        var stand = Stand(line, rows);
        var asked = Decisions(line, rows, mine);
        var panes = new[]
        {
            Pane("changes", stand.Changes, ChangesSaid(stand), RowState.Idle, Shape.Fact),
            Pane("checks", Ids(stand.Requirements), stand.Requirements.Count == 0 ? Text.Of(stand.Landing is null ? "views.pane.checks.waiting" : "views.pane.checks.none") : Count("views.rail.progress", ("done", stand.Requirements.Count(r => r.State == RowState.Done)), ("total", stand.Requirements.Count)), Dot(stand.Requirements.Select(r => r.State)), Shape.Requirement),
            Pane("agents", [.. Ids(partRows), .. Ids(actors), .. Ids(Kind("fact").Where(r => r.Class == "access")), .. Ids(accounts.Select(a => a.Fact))], working > 0 ? Count("views.rail.working", ("count", working)) : null, Dot(partRows.Concat(actors).Select(r => r.State)), Shape.Agent),
            asked.Pane,
        };

        // The chip: one piece for each pane that has something to say, so the bar can word a pane's figure where the panel is closed.
        var chipId = $"rail/chip/{line}";
        var pieces = new List<Row>();
        void Piece(string name, Text text) => pieces.Add(new Row($"{chipId}/{name}", "chip-piece", 1, text, null, RowState.Idle, null, null, null, [], asOf, [], Shape.Line, line));
        if (stand.Landing is not null) Piece("progress", Count("views.rail.chip.progress", ("done", stand.Requirements.Count(r => r.State == RowState.Done)), ("total", stand.Requirements.Count)));
        if (stand.Copy) Piece("changes", Count("views.rail.chip.changes", ("added", stand.Added), ("removed", stand.Removed)));
        if (working > 0) Piece("agents", Count("views.rail.chip.agents", ("count", working)));
        var chip = new Row(chipId, "chip", 1, Text.Of("views.rail.chip"), null, working > 0 ? RowState.Working : RowState.Idle, null, null, null, [], asOf, [.. Ids(pieces)], Shape.Line, line);
        return (new Region(Places.Beside, panes, [chip.Id]), [.. asked.Extra, chip, .. pieces, .. accounts.Select(a => a.Fact with { Children = [.. Ids(Windows(a.Account!))] }), .. ring is null ? [] : new[] { ring }]);
    }

    /// <summary>Decisions: Daoris's own calls on this line, oldest first (the tools it served and the permission asks (Lines), the requests its questions opened (Work; a landing's questions name the landing), the route calls (Delivery)).
    /// A call stands once, the requests it holds under it (a request of class `call` is a call's, so where that call is no longer shown it is counted with it, not again); the pane holds the newest fifty and says how many came before
    /// them, the line's own count of the calls it no longer shows among them, and how many of the questions about the line Work no longer shows, and ends with the link to all the gate decided. It counts those still open.</summary>
    static (Section Pane, IReadOnlyList<Row> Extra) Decisions(string line, IReadOnlyCollection<Row> rows, List<Row> mine)
    {
        var landings = mine.Where(r => r.Kind == "landing").Select(r => r.Id).ToHashSet();
        var about = rows.Where(r => r.Kind is "call" or "request" && (r.Subject == line || r.Subject is { } s && landings.Contains(s))).ToList();
        var held = about.SelectMany(r => r.Children).ToHashSet();
        var calls = about.Where(r => !held.Contains(r.Id) && r is not { Kind: "request", Class: "call" }).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var shown = calls.TakeLast(CallsShown).ToList();
        var lines = mine.Where(r => r.Kind == "line").ToList();
        var asOf = new Evidence("measured", mine.Count == 0 ? DateTimeOffset.UnixEpoch : mine.Max(At), null);
        Row? Earlier(string what, string key, long count) => count == 0 ? null : new Row($"rail/{what}/earlier/{line}", "earlier", 1, Count(key, ("count", count)), null, RowState.Idle, null, null, null, [], asOf, [], Shape.Fact, line);
        var earlier = Earlier("calls", "views.rail.calls.earlier", calls.Count - shown.Count + lines.Sum(r => Figure(r, "calls-earlier")));
        var questions = Earlier("questions", "views.questions.earlier", lines.Sum(r => Figure(r, "questions-earlier")));
        var audit = new Row($"rail/calls/audit/{line}", "audit-link", 1, Count("views.rail.calls.audit"), null, RowState.Idle, null, null, null, [], new Evidence("measured", DateTimeOffset.UnixEpoch, null), [], Shape.Item, line, $"settings/risk/{line}");   // all the gate decided for this session
        var open = calls.Count(c => c.State == RowState.Waiting);
        return (Pane("decisions", [.. Ids(new[] { earlier, questions }.OfType<Row>()), .. Ids(shown), audit.Id], open > 0 ? Count("views.rail.calls.open", ("count", open)) : null, open > 0 ? RowState.NeedsYou : RowState.Idle),
            [.. new[] { earlier, questions, audit }.OfType<Row>()]);
    }

    /// <summary>A link whose session has no line, worn with how her note of that session says it ended (its state and the note's words), and whether she has one; with none the link as it is.</summary>
    internal static (Row Link, bool Noted) Ended(Row link, IEnumerable<Row> rows) =>
        rows.FirstOrDefault(r => r.Kind == "story" && r.Subject == link.Subject && r.Class?.StartsWith("note ", StringComparison.Ordinal) == true) is not { } note ? (link, false)
            : (link with { State = note.Class!["note ".Length..] is "landed" or "finished" ? RowState.Done : note.Class.EndsWith("stopped", StringComparison.Ordinal) ? RowState.Stopped : RowState.Failed, Detail = note.Title }, true);

    /// <summary>A main session's panes: the sessions she handed out, each its session's own line (so its state, its time and its acts are the line's) worn with the role and repository its link names, the cast of its newest start as its words
    /// and, opened, that start and its stages (the landing's requirements); only its Stop stays. A session whose line is not among the rows stands as its link, worn with how her note says it ended; the pane is *not reported* while one stands with no note. A footer counts those that landed and those that failed today. Then her own decisions.</summary>
    public static (Region Region, IReadOnlyList<Row> Extra) Main(string line, IReadOnlyCollection<Row> rows, DateTimeOffset now)
    {
        var (handed, members, unread) = (new List<Row>(), new List<string>(), false);
        foreach (var link in rows.Where(r => r.Kind == "link" && r.Subject is not null))
        {
            var session = link.Subject!;
            if (rows.FirstOrDefault(r => r.Kind == "line" && r.Subject == session) is not { } own)   // its line is not there (it never started, or Lines' source is down): the link stands as itself, worn with how her note says it ended where she has one
            {
                var (worn, noted) = Ended(link, rows);
                unread |= !noted;
                if (noted) handed.Add(worn);
                members.Add(link.Id);
                continue;
            }
            var start = own.Children.Select(c => rows.FirstOrDefault(r => r.Id == c)).LastOrDefault(r => r?.Kind == "part");
            handed.Add(own with { Title = link.Title, Detail = start?.Detail ?? own.Detail, Acts = [.. own.Acts.Where(a => a.Verb == "stop")], Children = [.. Ids(new[] { start }.OfType<Row>()), .. Ids(Stand(session, rows).Requirements)] });
            members.Add(own.Id);
        }
        bool Today(Row r) => At(r).ToLocalTime().Date == now.ToLocalTime().Date;
        var (landed, failed) = (handed.Count(r => r.State == RowState.Done && Today(r)), handed.Count(r => r.State == RowState.Failed && Today(r)));
        var asked = Decisions(line, rows, [.. rows.Where(r => r.Subject == line)]);
        var sessions = Pane("sessions", members, unread ? NotReported : landed + failed > 0 ? Count("views.pane.sessions.today", ("landed", landed), ("failed", failed)) : null, Dot(handed.Select(r => r.State)));
        return (new Region(Places.Beside, [sessions, asked.Pane], []), [.. handed, .. asked.Extra]);
    }

    /// <summary>Home's panes: what the machine runs and holds back (the machine row's own rows, its state and its counts) and the accounts, each a line that opens on its windows. A machine that is not there is *not reported*, never *nothing here*; no account is an empty list (the shell tells of a source that failed).</summary>
    public static Region Home(Row? machine, IReadOnlyList<Row> accounts) =>
        new(Places.Beside, [Pane("machine", machine?.Children ?? [], machine is null ? NotReported : machine.Detail, machine?.State ?? RowState.Idle), Pane("usage", Ids(accounts), null, RowState.Idle, Shape.Fact)], []);
}
