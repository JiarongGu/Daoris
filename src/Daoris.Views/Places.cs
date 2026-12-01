using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>One section of a region: the rows chosen for it, in order, a note the section itself carries (how many are not shown) and the acts it offers.</summary>
/// <summary>`State` is the section's own (the sections that wait on the owner are NeedsYou while they hold anything, so the window colours them without reading an id), and `Draw`, where set, is the shape its members are drawn in here.
/// `Lead` is the rows that stand first in the section and are none of its members (the composer that adds one), so the count the section states is its members'.
/// A section with an `Opens` is a link to that place: it states its count and draws no rows.</summary>
public sealed record Section(string Id, string Title, IReadOnlyList<string> Members, Text? Detail = null, IReadOnlyList<Act>? Acts = null, RowState State = RowState.Idle, Shape? Draw = null, IReadOnlyList<string>? Lead = null, string? Opens = null);

/// <summary>A region of a place (`region/side`, `region/main`, `region/composer`): its sections, and rows that stand directly in it. The window's template maps a region to a slot.</summary>
public sealed record Region(string Id, IReadOnlyList<Section> Sections, IReadOnlyList<string> Own);

/// <summary>A place: its root row, its regions, what the shell around every place says (what waits on the owner, what moves, how many accounts there are) and, for the
/// conversations it lists, the place each opens and the activity it belongs to (a line's transcript belongs to Home, whose side lists the conversations).</summary>
public sealed record Layout(string Root, string Title, IReadOnlyList<Region> Regions, int Waiting, int Moving, int Accounts, IReadOnlyDictionary<string, string> Opens, string Belongs, string? Greeting = null, IReadOnlyDictionary<string, string>? TitleArgs = null)
{
    /// <summary>Rows the place makes itself from the rows the units published (a session's digest and its lines), which the service adds beside them.</summary>
    public IReadOnlyList<Row> Extra { get; init; } = [];

    /// <summary>What the title strip says the owner is looking at, where it is more than the place's title: a session's own title, as its line words it.</summary>
    public Text? Heading { get; init; }
}

/// <summary>The places as pure functions over the rows the units judged: which rows stand in which region and section, in what order. Nothing here computes a
/// state, a wait, a deadline or an act; it chooses, orders and counts by the fields the rows already carry. The places are `home`, `session/&lt;line&gt;` (one
/// line's transcript), `asks`, `studio` and `repository/&lt;name&gt;` (a repository's set-up, a place of the Studio's). Home, a line's transcript and the asks list the conversations in their side (the lines by where each stands); the Studio's
/// side links to its own sections.</summary>
public static class Places
{
    /// <summary>How many of a line's story entries its panel shows, the newest; the page asks for more.</summary>
    public const int Tail = 50;
    const string SessionPrefix = "session/", RepositoryPrefix = "repository/";
    /// <summary>The front desk's place and the composer that puts words to it (published by the desk, which the host composes).</summary>
    public const string Desk = "desk", DeskComposer = "composer/desk";
    public const string Side = "region/side", Main = "region/main", Composer = "region/composer", Beside = "region/rail", Earlier = "side/earlier";

    /// <summary>The activities, in the activity bar's order.</summary>
    public static readonly IReadOnlyList<string> Rail = ["home", "asks", "studio"];

    public static bool Exists(string place) => Rail.Contains(place) || place == Desk || new[] { SessionPrefix, RepositoryPrefix }.Any(p => place.StartsWith(p, StringComparison.Ordinal) && place.Length > p.Length);

    static DateTimeOffset At(Row row) => HomePlace.At(row);

    static IReadOnlyList<string> Ids(IEnumerable<Row> rows) => [.. rows.Select(r => r.Id)];

    static IEnumerable<Row> OfKind(IEnumerable<Row> rows, string kind) => rows.Where(r => r.Kind == kind);

    static IEnumerable<Row> Newest(IEnumerable<Row> rows) => rows.OrderByDescending(At).ThenBy(r => r.Id, StringComparer.Ordinal);

    static IEnumerable<Row> ByTitle(IEnumerable<Row> rows) => rows.OrderBy(r => r.Title.Authored ?? "", StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal);

    /// <summary>The greeting's words for the hour of the day at `offset`.</summary>
    public static string Greeting(DateTimeOffset now, TimeSpan offset) => now.ToOffset(offset).Hour switch
    {
        >= 5 and < 12 => "views.home.greeting.morning",
        >= 12 and < 18 => "views.home.greeting.afternoon",
        _ => "views.home.greeting.evening",
    };

    static readonly IReadOnlyList<Act> CaughtUp = [new Act(HomePlace.CaughtUpVerb, new Words("views.act.caught-up"), false)];

    static Section Of(string id, string title, IReadOnlyList<Row> rows, Shape? draw = null, bool waits = false) =>
        new(id, title, Ids(rows), State: waits && rows.Count > 0 ? RowState.NeedsYou : RowState.Idle, Draw: draw);

    /// <summary>The conversations, from the one selection Home reads too: what needs the owner, what moves, what ended since the owner left, and the earlier ones;
    /// only the sections that hold something, and where none does one section that says there is no conversation yet.</summary>
    static Region SideOf(HomePlace.Chosen chosen, IReadOnlyCollection<Row> rows)
    {
        var held = new[]
        {
            DeskPin(rows),
            Of("side/waiting", "views.home.waiting", chosen.Waiting, waits: true),
            Of("side/moving", "views.home.moving", chosen.Moving),
            Of("side/finished", "views.home.finished", chosen.Finished),
            Of(Earlier, "views.side.earlier", chosen.Earlier),
        }.OfType<Section>().Where(s => s.Members.Count > 0 || s.Opens is not null).ToList();
        return new(Side, held.Any(s => s.Opens is null) ? held : [.. held, new Section("side/none", "views.side.conversations", [], Detail: Text.Of("views.side.empty"))], []);
    }

    /// <summary>The front desk pinned first in a side, where there is one: a link to it counting its proposals that wait on the owner.</summary>
    static Section? DeskPin(IReadOnlyCollection<Row> rows)
    {
        if (rows.All(r => r.Id != DeskComposer)) return null;
        var waiting = rows.Where(r => r.Kind == Desk && r.State == RowState.NeedsYou).ToList();
        return new("side/desk", "views.side.desk", Ids(waiting), State: waiting.Count > 0 ? RowState.NeedsYou : RowState.Idle, Opens: Desk);
    }

    /// <summary>The Studio's side: a link to each of its sections, with how many each holds.</summary>
    static Region StudioSideOf(IReadOnlyList<Row> accounts, IReadOnlyList<Row> repositories, IReadOnlyCollection<Row> rows) => new(Side,
    [
        .. DeskPin(rows) is { } pin ? [pin] : Array.Empty<Section>(),
        new Section("side/accounts", "views.studio.accounts", Ids(accounts), Opens: "studio"),
        new Section("side/repositories", "views.studio.repositories", Ids(repositories), Opens: "studio"),
    ], []);

    /// <summary>The place's layout; `seen` is the owner's seen mark (Home's "finished since you left") and `tail` how many story entries a line's panel shows.</summary>
    public static Layout Of(string place, IReadOnlyCollection<Row> rows, DateTimeOffset seen, int tail)
    {
        IReadOnlyList<string> Own(string id) => Ids(rows.Where(r => r.Id == id));
        var chosen = HomePlace.Select(rows, seen);
        Layout Place(string name, string title, IReadOnlyList<Section> main, IReadOnlyList<string> composer, string? greeting = null, IReadOnlyList<Section>? pinned = null, Region? rail = null, IReadOnlyList<Row>? extra = null, Region? side = null, IReadOnlyDictionary<string, string>? opens = null, string? belongs = null) =>
            new($"place/{name}", title, [side ?? SideOf(chosen, rows), new Region(Main, main, []), new Region(Composer, pinned ?? [], composer), .. rail is null ? [] : new[] { rail }],
                chosen.Waiting.Count, chosen.Moving.Count, OfKind(rows, "account").Count(), opens ?? chosen.Opens, belongs ?? (name.StartsWith(SessionPrefix, StringComparison.Ordinal) ? "home" : name), greeting) { Extra = extra ?? [] };
        var accounts = ByTitle(OfKind(rows, "account")).ToList();
        var repositories = ByTitle(OfKind(rows, "repository")).ToList();
        if (place.StartsWith(RepositoryPrefix, StringComparison.Ordinal))
        {
            // A repository's set-up: its settings in the order its source gives them, the plan (the row that applies it, then its changes), what stops it, what
            // the owner accepts, and what Apply did. A plan's row says which it is by its class.
            var name = place[RepositoryPrefix.Length..];
            IReadOnlyList<string> Mine(string kind, string? of = null) =>
                Ids(rows.Where(r => r.Kind == kind && r.Subject == name && (of is null || r.Class == of) && r.Id.Count(c => c == '/') == 2).OrderBy(r => r.Id, StringComparer.Ordinal));
            var settings = rows.FirstOrDefault(r => r.Id == $"setup/{name}")?.Children ?? [];
            var (stops, accepts, steps) = (Mine("plan", "stop"), Mine("plan", "accept"), Mine("step"));
            return Place(place, "views.place.repository",
            [
                new Section("section/setup-choices", "views.repository.choices", settings),
                new Section("section/setup-plan", "views.repository.plan", Mine("plan", "change"), Text.Of("views.repository.plan.detail"), Lead: Own($"setup/{name}/apply")),
                .. stops.Count > 0 ? [new Section("section/setup-stops", "views.repository.stops", stops, State: RowState.Failed)] : Array.Empty<Section>(),
                .. accepts.Count > 0 ? [new Section("section/setup-accepts", "views.repository.accepts", accepts)] : Array.Empty<Section>(),
                .. steps.Count > 0 ? [new Section("section/setup-steps", "views.repository.steps", steps)] : Array.Empty<Section>(),
            ], [], side: StudioSideOf(accounts, repositories, rows), belongs: "studio") with { TitleArgs = new Dictionary<string, string> { ["name"] = name } };
        }
        // Get started: the steps the desk judged, in their order, while one is still to do; the empty desk offers those left as its starters.
        var started = rows.Where(r => r.Kind == "start").OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        switch (place)
        {
            case Desk:
                var said = rows.Where(r => r.Kind == Desk).OrderBy(r => r.Id, StringComparer.Ordinal).ToList();   // the desk numbers its entries in order
                return Place(Desk, "views.place.desk",
                [
                    new Section("section/desk", "views.desk.story", Ids(said)),
                    .. said.Count == 0 ? [new Section("section/starters", "views.desk.starters", Ids(started.Where(s => s.State != RowState.Done)))] : Array.Empty<Section>(),
                ], Own(DeskComposer), belongs: "home");
            case "home":
                return Place("home", "views.place.home",
                [
                    .. started.Any(s => s.State != RowState.Done) ? [new Section("section/get-started", "views.home.get-started", Ids(started))] : Array.Empty<Section>(),
                    // What waits on the owner is drawn as decision cards, what moves and what finished as lines.
                    Of(HomePlace.Waiting, "views.home.waiting", chosen.Waiting, Shape.Card, waits: true),
                    Of(HomePlace.Moving, "views.home.moving", chosen.Moving),
                    Of(HomePlace.Finished, "views.home.finished", chosen.Finished) with { Acts = chosen.Finished.Count > 0 ? CaughtUp : null },
                ], Own("composer/ask"), "greeting");
            case "asks":
                return Place("asks", "views.place.asks", [new Section("section/asks", "views.asks.list", Ids(Newest(OfKind(rows, "ask"))))], Own("composer/ask"));
            case "studio":
                return Place("studio", "views.place.studio",
                [
                    new Section("section/accounts", "views.studio.accounts", Ids(accounts), Lead: Own("composer/account")),
                    new Section("section/repositories", "views.studio.repositories", Ids(repositories), Lead: Own("composer/repository")),
                ], [], side: StudioSideOf(accounts, repositories, rows), opens: repositories.ToDictionary(r => r.Id, r => $"{RepositoryPrefix}{r.Id["repository/".Length..]}"));   // a repository's line opens its set-up
            default:
                var line = place[SessionPrefix.Length..];
                var story = rows.Where(r => r.Kind == "story" && r.Id.StartsWith($"story/{line}/", StringComparison.Ordinal)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
                var earlier = Math.Max(0, story.Count - tail);
                // The line's delivery run is one row among its story, at the time it began (a run's Since is its start): it names its line by Subject, the key a line
                // is published under, so no wording joins them. Its requirements (the checks, the reader, each with state, findings and the tier that ran) stand under it as its children.
                // What waited on the owner and is settled stands where it arose; what still waits is pinned above the composer, the oldest first.
                var mine = chosen.Opens.Where(o => o.Value == place).Select(o => o.Key).ToHashSet();
                var cards = rows.Where(r => r.Shape == Shape.Card && mine.Contains(r.Id)).ToList();
                var told = story.Skip(earlier).Concat(OfKind(rows, "run").Where(r => r.Subject == line)).Concat(cards.Where(c => c.State != RowState.NeedsYou)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
                var waits = cards.Where(c => c.State == RowState.NeedsYou).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
                var queued = rows.Where(r => r.Kind == "word" && r.Subject == line).OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
                var parts = Own($"line/{line}").SelectMany(id => rows.First(r => r.Id == id).Children).Where(c => rows.Any(r => r.Id == c && r.Kind == "part")).ToList();
                var (members, digest) = Digested(line, told, seen);
                var rail = SessionRail.Of(line, rows, parts);
                return Place(place, "views.place.session",
                [
                    new Section("section/session", "views.session.header", Own($"line/{line}")),
                    new Section("section/story", "views.session.story", members,
                        earlier == 0 ? null : Text.Of("views.session.earlier", new Dictionary<string, string> { ["count"] = earlier.ToString(System.Globalization.CultureInfo.InvariantCulture) })),
                ], [], pinned:
                [
                    new Section("section/waits", "views.session.waits", Ids(waits), State: waits.Count > 0 ? RowState.NeedsYou : RowState.Idle, Draw: Shape.Card),
                    new Section("section/queued", "views.session.queued", Ids(queued)),
                ], rail: rail.Region, extra: [.. digest, .. rail.Extra]) with { Heading = rows.FirstOrDefault(r => r.Id == $"line/{line}")?.Title };
        }
    }

    /// <summary>The story with its digest at the read mark: where the owner left (the window's one seen mark, not one per session), a row that counts what happened since
    /// by the class the units gave each entry (the owner's own words and acts and what has no class are not counted), each line about the line (Subject) and naming the first
    /// entry of its class as its child, which the window brings into view. None when the owner never left, or nothing stands before or after the mark. No model, no wording
    /// of its own beyond the counted classes.</summary>
    static (IReadOnlyList<string> Members, IReadOnlyList<Row> Digest) Digested(string line, IReadOnlyList<Row> told, DateTimeOffset seen)
    {
        var at = told.TakeWhile(r => At(r) <= seen).Count();
        if (seen == DateTimeOffset.MinValue || at == 0 || at == told.Count) return (Ids(told), []);
        var since = told.Skip(at).Where(r => r.Class is not (null or "owner")).GroupBy(r => r.Class!).ToList();
        if (since.Count == 0) return (Ids(told), []);
        var when = new Evidence("measured", told.Skip(at).Max(At), null);
        var lines = since.Select(g => new Row($"digest/{line}/{g.Key}", "digest", 1, Text.Of($"views.digest.{g.Key}", new Dictionary<string, string> { ["count"] = g.Count().ToString(System.Globalization.CultureInfo.InvariantCulture) }),
            null, RowState.Idle, null, At(g.First()), null, [], when, [g.First().Id], Shape.Line, line)).ToList();
        var head = new Row($"digest/{line}", "digest", 1, Text.Of("views.digest.title"), null, RowState.Idle, null, seen, null, [], when, [.. lines.Select(l => l.Id)], Shape.Digest, line);
        return ([.. Ids(told.Take(at)), head.Id, .. Ids(told.Skip(at))], [head, .. lines]);
    }
}
