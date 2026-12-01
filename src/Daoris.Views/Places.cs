using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>One section of a region: the rows chosen for it, in order, a note the section itself carries (how many are not shown) and the acts it offers.</summary>
public sealed record Section(string Id, string Title, IReadOnlyList<string> Members, Text? Detail = null, IReadOnlyList<Act>? Acts = null);

/// <summary>A region of a place (`region/side`, `region/main`, `region/composer`): its sections, and rows that stand directly in it. The window's template maps a region to a slot.</summary>
public sealed record Region(string Id, IReadOnlyList<Section> Sections, IReadOnlyList<string> Own);

/// <summary>A place: its root row, its regions, and what the shell around every place says (what waits on the owner, what moves, how many accounts there are).</summary>
public sealed record Layout(string Root, string Title, IReadOnlyList<Region> Regions, int Waiting, int Moving, int Accounts, string? Greeting = null);

/// <summary>The places as pure functions over the rows the units judged: which rows stand in which region and section, in what order. Nothing here computes a
/// state, a wait, a deadline or an act; it chooses, orders and counts by the fields the rows already carry. The places are `home`, `session/&lt;line&gt;` (one
/// line's transcript), `asks` and `studio`; every place has the same side, the conversations: the lines by where each stands.</summary>
public static class Places
{
    /// <summary>How many of a line's story entries its panel shows, the newest; the page asks for more.</summary>
    public const int Tail = 50;
    const string SessionPrefix = "session/";
    public const string Side = "region/side", Main = "region/main", Composer = "region/composer", Earlier = "side/earlier";

    /// <summary>The activities, in the activity bar's order.</summary>
    public static readonly IReadOnlyList<string> Rail = ["home", "asks", "studio"];

    public static bool Exists(string place) => Rail.Contains(place) || place.StartsWith(SessionPrefix, StringComparison.Ordinal) && place.Length > SessionPrefix.Length;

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

    /// <summary>The conversations: the lines that need the owner, those moving, those that ended since the owner left, and the earlier ones.</summary>
    static Region SideOf(IReadOnlyCollection<Row> rows, DateTimeOffset seen)
    {
        var lines = OfKind(rows, "line").ToList();
        bool Over(Row r) => r.State is RowState.Done or RowState.Failed;
        return new Region(Side,
        [
            new Section("side/waiting", "views.home.waiting", Ids(lines.Where(r => r.State == RowState.NeedsYou).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal))),
            new Section("side/moving", "views.home.moving", Ids(lines.Where(r => r.State is RowState.Working or RowState.Waiting).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal))),
            new Section("side/finished", "views.home.finished", Ids(Newest(lines.Where(r => Over(r) && At(r) > seen)))),
            new Section(Earlier, "views.side.earlier", Ids(Newest(lines.Where(r => r.State == RowState.Idle || Over(r) && At(r) <= seen)))),
        ], []);
    }

    /// <summary>The place's layout; `seen` is the owner's seen mark (Home's "finished since you left") and `tail` how many story entries a line's panel shows.</summary>
    public static Layout Of(string place, IReadOnlyCollection<Row> rows, DateTimeOffset seen, int tail)
    {
        IReadOnlyList<string> Own(string id) => Ids(rows.Where(r => r.Id == id));
        var top = HomePlace.Sections(rows, seen);
        var side = SideOf(rows, seen);
        Layout Place(string name, string title, IReadOnlyList<Section> main, IReadOnlyList<string> composer, string? greeting = null) =>
            new($"place/{name}", title, [side, new Region(Main, main, []), new Region(Composer, [], composer)],
                top[HomePlace.Waiting].Count, top[HomePlace.Moving].Count, OfKind(rows, "account").Count(), greeting);
        switch (place)
        {
            case "home":
                return Place("home", "views.place.home",
                [
                    .. HomePlace.Titles.Select(t => new Section(t.Id, t.Title, top[t.Id], null, t.Id == HomePlace.Finished && top[t.Id].Count > 0 ? CaughtUp : null)),
                ], Own("composer/ask"), "greeting");
            case "asks":
                return Place("asks", "views.place.asks", [new Section("section/asks", "views.asks.list", Ids(Newest(OfKind(rows, "ask"))))], Own("composer/ask"));
            case "studio":
                return Place("studio", "views.place.studio",
                [
                    new Section("section/accounts", "views.studio.accounts", [.. Own("composer/account"), .. Ids(ByTitle(OfKind(rows, "account")))]),
                    new Section("section/repositories", "views.studio.repositories", [.. Own("composer/repository"), .. Ids(ByTitle(OfKind(rows, "repository")))]),
                ], []);
            default:
                var line = place[SessionPrefix.Length..];
                var story = rows.Where(r => r.Kind == "story" && r.Id.StartsWith($"story/{line}/", StringComparison.Ordinal)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
                var earlier = Math.Max(0, story.Count - tail);
                // The line's delivery run is one row among its story, at the time it began: Delivery titles a run with the quest it delivers, and a line's id is its
                // quest's. Its requirements (the checks, the reader, each with state, findings and the tier that ran) stand under it as its children.
                var told = story.Skip(earlier).Concat(OfKind(rows, "run").Where(r => r.Title.Authored == line)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal);
                return Place(place, "views.place.session",
                [
                    new Section("section/session", "views.session.header", Own($"line/{line}")),
                    new Section("section/story", "views.session.story", Ids(told),
                        earlier == 0 ? null : Text.Of("views.session.earlier", new Dictionary<string, string> { ["count"] = earlier.ToString(System.Globalization.CultureInfo.InvariantCulture) })),
                ], []);
        }
    }
}
