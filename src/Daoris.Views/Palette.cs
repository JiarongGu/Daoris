using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The palette: the rows of kind command root searches (the places, the conversations, the acts a row offers, the settings found by name in the
/// reader's language, and last the words typed put to the Daoris assistant), ranked and matched here so the page ranks and matches nothing. `Side` is the sidebar's
/// own search: the same, filtered to the conversations the side lists. It judges nothing: each row is chosen from rows the units already judged, and an act
/// that cannot be taken back, or needs words the palette cannot carry, is never offered, since its one press is neither a held one nor a form.</summary>
public static class Palette
{
    public const string Place = "palette", Side = "palette/side", Settings = "settings", Ask = "command/ask";

    /// <summary>The settings the palette finds, each by its catalogue name; they open the place that shows them, which is offered only once it exists.</summary>
    static readonly string[] Named = ["theme", "language", "risk", "times", "accounts", "roles", "repositories", "plugins", "history"];

    const int Shown = 40;

    /// <summary>An act the palette offers: one press takes it, so it is neither held to be confirmed nor waiting on root's words.</summary>
    internal static bool Takes(Row row, Act act) => !act.Confirm && !act.Needs && !Held.Contains(act.Verb);

    /// <summary>The acts that install, remove or sign out: never a palette row, since one press must not do what the owner meant to look at (its place is where it is taken).</summary>
    static readonly HashSet<string> Held = ["install", "update", "cancel-install", "remove", "uninstall", "delete", "erase", "sign-out"];

    /// <summary>A place or an opening stands before an act, whatever the match.</summary>
    static int Rank(Row row) => row.Id.StartsWith("command/act/", StringComparison.Ordinal) ? 1 : 0;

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
        void Add(string id, Text title, Text? detail, RowState state, IReadOnlyList<Act> acts, string? opens, string searched, string? subject = null) =>
            all.Add(new(new Row(id, "command", 1, title, detail, state, null, null, null, acts, new Evidence("measured", now, null), [], Shape.Command, subject, opens), searched));

        if (!side)
            foreach (var name in Places.Doors) Add($"command/place/{name}", Text.Of($"views.place.{name}"), null, RowState.Idle, [], name, $"{Say(Text.Of($"views.place.{name}"))} {name}");
        // A thread opens Home at itself (its `Subject`, which the window brings into view, opened); a line or a card that stands alone opens its session.
        foreach (var entry in chosen.Waiting.Concat(chosen.Moving).Concat(chosen.Finished).Concat(chosen.Earlier))
            if (entry.Kind == "thread") Add($"command/entry/{entry.Id}", entry.Title, entry.Detail, entry.State, [], "home", words.Search(entry, lang), entry.Id);
            else if (chosen.Opens.TryGetValue(entry.Id, out var opens)) Add($"command/entry/{entry.Id}", entry.Title, entry.Detail, entry.State, [], opens, words.Search(entry, lang));
        if (!side)
        {
            var entries = chosen.Waiting.Concat(chosen.Moving).Concat(chosen.Finished).ToList();
            foreach (var entry in entries.Concat(offering.Where(r => entries.All(e => e.Id != r.Id)).OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal)))
                foreach (var act in entry.Acts.Where(a => Takes(entry, a)))
                {
                    var id = $"command/act/{entry.Id}/{act.Verb}";
                    routes[id] = new Press(entry.Id, act.Verb, null, entry.Version);
                    // The same act on several rows (a copy's folder, one for each repository) says which row it is on: the row that holds this one.
                    var on = known.FirstOrDefault(r => r.Children.Contains(entry.Id))?.Title;
                    var said = on is null ? Text.Of(act.Label.Key, act.Label.Args)
                        : new Text(new Words("views.palette.act", on.Authored is { } named ? new Dictionary<string, string> { ["on"] = named } : null,
                            new Dictionary<string, Words>(on.Words is { } onWords ? [new("on", onWords)] : []) { ["act"] = act.Label }), null);
                    Add(id, entry.Title, said, RowState.Idle, [act], null, $"{words.Search(entry, lang)} {Say(said)} {act.Verb}");
                }
            if (chosen.Finished.Count > 0)
            {
                routes["command/caught-up"] = new Press(HomePlace.Finished, HomePlace.CaughtUpVerb, null);
                Add("command/caught-up", Text.Of("views.act.caught-up"), null, RowState.Idle, [new Act(HomePlace.CaughtUpVerb, new Words("views.act.caught-up"), false)], null, Say(Text.Of("views.act.caught-up")));
            }
            // An account is found by its label (the name row), its provider (its title) and its plan, and opens the accounts page at it: the row's `Subject` is the account, which the window brings into view.
            if (exists(Places.DomainPlace("accounts")))
                foreach (var account in known.Where(r => r.Kind == "account").OrderBy(r => r.Id, StringComparer.Ordinal))
                {
                    var parts = account.Children.Select(c => known.FirstOrDefault(r => r.Id == c)).OfType<Row>().Where(r => r.Kind is "name" or "plan").ToList();
                    var label = parts.FirstOrDefault(r => r.Kind == "name")?.Detail;
                    all.Add(new(new Row($"command/account/{account.Id}", "command", 1, label ?? account.Title, label is null ? null : account.Title, account.State, null, null, null, [], new Evidence("measured", now, null), [], Shape.Command, account.Id, Places.DomainPlace("accounts")),
                        $"{words.Search(account, lang)} {string.Join(' ', parts.Select(p => words.Search(p, lang)))}"));
                }
            if (exists(Settings))
                foreach (var name in Named) Add($"command/setting/{name}", Text.Of($"views.setting.{name}"), Text.Of("views.palette.settings"), RowState.Idle, [], Places.DomainPlace(name is "risk" or "history" ? "risk" : name is "accounts" or "roles" or "repositories" or "plugins" ? name : "general"), $"{Say(Text.Of($"views.setting.{name}"))} {Say(Text.Of("views.palette.settings"))} {name}");
        }

        var needle = query.Trim().ToLowerInvariant();
        var hits = needle.Length == 0 ? all.Select(c => c.Row).OrderBy(Rank)
            : all.Select((c, order) => (c.Row, order, score: Score(c.Haystack.ToLowerInvariant(), needle))).Where(h => h.score is not null).OrderBy(h => Rank(h.Row)).ThenBy(h => h.score).ThenBy(h => h.order).Select(h => h.Row);
        var listed = hits.Take(Shown).ToList();
        if (!side && needle.Length > 0 && known.Any(r => r.Id == Places.DeskComposer))   // the words put to the Daoris assistant, once she has a composer to put them to
        {
            // Its press is the desk composer's send, carrying the words typed; the window then opens the rail on her (the row opens the assistant's rail).
            var asked = new Words("views.palette.ask", new Dictionary<string, string> { ["query"] = query.Trim() });
            routes[Ask] = new Press(Places.DeskComposer, "say", System.Text.Json.JsonSerializer.SerializeToElement(new { words = query.Trim() }));
            listed.Add(new Row(Ask, "command", 1, new Text(asked, null), null, RowState.Idle, null, null, null, [new Act("say", asked, false)], new Evidence("measured", now, null), [], Shape.Command, null, Places.AssistantRail));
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
