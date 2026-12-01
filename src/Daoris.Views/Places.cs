using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>One section of a place: the rows chosen for it, in order, and a note the section itself carries (how many are not shown).</summary>
public sealed record Section(string Id, string Title, IReadOnlyList<string> Members, Text? Detail = null);

/// <summary>A place: its root row and the sections that stand under it.</summary>
public sealed record Layout(string Root, string Title, IReadOnlyList<Section> Sections);

/// <summary>The places as pure functions over the rows the units judged: which rows stand in which section, in what order. Nothing here computes a state,
/// a wait, a deadline or an act; it chooses and orders by the fields the rows already carry. The places are `home`, `sessions`, `session/&lt;line&gt;` (one line's
/// panel: the line, its delivery run, its story), `asks` and `company`.</summary>
public static class Places
{
    /// <summary>How many of a line's story entries its panel shows, the newest; the page asks for more.</summary>
    public const int Tail = 50;
    const string SessionPrefix = "session/";

    public static readonly IReadOnlyList<string> Rail = ["home", "sessions", "asks", "company"];

    public static bool Exists(string place) => Rail.Contains(place) || place.StartsWith(SessionPrefix, StringComparison.Ordinal) && place.Length > SessionPrefix.Length;

    static DateTimeOffset At(Row row) => HomePlace.At(row);

    static IReadOnlyList<string> Ids(IEnumerable<Row> rows) => [.. rows.Select(r => r.Id)];

    static IEnumerable<Row> OfKind(IEnumerable<Row> rows, string kind) => rows.Where(r => r.Kind == kind);

    static IEnumerable<Row> Newest(IEnumerable<Row> rows) => rows.OrderByDescending(At).ThenBy(r => r.Id, StringComparer.Ordinal);

    static IEnumerable<Row> ByTitle(IEnumerable<Row> rows) => rows.OrderBy(r => r.Title.Authored ?? "", StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal);

    /// <summary>The place's layout; `seen` is the owner's seen mark (Home's "finished since you left") and `tail` how many story entries a line's panel shows.</summary>
    public static Layout Of(string place, IReadOnlyCollection<Row> rows, DateTimeOffset seen, int tail)
    {
        IEnumerable<Row> Own(string id) => rows.Where(r => r.Id == id);
        switch (place)
        {
            case "home":
                var sections = HomePlace.Sections(rows, seen);
                return new Layout("place/home", "views.place.home", [.. HomePlace.Titles.Select(t => new Section(t.Id, t.Title, sections[t.Id]))]);
            case "sessions":
                return new Layout("place/sessions", "views.place.sessions", [new Section("section/lines", "views.sessions.lines", Ids(Newest(OfKind(rows, "line"))))]);
            case "asks":
                return new Layout("place/asks", "views.place.asks",
                [
                    new Section("section/composer", "views.asks.composer", Ids(Own("composer/ask"))),
                    new Section("section/asks", "views.asks.list", Ids(Newest(OfKind(rows, "ask")))),
                ]);
            case "company":
                return new Layout("place/company", "views.place.company",
                [
                    new Section("section/accounts", "views.company.accounts", [.. Ids(Own("composer/account")), .. Ids(ByTitle(OfKind(rows, "account")))]),
                    new Section("section/repositories", "views.company.repositories", [.. Ids(Own("composer/repository")), .. Ids(ByTitle(OfKind(rows, "repository")))]),
                ]);
            default:
                var line = place[SessionPrefix.Length..];
                var story = rows.Where(r => r.Kind == "story" && r.Id.StartsWith($"story/{line}/", StringComparison.Ordinal)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
                var earlier = Math.Max(0, story.Count - tail);
                return new Layout($"place/{place}", "views.place.session",
                [
                    new Section("section/session", "views.session.header", Ids(Own($"line/{line}"))),
                    // The line's delivery run: Delivery titles a run with the quest it delivers, and a line's id is its quest's. The run's requirements (the checks, the
                    // reader, each with state, findings and the tier that ran) are its children, so they stand under it.
                    new Section("section/run", "views.session.run", Ids(OfKind(rows, "run").Where(r => r.Title.Authored == line))),
                    new Section("section/story", "views.session.story", Ids(story.Skip(earlier)),
                        earlier == 0 ? null : Text.Of("views.session.earlier", new Dictionary<string, string> { ["count"] = earlier.ToString(System.Globalization.CultureInfo.InvariantCulture) })),
                ]);
        }
    }
}
