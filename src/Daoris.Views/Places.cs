using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>One section of a region: the rows chosen for it, in order, a note the section itself carries (how many are not shown) and the acts it offers.</summary>
/// <summary>`State` is the section's own (the sections that wait on root are NeedsYou while they hold anything, so the window colours them without reading an id), and `Draw`, where set, is the shape its members are drawn in here.
/// `Lead` is the rows that stand first in the section and are none of its members (the composer that adds one), so the count the section states is its members'.
/// A section with an `Opens` is a link to that place: it states its count and draws no rows. A section with a `Class` of `fold` (closed) or `fold-open` (open) is drawn as a fold whose
/// line shows its members' values; of `beside`, its lead stands beside its members where the pane has room (and after them where it has not); the section row carries it as its `Class`. `Args` are the arguments its title takes beside its count (the repository a rail card is about).</summary>
public sealed record Section(string Id, string Title, IReadOnlyList<string> Members, Text? Detail = null, IReadOnlyList<Act>? Acts = null, RowState State = RowState.Idle, Shape? Draw = null, IReadOnlyList<string>? Lead = null, string? Opens = null, string? Class = null, IReadOnlyDictionary<string, string>? Args = null);

/// <summary>A region of a place (`region/side`, `region/main`, `region/composer`): its sections, and rows that stand directly in it. The window's template maps a region to a slot. `Title` is its words where the window reads them (the rail's cards tab).</summary>
public sealed record Region(string Id, IReadOnlyList<Section> Sections, IReadOnlyList<string> Own, string? Title = null);

/// <summary>A place: its root row, its regions, what the shell around every place says (what waits on root, what moves, how many accounts there are) and, for the
/// conversations it lists, the place each opens and the activity it belongs to (a line's transcript belongs to Home, whose side lists the conversations).</summary>
public sealed record Layout(string Root, string Title, IReadOnlyList<Region> Regions, int Waiting, int Moving, int Accounts, IReadOnlyDictionary<string, string> Opens, string Belongs, string? Greeting = null, IReadOnlyDictionary<string, string>? TitleArgs = null)
{
    /// <summary>The place of the oldest of what waits on root, which the strip's count opens; none where nothing names one.</summary>
    public string? Oldest { get; init; }

    /// <summary>Rows the place makes itself from the rows the units published (a session's digest and its lines), which the service adds beside them.</summary>
    public IReadOnlyList<Row> Extra { get; init; } = [];
}

/// <summary>The places as pure functions over the rows the units judged: which rows stand in which region and section, in what order. Nothing here computes a
/// state, a wait, a deadline or an act; it chooses, orders and counts by the fields the rows already carry. The places are `home`, `session/&lt;line&gt;` (one
/// line's transcript), `asks`, the six sections of `settings` and `repository/&lt;name&gt;` (a repository's set-up, a place of Settings'). Home, a line's transcript and the asks list the conversations in their side (the lines by where each stands); Settings'
/// side links to its sections, with no count.</summary>
public static class Places
{
    /// <summary>How many of a line's story entries its panel shows, the newest; the page asks for more.</summary>
    public const int Tail = 50;
    internal const string SessionPrefix = "session/", RepositoryPrefix = "repository/";
    /// <summary>The kind of the Daoris assistant's story rows and the composer that puts words to it (published by the desk, which the host composes); it stands in the rail of every place.</summary>
    public const string DeskKind = "desk", DeskComposer = "composer/desk";
    /// <summary>Where the palette's *Ask* line opens (the window opens its rail on the assistant), and the key of the payload that tells the assistant the place in view, which Views stamps on her composer's presses.</summary>
    public const string AssistantRail = "rail/assistant", PlaceField = "place";
    public const string Side = "region/side", Main = "region/main", Composer = "region/composer", Beside = "region/rail", Assistant = "region/assistant", Earlier = "side/earlier";

    /// <summary>The places the sidebar's head and foot open, in their order.</summary>
    public static readonly IReadOnlyList<string> Doors = ["home", "settings"];

    /// <summary>The Settings place is a list and a page: its six sections, in the list's order, each a page of its own (the first is the place itself). General holds the theme, the language and the answer times;
    /// Permissions (`risk`) holds the rules, the policy and History, the audit; Repositories and Plugins hold what the old Studio held.</summary>
    public static readonly IReadOnlyList<string> Domains = ["general", "accounts", "roles", "risk", "repositories", "plugins"];

    /// <summary>The subjects the settings rows of General name, in the order they stand.</summary>
    static readonly string[] General = ["appearance", "language", "times", "notifications"];

    /// <summary>The place that shows a domain, which the list and the palette open.</summary>
    public static string DomainPlace(string domain) => domain == Domains[0] ? "settings" : $"settings/{domain}";

    static string DomainTitle(string domain) => $"views.setting.{domain}";

    /// <summary>The audit of one session: Permissions with its History kept to that session's lines (the rail's link).</summary>
    const string AuditOf = "settings/risk/";

    static string? DomainOf(string place) => Domains.FirstOrDefault(d => DomainPlace(d) == place) ?? (place.StartsWith(AuditOf, StringComparison.Ordinal) && place.Length > AuditOf.Length ? "risk" : null);

    public static bool Exists(string place) => Doors.Contains(place) || DomainOf(place) is not null || new[] { SessionPrefix, RepositoryPrefix }.Any(p => place.StartsWith(p, StringComparison.Ordinal) && place.Length > p.Length);

    static DateTimeOffset At(Row row) => HomePlace.At(row);

    internal static IReadOnlyList<string> Ids(IEnumerable<Row> rows) => [.. rows.Select(r => r.Id)];

    static IEnumerable<Row> OfKind(IEnumerable<Row> rows, string kind) => rows.Where(r => r.Kind == kind);

    /// <summary>The account cards as the unit ranks them (`rank`: signed in, then not, then switched off), each newest first by its `at` (its last sign-in, else when it was added).</summary>
    static IEnumerable<Row> Cards(IEnumerable<Row> rows) =>
        rows.OrderBy(r => r.Figures?.GetValueOrDefault("rank") ?? 0).ThenByDescending(r => r.Figures?.GetValueOrDefault("at") ?? 0).ThenBy(r => r.Id, StringComparer.Ordinal);

    static IEnumerable<Row> ByTitle(IEnumerable<Row> rows) => rows.OrderBy(r => r.Title.Authored ?? "", StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal);

    /// <summary>The greeting's words for the hour of the day at `offset`.</summary>
    public static string Greeting(DateTimeOffset now, TimeSpan offset) => now.ToOffset(offset).Hour switch
    {
        >= 5 and < 12 => "views.home.greeting.morning",
        >= 12 and < 18 => "views.home.greeting.afternoon",
        _ => "views.home.greeting.evening",
    };

    static readonly IReadOnlyList<Act> CaughtUp = [new Act(HomePlace.CaughtUpVerb, new Words("views.act.caught-up"), false)];

    static Section Of(string id, string title, IReadOnlyList<Row> rows, bool waits = false) =>
        new(id, title, Ids(rows), State: waits && rows.Count > 0 ? RowState.NeedsYou : RowState.Idle);

    /// <summary>The conversations, from the one selection Home reads too: what needs root, what moves, what ended since root left, and the earlier ones;
    /// only the sections that hold something, and where none does one section that says there is no conversation yet.</summary>
    static Region SideOf(HomePlace.Chosen chosen, IReadOnlyCollection<Row> rows)
    {
        var held = new[]
        {
            Of("side/waiting", "views.home.waiting", chosen.Waiting, waits: true),
            Of("side/moving", "views.home.moving", chosen.Moving),
            Of("side/finished", "views.home.finished", chosen.Finished) with { Acts = chosen.Finished.Count > 0 ? CaughtUp : null },
            Of(Earlier, "views.side.earlier", chosen.Earlier),
        }.OfType<Section>().Where(s => s.Members.Count > 0 || s.Opens is not null).ToList();
        return new(Side, held.Any(s => s.Opens is null) ? held : [.. held, new Section("side/none", "views.side.conversations", [], Detail: Text.Of("views.side.empty"))], []);
    }

    /// <summary>The Daoris assistant, which stands in the rail of every place: her story in order (the desk numbers its entries), the steps left as her starters while nothing has been said, and the composer.</summary>
    static Region AssistantOf(IReadOnlyCollection<Row> rows, IReadOnlyList<Row> steps)
    {
        var said = rows.Where(r => r.Kind == DeskKind).OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        return new(Assistant,
        [
            new Section("section/desk", "views.desk.story", Ids(said)),
            .. said.Count == 0 ? [new Section("section/starters", "views.desk.starters", Ids(steps.Where(s => s.State != RowState.Done)))] : Array.Empty<Section>(),
        ], [.. Ids(rows.Where(r => r.Id == DeskComposer))]);
    }

    /// <summary>What the plugins say, plugin by plugin and entry by entry, each entry's rows in the order its plugin gave them (the entry row's children).</summary>
    static IReadOnlyList<string> PluginRows(IReadOnlyCollection<Row> rows)
    {
        var served = OfKind(rows, "plugin-row").Select(r => r.Id).ToHashSet();
        return [.. OfKind(rows, "plugin-entry").OrderBy(r => r.Subject, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal).SelectMany(e => e.Children).Where(served.Contains)];
    }

    /// <summary>The settings a domain holds: the rows of the kinds that are settings (a unit's `setting`, Views' own `preference`) drawn as one, by the domain each names as
    /// its subject, in their order. A repository's set-up choices are of a kind of their own and never count, whatever the repository is called; what a unit proposes to change
    /// in them (a card) stands apart.</summary>
    static List<Row> SettingsOf(IReadOnlyCollection<Row> rows, params string[] subjects) =>
        [.. rows.Where(r => r.Shape == Shape.Setting && r.Kind is "setting" or "preference" && r.Subject is { } s && subjects.Contains(s)).OrderBy(r => Array.IndexOf(subjects, r.Subject)).ThenBy(r => r.Id, StringComparer.Ordinal)];

    /// <summary>How long a list is before it has a filter box, which the page draws where a row is marked `filter` and counts nothing: the accounts from this many, the providers above this many.</summary>
    public const int AccountsFilterFrom = 4, ThreadsFilterFrom = 4, ProvidersFilterAbove = 6;

    /// <summary>The side of every Settings page: Back to sessions, then the six sections, each a link that states no count.</summary>
    static Region SettingsSide() => new(Side, [new Section("side/back", "views.settings.back", [], Opens: "home"), .. Domains.Select(d => new Section($"side/settings/{d}", DomainTitle(d), [], Opens: DomainPlace(d)))], []);

    /// <summary>Settings, a list and a page: the side is Back to sessions and the six sections as links (no count), and the page is one section. The policy's acts stand in
    /// folds by the effect each holds (root's open, the others closed), then the one list of the statements, where there are any; the machine's settings in one open
    /// fold. Each fold line shows its values.</summary>
    static (Region Side, IReadOnlyList<Section> Main) SettingsPlace(string domain, IReadOnlyCollection<Row> rows, string? session = null)
    {
        var mine = SettingsOf(rows, domain == "general" ? General : [domain]);
        var side = SettingsSide();
        var unreadable = rows.Where(r => r.Kind == "setting" && r.Shape == Shape.Item && r.State == RowState.Failed && r.Subject == domain).OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        long Made(Row r) => r.Figures?.GetValueOrDefault("made") ?? 0;
        var rules = OfKind(rows, "rule").Where(r => r.Subject == domain).OrderByDescending(Made).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();   // the one ruler's rules, newest first
        var (seeds, grown) = (rules.Where(r => r.Figures?.GetValueOrDefault("seed") == 1).ToList(), rules.Where(r => r.Figures?.GetValueOrDefault("seed") != 1).ToList());
        var decided = OfKind(rows, "decided").Where(r => session is null || r.Opens == $"session/{session}").OrderByDescending(At).ThenByDescending(r => r.Id.Length).ThenByDescending(r => r.Id, StringComparer.Ordinal).ToList();
        // History: one entry a decision, newest first, in Permissions whether or not the policy can be read (the decisions are another record); what is not shown is counted
        var history = new Section("section/settings-audit", "views.setting.history", Ids(decided), Detail: OfKind(rows, "audit-earlier").FirstOrDefault()?.Title, Lead: Ids(rows.Where(r => r.Id == "audit/note")), Class: "filter audit");
        IReadOnlyList<Section> sections = domain switch
        {
            "risk" when unreadable.Count > 0 => [new Section("section/settings-unreadable", DomainTitle(domain), Ids(unreadable), State: RowState.Failed), history],   // the record cannot be read: its reason, not folds that hold nothing
            "risk" =>
            [
                .. grown.Count > 0 ? [new Section("section/settings-grown", "views.settings.risk.grown", Ids(grown), Class: grown.Count >= ThreadsFilterFrom ? "filter rules" : null)] : Array.Empty<Section>(),
                new Section("section/settings-root", "views.settings.risk.root", Ids(mine.Where(r => r.Class == "root")), Class: "fold-open"),
                new Section("section/settings-role", "views.settings.risk.role", Ids(mine.Where(r => r.Class?.StartsWith("role:", StringComparison.Ordinal) == true)), Class: "fold"),
                new Section("section/settings-none", "views.settings.risk.none", Ids(mine.Where(r => r.Class == "none")), Class: "fold"),
                .. seeds.Count > 0 ? [new Section("section/settings-seeds", "views.settings.risk.seeds", Ids(seeds), Class: "fold")] : Array.Empty<Section>(),
                history,
            ],
            "accounts" when Ids(Cards(OfKind(rows, "account"))) is var held => [new Section("section/settings-accounts", DomainTitle(domain), held, Lead: Ids(rows.Where(r => r.Id == "composer/account")), Class: held.Count >= AccountsFilterFrom ? "beside filter" : "beside")],
            "general" => [new Section("section/settings-general", "views.settings.appearance", Ids(SettingsOf(rows, General[..2]))), new Section("section/settings-notify", "views.settings.notifications", Ids(SettingsOf(rows, "notifications"))), new Section("section/settings-times", "views.setting.times", Ids(SettingsOf(rows, General[2])), Class: "fold-open")],
            "repositories" => [new Section("section/repositories", DomainTitle(domain), Ids(ByTitle(OfKind(rows, "repository"))), Lead: Ids(rows.Where(r => r.Id == "composer/repository")))],
            "plugins" => [new Section("section/plugins", DomainTitle(domain), Ids(ByTitle(OfKind(rows, "plugin")))), .. PluginRows(rows) is { Count: > 0 } served ? [new Section("section/plugin-rows", "views.settings.plugin-rows", served)] : Array.Empty<Section>()],   // added at the seat (`plugin add`), each with its switch
            _ => [new Section($"section/settings-{domain}", DomainTitle(domain), Ids(mine))],
        };
        return (side, sections);
    }

    /// <summary>The place's layout; `seen` is root's seen mark (Home's "finished since you left") and `tail` how many story entries a line's panel shows.</summary>
    public static Layout Of(string place, IReadOnlyCollection<Row> rows, DateTimeOffset seen, int tail)
    {
        IReadOnlyList<string> Own(string id) => Ids(rows.Where(r => r.Id == id));
        var chosen = HomePlace.Select(rows, seen);
        Layout Place(string name, string title, IReadOnlyList<Section> main, IReadOnlyList<string> composer, string? greeting = null, IReadOnlyList<Section>? pinned = null, Region? rail = null, IReadOnlyList<Row>? extra = null, Region? side = null, IReadOnlyDictionary<string, string>? opens = null, string? belongs = null) =>
            new($"place/{name}", title, [side ?? SideOf(chosen, rows), new Region(Main, main, []), new Region(Composer, pinned ?? [], composer), .. rail is null ? [] : new[] { rail }, AssistantOf(rows, chosen.Steps ?? [])],
                chosen.Owed, chosen.Moving.Count, OfKind(rows, "account").Count(), opens ?? chosen.Opens, belongs ?? (name.StartsWith(SessionPrefix, StringComparison.Ordinal) ? "home" : name), greeting) { Extra = [.. extra ?? [], .. side is null ? chosen.Made ?? [] : []], Oldest = chosen.OldestOpens };
        var accounts = Cards(OfKind(rows, "account")).ToList();
        var repositories = ByTitle(OfKind(rows, "repository")).ToList();
        if (DomainOf(place) is { } domain)
        {
            var (settingsSide, settingsMain) = SettingsPlace(domain, rows, place.StartsWith(AuditOf, StringComparison.Ordinal) ? place[AuditOf.Length..] : null);
            return Place(place, "views.place.settings", settingsMain, [], side: settingsSide, belongs: "settings", opens: domain == "repositories" ? repositories.ToDictionary(r => r.Id, r => $"{RepositoryPrefix}{r.Id["repository/".Length..]}") : null);   // a repository's line opens its set-up
        }
        if (place.StartsWith(RepositoryPrefix, StringComparison.Ordinal))
        {
            // A repository's set-up: its settings in the order its source gives them, the plan (the row that applies it, then its changes), what stops it, what
            // root accepts, and what Apply did. A plan's row says which it is by its class.
            var name = place[RepositoryPrefix.Length..];
            IReadOnlyList<string> Mine(string kind, params string[] of) =>
                Ids(rows.Where(r => r.Kind == kind && r.Subject == name && (of.Length == 0 || of.Contains(r.Class)) && r.Id.Count(c => c == '/') == 2).OrderBy(r => r.Id, StringComparer.Ordinal));
            var settings = rows.FirstOrDefault(r => r.Id == $"setup/{name}")?.Children ?? [];
            var (stops, accepts, steps) = (Mine("plan", "stop"), Mine("plan", "accept"), Mine("step"));
            return Place(place, "views.place.repository",
            [
                new Section("section/setup-choices", "views.repository.choices", settings),
                new Section("section/setup-plan", "views.repository.plan", Mine("plan", "change", "warn"), Text.Of("views.repository.plan.detail"), Lead: Own($"setup/{name}/apply")),   // a warning stands after the changes
                .. stops.Count > 0 ? [new Section("section/setup-stops", "views.repository.stops", stops, State: RowState.Failed)] : Array.Empty<Section>(),
                .. accepts.Count > 0 ? [new Section("section/setup-accepts", "views.repository.accepts", accepts)] : Array.Empty<Section>(),
                .. steps.Count > 0 ? [new Section("section/setup-steps", "views.repository.steps", steps)] : Array.Empty<Section>(),
            ], [], side: SettingsSide(), belongs: "settings") with { TitleArgs = new Dictionary<string, string> { ["name"] = name } };
        }
        // Get started: the steps the desk judged, in their order, while one is still to do; the empty desk offers those left as its starters.
        var started = chosen.Steps ?? [];
        switch (place)
        {
            case "home":
                var home = Place("home", "views.place.home",
                [
                    .. started.Any(s => s.State is not (RowState.Done or RowState.NeedsYou)) ? [new Section("section/get-started", "views.home.get-started", Ids(started.Where(s => s.State != RowState.NeedsYou)))] : Array.Empty<Section>(),   // a step that waits on root stands in Needs you, once
                    Of(HomePlace.Waiting, "views.home.waiting", chosen.Waiting, waits: true),   // the whole of what the strip counts; Running, Finished and Earlier are the side list's
                ], Own("composer/ask"), "greeting");
                return home with { Regions = [.. home.Regions.Select(r => r.Id == Main ? r with { Own = Own("machine") } : r)] };   // the machine stands beside the list where the pane has room, after it where it has not
            default:
                var line = place[SessionPrefix.Length..];
                var story = rows.Where(r => r.Kind == "story" && r.Id.StartsWith($"story/{line}/", StringComparison.Ordinal)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
                var earlier = Math.Max(0, story.Count - tail);
                // The line's landing is one row among its story, at the time it began (a landing's Since is its start): it names its line by Subject, the key a line
                // is published under, so no wording joins them. Its requirements (the checks, the reader, each with state, findings and the tier that ran) stand under it as its children.
                // What waited on root and is settled stands where it arose; what still waits is pinned above the composer, the oldest first.
                var mine = chosen.Opens.Where(o => o.Value == place).Select(o => o.Key).ToHashSet();
                var cards = rows.Where(r => r.Shape == Shape.Card && mine.Contains(r.Id)).ToList();
                // An ask stands once, where it was asked: settled, as its question (an agent's ask folded with its answer, a decision card) with the requests it opened
                // under it; while its question waits, each of its requests on its own (who answers, then who, until when). Nothing a row shown holds is shown again.
                var asks = rows.Where(r => r.Subject == line && (r.Kind == "request" || r.Kind == "question" && r.Shape == Shape.Fold && r.State != RowState.Waiting));
                var steps = story.Skip(earlier).Concat(OfKind(rows, "landing").Where(r => r.Subject == line)).Concat(cards.Where(c => c.State != RowState.NeedsYou)).Concat(asks).ToList();
                var held = steps.SelectMany(r => r.Children).ToHashSet();
                var told = steps.Where(r => !held.Contains(r.Id)).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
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
                ], [.. rail.Extra.Where(r => r.Kind == "ring").Select(r => r.Id)], pinned:   // the ring under the composer: the fullest window of the account the line runs on
                [
                    new Section("section/waits", "views.session.waits", Ids(waits), State: waits.Count > 0 ? RowState.NeedsYou : RowState.Idle, Draw: Shape.Card),
                    new Section("section/queued", "views.session.queued", Ids(queued)),
                ], rail: rail.Region, extra: [.. digest, .. rail.Extra]);
        }
    }

    /// <summary>The story with its digest at the read mark: where root left (the window's one seen mark, not one per session), a row that counts what happened since
    /// by the class the units gave each entry (root's own words and acts and what has no class are not counted), each line about the line (Subject) and naming the first
    /// entry of its class as its child, which the window brings into view. None when root never left, or nothing stands before or after the mark. No model, no wording
    /// of its own beyond the counted classes.</summary>
    static (IReadOnlyList<string> Members, IReadOnlyList<Row> Digest) Digested(string line, IReadOnlyList<Row> told, DateTimeOffset seen)
    {
        var at = told.TakeWhile(r => At(r) <= seen).Count();
        if (seen == DateTimeOffset.MinValue || at == 0 || at == told.Count) return (Ids(told), []);
        var since = told.Skip(at).Where(r => r.Class is not (null or "told")).GroupBy(r => r.Class!).ToList();
        if (since.Count == 0) return (Ids(told), []);
        var when = new Evidence("measured", told.Skip(at).Max(At), null);
        var lines = since.Select(g => new Row($"digest/{line}/{g.Key}", "digest", 1, Text.Of($"views.digest.{g.Key}", new Dictionary<string, string> { ["count"] = g.Count().ToString(System.Globalization.CultureInfo.InvariantCulture) }),
            null, RowState.Idle, null, At(g.First()), null, [], when, [g.First().Id], Shape.Line, line)).ToList();
        var head = new Row($"digest/{line}", "digest", 1, Text.Of("views.digest.title"), null, RowState.Idle, null, seen, null, [], when, [.. lines.Select(l => l.Id)], Shape.Digest, line);
        return ([.. Ids(told.Take(at)), head.Id, .. Ids(told.Skip(at))], [head, .. lines]);
    }
}
