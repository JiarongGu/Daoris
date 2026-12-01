using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The palette: the rows of kind command the owner searches (the places, the conversations, the acts a row offers, the settings found by name in the
/// reader's language, and last the words typed put to the front desk), ranked and matched here so the page ranks and matches nothing. `Side` is the sidebar's
/// own search: the same, filtered to the conversations the side lists. It judges nothing: each row is chosen from rows the units already judged, and an act
/// that cannot be taken back, or needs words the palette cannot carry, is never offered, since its one press is neither a held one nor a form.</summary>
public static class Palette
{
    public const string Place = "palette", Side = "palette/side", Settings = "settings", Desk = "desk", Ask = "command/ask";

    /// <summary>The settings the palette finds, each by its catalogue name; they open the place that shows them, which is offered only once it exists.</summary>
    static readonly string[] Named = ["theme", "language", "risk", "machine"];

    const int Shown = 40;

    /// <summary>An act the palette offers: one press takes it, so it is neither held to be confirmed nor waiting on the owner's words; and a front desk proposal's yes
    /// is pressed on its card, where its words are read, never from the list that words typed for the desk also reach.</summary>
    internal static bool Takes(Row row, Act act) => !act.Confirm && !act.Needs && !(row.Kind == Places.Desk && act.Verb == "confirm");

    public static bool Is(string place) => place is Place or Side;

    /// <summary>The palette's rows in order, and for each row that presses another row's act where that press goes.</summary>
    public sealed record Found(IReadOnlyList<Row> Rows, IReadOnlyDictionary<string, Press> Routes);

    sealed record Candidate(Row Row, string Haystack);

    /// <summary>What `query` finds among the conversations, places, acts and settings, in `lang`: empty shows everything in its order; else a subsequence match, a
    /// match at a word's start beating one buried inside it.</summary>
    public static Found Find(IEnumerable<Row> rows, DateTimeOffset seen, string query, string lang, bool side, DateTimeOffset now, Lexicon words, Func<string, bool>? exists = null)
    {
        exists ??= Places.Exists;
        var known = rows.ToList();
        var chosen = HomePlace.Select(known, seen);
        // Any row with an act that one press takes (an account that can sign in, a question that can be answered) but a plugin's, which keeps to where it came from.
        var offering = known.Where(r => r.Kind != "plugin-row" && r.Acts.Any(a => Takes(r, a)));
        var routes = new Dictionary<string, Press>();
        var all = new List<Candidate>();
        string Say(Text? text) => text is null ? "" : words.Say(text, lang);
        // `searched` is what the row is matched on: for a row the units made, what the lexicon kept for its version.
        void Add(string id, Text title, Text? detail, RowState state, IReadOnlyList<Act> acts, string? opens, string searched) =>
            all.Add(new(new Row(id, "command", 1, title, detail, state, null, null, null, acts, new Evidence("measured", now, null), [], Shape.Command, null, opens), searched));

        if (!side)
            foreach (var name in Places.Rail) Add($"command/place/{name}", Text.Of($"views.place.{name}"), null, RowState.Idle, [], name, $"{Say(Text.Of($"views.place.{name}"))} {name}");
        foreach (var entry in chosen.Waiting.Concat(chosen.Moving).Concat(chosen.Finished).Concat(chosen.Earlier))
            if (chosen.Opens.TryGetValue(entry.Id, out var opens)) Add($"command/entry/{entry.Id}", entry.Title, entry.Detail, entry.State, [], opens, words.Search(entry, lang));
        if (!side)
        {
            var entries = chosen.Waiting.Concat(chosen.Moving).Concat(chosen.Finished).ToList();
            foreach (var entry in entries.Concat(offering.Where(r => entries.All(e => e.Id != r.Id)).OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal)))
                foreach (var act in entry.Acts.Where(a => Takes(entry, a)))
                {
                    var id = $"command/act/{entry.Id}/{act.Verb}";
                    routes[id] = new Press(entry.Id, act.Verb, null, entry.Version);
                    Add(id, entry.Title, Text.Of(act.Label.Key, act.Label.Args), RowState.Idle, [act], null, $"{words.Search(entry, lang)} {Say(Text.Of(act.Label.Key, act.Label.Args))} {act.Verb}");
                }
            if (chosen.Finished.Count > 0)
            {
                routes["command/caught-up"] = new Press(HomePlace.Finished, HomePlace.CaughtUpVerb, null);
                Add("command/caught-up", Text.Of("views.act.caught-up"), null, RowState.Idle, [new Act(HomePlace.CaughtUpVerb, new Words("views.act.caught-up"), false)], null, Say(Text.Of("views.act.caught-up")));
            }
            if (exists(Settings))
                foreach (var name in Named) Add($"command/setting/{name}", Text.Of($"views.setting.{name}"), Text.Of("views.palette.settings"), RowState.Idle, [], Places.DomainPlace(name == "theme" ? "appearance" : name), $"{Say(Text.Of($"views.setting.{name}"))} {Say(Text.Of("views.palette.settings"))} {name}");
        }

        var needle = query.Trim().ToLowerInvariant();
        var hits = needle.Length == 0 ? all.Select(c => c.Row)
            : all.Select((c, order) => (c.Row, order, score: Score(c.Haystack.ToLowerInvariant(), needle))).Where(h => h.score is not null).OrderBy(h => h.score).ThenBy(h => h.order).Select(h => h.Row);
        var listed = hits.Take(Shown).ToList();
        if (!side && needle.Length > 0 && exists(Desk))   // the words put to the front desk, once there is a desk to put them to
        {
            // Its press is the desk composer's send, carrying the words typed; the window then shows the desk.
            var asked = new Words("views.palette.ask", new Dictionary<string, string> { ["query"] = query.Trim() });
            routes[Ask] = new Press(Places.DeskComposer, "say", System.Text.Json.JsonSerializer.SerializeToElement(new { words = query.Trim() }));
            listed.Add(new Row(Ask, "command", 1, new Text(asked, null), null, RowState.Idle, null, null, null, [new Act("say", asked, false)], new Evidence("measured", now, null), [], Shape.Command, null, Desk));
        }
        return new Found(listed, routes);
    }

    /// <summary>How well a haystack matches, lower being better, or null for none: the index after the last matched character, plus two for each matched character that
    /// did not begin a word. An exact prefix wins, initials next, a scatter across the middle last.</summary>
    static int? Score(string text, string needle)
    {
        int at = 0, penalty = 0;
        foreach (var character in needle)
        {
            var found = text.IndexOf(character, at);
            if (found == -1) return null;
            if (!(found == 0 || text[found - 1] is ' ' or '.' or '/' or '-')) penalty++;
            at = found + 1;
        }
        return at + penalty * 2;
    }
}
