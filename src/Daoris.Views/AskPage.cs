using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The asks as places: the list (the asks newest first, each opening its page) and one ask's page, from the rows the units published. An ask names its sessions, in the order they were
/// published; a session names its repository (`Class`); a line, its landing, its changes and a wait name the session by `Subject`. Views chooses, groups by repository and words; the states and waits are the
/// units'. A session row (as a card) takes its state, wait, deadline, evidence and moment from one row, the line where the line is alive (else the session), and shows its landing by that landing's own id, never a copy.
/// A wait between two sessions of the ask is a row Delivery publishes about a landing queued behind the landing of another session.</summary>
static class AskPage
{
    public const string Prefix = "ask/";

    public sealed record Page(IReadOnlyList<Section> Main, Region Rail, IReadOnlyList<Row> Extra);

    /// <summary>The side of the list and of a page: the asks, newest first, each opening its page (an ask's row id is its place's name).</summary>
    public static (Region Side, IReadOnlyDictionary<string, string> Opens) Side(IReadOnlyCollection<Row> rows)
    {
        var asks = Places.Newest(rows.Where(r => r.Kind == "ask")).ToList();
        return (new Region(Places.Side, [new Section("side/asks", "views.asks.list", [.. asks.Select(a => a.Id)])], []), asks.ToDictionary(a => a.Id, a => a.Id));
    }

    static string Key(Row session) => session.Id["session/".Length..];

    static Row Made(string id, string kind, Shape shape, Text title, Text? detail, RowState state, Text? waits, DateTimeOffset? since, DateTimeOffset? deadline, Evidence evidence, IReadOnlyList<string> children, string? subject, string? opens = null) =>
        new(id, kind, 1, title, detail, state, waits, since, deadline, [], evidence, children, shape, subject, opens);

    public static Page Of(string place, IReadOnlyCollection<Row> rows)
    {
        var ask = rows.FirstOrDefault(r => r.Id == place && r.Kind == "ask");
        var asked = ask?.Id["ask/".Length..] ?? "";
        if (ask is null)   // no such ask: the page says so and holds nothing else
            return new([new("section/ask", "views.ask.header", [], Detail: Text.Of("views.ask.none"))], new Region(Places.Beside, [], [], "views.place.ask"), []);

        var sessions = ask.Children.Select(c => rows.FirstOrDefault(r => r.Id == c && r.Kind == "session")).OfType<Row>().ToList();   // as published
        var keys = sessions.Select(Key).ToHashSet();
        var extra = new List<Row>();
        IReadOnlyList<string> Put(IEnumerable<Row> made) { var list = made.ToList(); extra.AddRange(list); return [.. list.Select(r => r.Id)]; }

        // Root's words, as they spoke them, and what the ask stands at, with how many of the questions about it Work no longer shows.
        var head = Put([Made($"head/{asked}", "head", Shape.Line, Text.Of("views.ask.title"), ask.Detail, ask.State, null, ask.Since, null, ask.Evidence, [], asked),
            .. ask.Figures?.GetValueOrDefault("questions-earlier") is > 0 and var n ? [Made($"questions/earlier/{asked}", "earlier", Shape.Fact,
                Text.Of("views.questions.earlier", new Dictionary<string, string> { ["count"] = n.ToString(System.Globalization.CultureInfo.InvariantCulture) }), null, RowState.Idle, null, null, null, ask.Evidence, [], asked)] : Array.Empty<Row>()]);
        var words = Put([Made($"words/{asked}", "words", Shape.SaidTo, ask.Title, null, RowState.Idle, null, ask.Since, null, ask.Evidence, [], asked)]);


        // A row for each session, under its repository: the one row that gives its state, and the landing under it by its id.
        var groups = new List<string>();
        var titles = sessions.ToDictionary(Key, q => q.Title);
        foreach (var repo in sessions.GroupBy(q => q.Class ?? "").OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var cards = new List<string>();
            foreach (var session in repo)
            {
                var key = Key(session);
                var line = rows.FirstOrDefault(r => r.Kind == "line" && r.Subject == key);
                var landing = rows.Where(r => r.Kind == "landing" && r.Subject == key).OrderByDescending(HomePlace.At).FirstOrDefault();
                var over = session.State is RowState.Done or RowState.Off or RowState.Stopped;
                var from = over || line is null ? session : line;   // a closed session drops the line's detail and evidence
                var detail = over ? session.State == RowState.Off ? session.Detail : null : line?.Detail;
                cards.AddRange(Put([Made($"session-card/{key}", "session-card", Shape.Session, session.Title, detail, from.State, over ? null : from.WaitsOn, from.Since, over ? null : from.Deadline, from.Evidence, landing is null ? [] : [landing.Id], key, line is null ? null : $"session/{key}")]));
            }
            groups.AddRange(Put([Made($"session-group/{asked}/{repo.Key}", "session-group", Shape.Region, Text.Written(repo.Key), null, RowState.Idle, null, null, null, ask.Evidence, cards, asked)]));
        }

        // What waits on what: a landing queued behind the landing of another session, where both are in this ask.
        var edges = Put(rows.Where(r => r.Kind == "wait" && r.Subject is { } s && keys.Contains(s) && r.Class is { } on && keys.Contains(on) && s != on).OrderBy(r => r.Subject, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal)
            .Select(w => Made($"edge/{w.Subject}", "edge", Shape.Item, Text.Of("views.ask.waits-on", new Dictionary<string, string> { ["session"] = titles[w.Subject!].Authored ?? "", ["on"] = titles[w.Class!].Authored ?? "" }),
                Text.Of("views.ask.waits-landing"), RowState.Waiting, null, w.Since, null, w.Evidence, [], w.Subject, rows.Any(r => r.Kind == "line" && r.Subject == w.Subject) ? $"session/{w.Subject}" : null)));

        var rail = SessionRail.OfAsk(sessions.GroupBy(q => q.Class ?? "", q => Key(q)), rows);
        extra.AddRange(rail.Extra);
        IReadOnlyList<Section> main =
        [
            new("section/ask", "views.ask.header", head),
            new("section/words", "views.ask.words", words),
            new("section/sessions", "views.ask.sessions", groups, Detail: sessions.Count == 0 ? Text.Of("views.ask.sessions.none") : null),
            new("section/waits", "views.ask.waits", edges, Detail: edges.Count == 0 ? Text.Of("views.ask.waits.none") : null),
        ];
        return new(main, rail.Region, extra);
    }
}
