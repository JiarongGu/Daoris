using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The views service: it merges the units' row sources into one picture and composes a place from it for the window's module.
/// It judges nothing. A press gets its actor from the seat it came through and goes to the unit that published the row.
/// What it keeps: root's seen mark, the moment the window last closed (durable, which "finished since you left" reads), and in memory only the window's standing (in front or
/// behind, as the desktop says; unknown until it does), the place shown, which waits were noticed and which shown, and the places a click on a notice asked to open.</summary>
public sealed class ViewService : IDisposable
{
    readonly IReadOnlyList<IRowSource> sources;
    readonly FactLog<string> seen;
    readonly TimeProvider clock;
    readonly Lexicon words;
    readonly Announcer announcer;
    readonly Queue<string> goes = [];   // the places a click on a notice asked the window to open
    internal readonly Action<string> log;
    readonly CancellationTokenSource life = new();
    readonly object gate = new();
    readonly Dictionary<string, Row> known = [];
    readonly HashSet<string> failing = [];   // the sources whose watch failed and is tried again: the shell says so while they are
    readonly Func<int, CancellationToken, Task> pause;
    readonly Dictionary<string, IRowSource> publishers = [];   // the source each known row came from, which a press on it goes to
    readonly Dictionary<string, (string Signature, long Version)> made = [];
    string? shown;   // the place the window shows now, which her words carry
    DateTimeOffset left;   // the seen mark, kept here: the log is read once, when the service starts, and MarkLeft moves it
    readonly Dictionary<string, IReadOnlyDictionary<string, Press>> routes = [];   // for each palette shown: where a press on each of its rows goes
    IReadOnlyList<Wait> unshown = [];   // the waits the last Announce found not yet shown: the shell's rows
    TaskCompletionSource pulse = new(TaskCreationOptions.RunContinuationsAsynchronously);

    readonly IPermits permits;

    public ViewService(IPermits permits, IReadOnlyList<IRowSource> sources, string folder, TimeProvider clock, Action<string> log, Lexicon words, Func<int, CancellationToken, Task>? pause = null)
    {
        this.pause = pause ?? Retry;
        this.permits = permits;
        this.words = words;
        announcer = new Announcer(words);
        this.sources = [.. sources, new Preferences(folder, clock)];   // root's window preferences are this unit's own
        this.clock = clock;
        this.log = log;
        Directory.CreateDirectory(folder);
        seen = new FactLog<string>(folder, "seen", clock);
        left = seen.Read().Select(e => e.At).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
        foreach (var source in this.sources) _ = Task.Run(() => WatchAsync(source));
    }

    /// <summary>How long to wait before a failed source is watched again: two seconds, doubled each time, to a minute.</summary>
    internal static Task Retry(int failures, CancellationToken ct) => Task.Delay(TimeSpan.FromSeconds(Math.Min(60, 2 << Math.Min(failures - 1, 5))), ct);

    /// <summary>Watches one source: its rows as they change, and while its first build keeps failing, a `failed/&lt;kind&gt;` row and a retry after a
    /// growing pause. A source is up once its snapshot is whole (`Settled`), with rows or none.</summary>
    async Task WatchAsync(IRowSource source)
    {
        var failures = 0;
        while (!life.IsCancellationRequested)
        {
            try
            {
                await using var changes = source.Watch(life.Token).GetAsyncEnumerator(life.Token);
                while (await changes.MoveNextAsync())   // its first build failing throws at the first move
                {
                    if (changes.Current is Settled) { Recovered(source); failures = 0; }   // the source stands: no guess at how long a first build may take
                    else Take(source, changes.Current);
                }
                return;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                log($"views: {source.Kind} failed, retried: {e.Message}");
                lock (gate) { failing.Add(source.Kind); Pulse(); }
                try { await pause(++failures, life.Token); } catch (OperationCanceledException) { return; }
            }
        }
    }

    void Take(IRowSource source, RowChange change)
    {
        lock (gate)
        {
            if (change is Upserted u && (!known.TryGetValue(u.Row.Id, out var last) || last.Version < u.Row.Version)) { known[u.Row.Id] = u.Row; publishers[u.Row.Id] = source; }
            else if (change is Removed r && known.TryGetValue(r.Id, out var gone) && gone.Version <= r.Version) { known.Remove(r.Id); publishers.Remove(r.Id); }
            else return;
            Pulse();
        }
    }

    void Recovered(IRowSource source) { lock (gate) if (failing.Remove(source.Kind)) Pulse(); }

    void Pulse()   // called with the gate held
    {
        var done = pulse;
        pulse = new(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
    }

    /// <summary>Completes when some unit's rows next change.</summary>
    internal Task Changed() { lock (gate) return pulse.Task; }

    /// <summary>What shows root a wait outside the window: the desktop's notice and taskbar count. None in a host without a window.</summary>
    public IOutside? Outside { get; set; }

    /// <summary>The window came in front or went behind (the desktop says, as the window is activated and deactivated); only a change is a pulse.</summary>
    public void Front(bool front)
    {
        lock (gate) { if (!announcer.Front(front)) return; Pulse(); }
        Look();
    }

    /// <summary>The place the window shows now.</summary>
    public void Viewing(string place) { lock (gate) { shown = place; announcer.Viewing(place); Pulse(); } Look(); }

    /// <summary>Said whenever the place looked at may have changed: the place the window shows, or none while the window is known to be behind, so a unit that reads on a look knows when one begins and ends.</summary>
    public event Action<string?>? Looking;

    void Look()
    {
        string? place;
        lock (gate) place = announcer.Behind ? null : shown;
        Looking?.Invoke(place);
    }

    /// <summary>The desktop's answer to a click on a notice: the window is asked to open the place, which its module pushes once.</summary>
    public void Go(string place) { lock (gate) { goes.Enqueue(place); Pulse(); } }

    /// <summary>The page stopped: its fault is written to the host's log so an agent can read it.</summary>
    internal void Fault(string message, string stack) => log($"views: the page stopped: {Cut(message)} | {Cut(stack)}");

    static string Cut(string text) => text.Length <= 4000 ? text : text[..4000] + "...";

    internal IReadOnlyList<string> TakeGoes() { lock (gate) { var taken = goes.ToArray(); goes.Clear(); return taken; } }

    /// <summary>Judges the waits on root against the window as it is: raises the notice of each new wait while the window is behind, tells the taskbar the count when
    /// it moved, and answers the waits not yet shown.</summary>
    public Announced Announce()
    {
        (Announced Said, IReadOnlyList<Notice> Notices, (int Waiting, string Words)? Count) step;
        lock (gate) { step = announcer.Step(HomePlace.Select(known.Values, left), left, Language()); unshown = step.Said.Waits; }
        if (Outside is { } outside)
            try
            {
                foreach (var notice in step.Notices) outside.Notice(notice);
                if (step.Count is { } count) outside.Count(count.Waiting, count.Words);
            }
            catch (Exception e) { log($"views: the desktop did not show a notice: {e.Message}"); }
        return step.Said;
    }

    /// <summary>The language of what the window says outside itself: root's choice, else the system's. Called with the gate held.</summary>
    string Language() => known.TryGetValue(Preferences.Language, out var row) && row.Class is "en" or "zh-Hans" ? row.Class : System.Globalization.CultureInfo.CurrentUICulture.Name;

    /// <summary>The palette `place` closed: a press on one of its rows goes nowhere any more.</summary>
    internal void Shut(string place) { lock (gate) routes.Remove(place); }

    /// <summary>Whether a palette shown lists `row`, a row whose press goes to another row.</summary>
    internal bool Routed(string row) { lock (gate) return routes.Values.Any(r => r.ContainsKey(row)); }

    /// <summary>The place as rows by id: a root, its sections, the rows chosen for them and what those name as children. A row Views makes
    /// takes a version that rises whenever what it holds changes.</summary>
    internal Dictionary<string, Row> Compose(string place, DateTimeOffset since, int tail, string query = "", string lang = "en")
    {
        lock (gate)
        {
            if (Palette.Is(place))   // the palette: the commands the query finds, and where a press on each goes
            {
                var found = Palette.Find(known.Values, since, query, lang, place == Palette.Side, clock.GetUtcNow(), words);
                routes[place] = found.Routes;
                var commands = found.Rows.ToDictionary(r => r.Id);
                // A query that finds nothing (but the session that asks the assistant) is said by the root's detail, so the page decides nothing from an empty list.
                var nothing = found.Rows.All(r => r.Id == Palette.Ask) && query.Trim().Length > 0 ? Text.Of("views.palette.nothing", new Dictionary<string, string> { ["query"] = query.Trim() }) : null;
                commands[place] = new Row(place, "place", 1, Text.Of("views.region"), nothing, RowState.Idle, null, null, null, [], new Evidence("measured", clock.GetUtcNow(), null), [.. found.Rows.Select(r => r.Id)], Shape.Region);
                return commands;
            }
            var layout = Places.Of(place, known.Values, since, tail, clock.GetUtcNow());
            var rows = new Dictionary<string, Row>();
            void Take(string id)
            {
                if (rows.ContainsKey(id) || !known.TryGetValue(id, out var row)) return;
                rows[id] = layout.Opens.TryGetValue(id, out var opens) ? row with { Opens = opens } : row;   // what the place says a row opens (a session's row in a thread) holds where it is drawn
                foreach (var child in row.Children) Take(child);
            }
            Row Make(string id, Text title, IReadOnlyList<string> children, string kind, Shape shape = Shape.Region, Text? detail = null, RowState state = RowState.Idle, IReadOnlyList<RowAction>? acts = null, string? opens = null, string? subject = null, string? @class = null, DateTimeOffset? deadline = null, IReadOnlyDictionary<string, long>? figures = null)
            {
                var signature = System.Text.Json.JsonSerializer.Serialize(new object?[] { children, title, detail, state, acts, opens, subject, @class, deadline, figures });   // everything the row holds: a changed count raises its version
                var version = made.TryGetValue(id, out var last) ? last.Signature == signature ? last.Version : last.Version + 1 : 1;
                made[id] = (signature, version);
                return new Row(id, kind, version, title, detail, state, null, null, deadline, acts ?? [], new Evidence("measured", clock.GetUtcNow(), null), children, shape, subject, opens, Class: @class, Figures: figures);
            }
            // What the place makes itself (a session's digest) takes a version that rises when what it holds changes, as the rows Views makes do.
            foreach (var extra in layout.Extra)
            {
                var signature = System.Text.Json.JsonSerializer.Serialize(extra with { Version = 0 });
                var version = made.TryGetValue(extra.Id, out var last) ? last.Signature == signature ? last.Version : last.Version + 1 : 1;
                made[extra.Id] = (signature, version);
                rows[extra.Id] = extra with { Version = version };
            }
            foreach (var child in layout.Extra.SelectMany(e => e.Children)) Take(child);   // what a made row names by id (a session's landing) stands in the place as its unit published it
            var regions = new List<string>();
            foreach (var region in layout.Regions)
            {
                var children = new List<string>();
                foreach (var section in region.Sections)
                {
                    foreach (var lead in section.Lead ?? [])
                    {
                        Take(lead);
                        if (rows.TryGetValue(lead, out var led) && led.Shape == Shape.Providers && led.Children.Count > Places.ProvidersFilterAbove) rows[lead] = led with { Class = "filter" };
                    }
                    foreach (var member in section.Members)
                    {
                        Take(member);
                        // A conversation opens its session, and the section that says how it is drawn here draws it so (a session that waits on root as a decision card).
                        if (rows.TryGetValue(member, out var taken))
                            rows[member] = taken with { Shape = taken.Shape == Shape.Entry ? taken.Shape : section.Draw ?? taken.Shape, Opens = layout.Opens.GetValueOrDefault(member) ?? taken.Opens };
                    }
                    // The section states how many it holds as an argument of its title, so no page counts; one that holds none states no count and says so.
                    var count = section.Members.Count == 0 ? null : Counted(section.Members.Count);
                    var drawn = section.Opens is null ? (section.Class ?? "").Split(' ').Contains("beside") ? [.. section.Members, .. section.Lead ?? []] : [.. section.Lead ?? [], .. section.Members] : (IReadOnlyList<string>)[];   // a link to a place draws no rows
                    var empty = section.Detail ?? (section.Members.Count == 0 && section.Opens is null ? Text.Of("views.section.empty") : null);
                    rows[section.Id] = Make(section.Id, Text.Of(section.Title, section.Args is null ? count : count is null ? section.Args : count.Concat(section.Args).ToDictionary(p => p.Key, p => p.Value)), drawn, "section", Shape.Region, empty, section.State, section.Acts, section.Opens, @class: section.Class,
                        figures: section.Class == SessionRail.PaneClass ? new Dictionary<string, long> { ["count"] = section.Members.Count(m => rows.TryGetValue(m, out var held) && held.Kind is not ("audit-link" or "earlier")) } : null);   // the figure beside a pane's tab: its rows, not its links
                    children.Add(section.Id);
                }
                foreach (var own in region.Own) { Take(own); children.Add(own); }
                // Home's main region is titled with its greeting for the hour of the day; no other region's title is read.
                var title = region.Id == Places.Main && layout.Greeting is not null ? Places.Greeting(clock.GetUtcNow(), TimeZoneInfo.Local.GetUtcOffset(clock.GetUtcNow())) : "views.region";
                rows[region.Id] = Make(region.Id, Text.Of(title), children, "region");
                regions.Add(region.Id);
            }
            rows[layout.Root] = Make(layout.Root, Text.Of(layout.Title, layout.TitleArgs), regions, "place", subject: layout.Belongs);   // the activity the place belongs to: a session's transcript belongs to Home
            rows["place/shell"] = Make("place/shell", Text.Of("views.region"), Shell(layout), "shell");
            return rows;

            // The shell around every place: the sidebar's doors, the status bar's items, the title strip and the waits not yet shown.
            List<string> Shell(Layout around)
            {
                var items = new List<string>();
                void Put(Row row) { rows[row.Id] = row; items.Add(row.Id); }
                Put(Nav(around));
                Row Count(string id, string words, int n, RowState state, string? opens = null) =>
                    Make(id, Text.Of(words, Counted(n)), [], "status", Shape.Status, null, state, opens: opens);
                // The machine and the company, each fact once: what works (the sessions' own count), what waits for the machine (the scheduler's figure, only while something waits), the accounts ready.
                Put(Count("status/working", "views.status.working", around.Moving, around.Moving > 0 ? RowState.Working : RowState.Idle));
                if (known.TryGetValue("machine", out var machine) && machine.Figures?.GetValueOrDefault("waiting") is > 0 and var queued) Put(Count("status/queued", "views.status.queued", (int)queued, RowState.Waiting, "home"));
                // Ready is an Idle account row (signed in, or near its limit; a busy account stays Idle, no row says "in use"); NeedsYou, Waiting, a sign-in in flight (Working) and Off are not.
                var ready = known.Values.Count(r => r.Kind == "account" && r.State == RowState.Idle);
                Put(Make("status/accounts", Text.Of("views.status.accounts", new Dictionary<string, string> { ["ready"] = ready.ToString(System.Globalization.CultureInfo.InvariantCulture), ["total"] = around.Accounts.ToString(System.Globalization.CultureInfo.InvariantCulture) }), [], "status", Shape.Status, null, ready == 0 && around.Accounts > 0 ? RowState.Waiting : RowState.Idle, opens: "settings/accounts"));
                // The open session, on the right, each field its own item so a missing one leaves no gap; the tier is always said while the session has a part. This reads Sessions' part row (the session's
                // last child): its detail's args `account` and `tier` and its `actor` part (SessionRows.PartRow); no structured field carries them, so Sessions must keep these keys.
                if (place.StartsWith(Places.SessionPrefix, StringComparison.Ordinal) && known.Values.FirstOrDefault(r => r.Kind == "line" && r.Subject == place[Places.SessionPrefix.Length..]) is { } open
                    && open.Children.Count > 0 && known.TryGetValue(open.Children[^1], out var part) )
                {
                    var said = part.Detail?.Words;
                    string? Arg(string key) => said?.Args?.GetValueOrDefault(key) is { Length: > 0 } value ? value : null;
                    void Right(string id, Text text) => Put(Make(id, text, [], "status", Shape.Status, null, RowState.Idle, @class: "right"));
                    if (said?.Parts?.GetValueOrDefault("actor") is { } actor) Right("status/role", new Text(actor, null));
                    if (open.Detail?.Authored is { Length: > 0 } repository) Right("status/repository", Text.Written(repository));
                    if (Arg("account") is { } account) Right("status/account", Text.Written(account));
                    Right("status/tier", Arg("tier") is { } tier ? Text.Of("views.status.tier", new Dictionary<string, string> { ["tier"] = tier }) : Text.Of("views.status.tier.untold"));
                }
                Put(Strip(around));
                // The soonest wait not yet shown is the one row the page draws a toast for, saying where it opens and how many more wait; it goes when every wait is shown, over or dismissed.
                if (unshown.Count > 0)
                    Put(Make("shell/announce", unshown[0].Text, [], "announce", Shape.Card, state: RowState.NeedsYou, acts: [new RowAction("dismiss", new Words("views.act.dismiss"), false)], opens: unshown[0].Opens, deadline: unshown[0].Deadline, figures: new Dictionary<string, long> { ["more"] = unshown.Count - 1 }));
                // A source that failed to build its rows is retried, and says so here until it is up: a place that shows nothing is never left without a word.
                var failed = failing.Order().Select(kind => Make($"failed/{kind}", Text.Of("views.failed"), [], "failed", Shape.Item, state: RowState.Waiting)).ToList();
                foreach (var row in failed) rows[row.Id] = row;
                Put(Make("shell/failed", Text.Of("views.region"), [.. failed.Select(t => t.Id)], "shell"));
                // Root's preferences, which the page applies before it draws any place; they are not an item of the shell the page lists.
                var preferences = new[] { Preferences.Theme, Preferences.Language, Preferences.Panel }.Where(known.ContainsKey).ToList();
                foreach (var id in preferences) Take(id);
                rows["shell/preferences"] = Make("shell/preferences", Text.Of("views.region"), preferences, "shell");
                return items;
            }

            // The sidebar's head and foot: New session and Home (which wears the one count, the strip's figure) then the you row
            // at the foot, which opens Settings. The page draws them in the side panel of every place.
            Row Nav(Layout around)
            {
                var count = around.Waiting > 0 ? Text.Of("views.strip.count", Counted(around.Waiting)) : null;
                Row Door(string id, string words, string opens, string at, Text? detail = null, RowState state = RowState.Idle) =>
                    rows[id] = Make(id, Text.Of(words), [], "nav", Shape.Item, detail, state, opens: opens, @class: at);
                return Make("shell/nav", Text.Of("views.region"), [Door("nav/new", "views.nav.new", "home", "head").Id, Door("nav/home", "views.place.home", "home", "head", count, count is null ? RowState.Idle : RowState.NeedsYou).Id,
                    Door("nav/you", "views.nav.you", "settings", "foot").Id], "nav");
            }

            // The title strip: the one count in the window of what waits on root (a press goes
            // to the oldest of it, Home where it names none), and a toggle for the side list and, where the place has one, the panel (Settings and a set-up have none). Whether a region is shown is the window's to keep.
            Row Strip(Layout around)
            {
                var items = new List<string>();
                void Put(Row row) { rows[row.Id] = row; items.Add(row.Id); }
                Put(around.Waiting > 0
                    ? Make("strip/waiting", Text.Of("views.strip.waiting", Counted(around.Waiting)), [], "strip", Shape.Status, Text.Of("views.strip.count", Counted(around.Waiting)), RowState.NeedsYou, opens: around.Oldest ?? "home")
                    : Make("strip/waiting", Text.Of("views.strip.nothing"), [], "strip", Shape.Status, opens: "home"));
                foreach (var name in new[] { "side", "rail" }.Where(n => n == "side" || around.Regions.Any(r => r.Id == Places.Beside)))   // the side stands on every place; the panel where the place has one
                    Put(Make($"strip/{name}", Text.Of($"views.strip.{name}"), [], "strip", Shape.Item, state: name == "rail" ? RailDot(around) : RowState.Idle));   // the toggle's dot is the panes' most urgent
                return Make("shell/strip", Text.Of("views.region"), items, "strip");
            }

            static RowState RailDot(Layout around) => SessionRail.Dot(around.Regions.Where(r => r.Id == Places.Beside).SelectMany(r => r.Sections).Select(s => s.State));

            static Dictionary<string, string> Counted(int n) => new() { ["count"] = n.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
    }

    /// <summary>A press: a caller holding `operate`'s only; the row's own unit judges it and answers (words sent through the composer's *Assistant* door are the assistant's: they are put to her).</summary>
    public async Task<Answer> PressAsync(Actor by, Press press, CancellationToken ct)
    {
        if (!permits.Holds(by, Acts.Operate)) return new Answer(null, new Words("views.refused.permission", new Dictionary<string, string> { ["act"] = Acts.Operate }));
        if (press is { RowId: "shell/announce", Verb: "dismiss" })   // the toast's close: every wait it stood for counts as shown
        {
            lock (gate)
            {
                // A close pressed on a toast that has changed since it was drawn (a wait arrived) is refused, so a wait is never dismissed unseen; the page draws the toast as it stands.
                if (!Compose(shown ?? "home", Since, Places.Tail).TryGetValue("shell/announce", out var toast) || press.Version != toast.Version) return new Answer(null, new Words("views.refused.stale"));
                announcer.Dismiss(unshown); unshown = []; Pulse();
            }
            return new Answer(Compose(shown ?? "home", Since, Places.Tail)["place/shell"], null);   // the shell, which no longer lists the toast
        }
        lock (gate)   // a press on a palette row is the press of the row's act that it names
            if (routes.Values.Select(r => r.GetValueOrDefault(press.RowId)).FirstOrDefault(t => t is not null) is { } target)
            {
                if (press.Verb != target.Verb) return new Answer(null, new Words("views.refused.act"));
                if (target.RowId != HomePlace.Finished && (!known.TryGetValue(target.RowId, out var listed) || !(listed.Acts.Any(a => a.Verb == target.Verb && Palette.Takes(listed, a)) || target.Payload is not null && listed.Offers(target.Verb)))) return new Answer(null, new Words("views.refused.act"));   // the row no longer offers it
                press = target with { Payload = target.Payload ?? press.Payload };   // a palette row that carries words (the ask to the assistant) presses with them
            }
        lock (gate)
        {
            // The ask composer's first door is the assistant: words sent through it are said in her session (a repository's go to the composer's own unit).
            if (press is { RowId: "composer/ask", Verb: "ask", Payload: { ValueKind: System.Text.Json.JsonValueKind.Object } asked } && asked.TryGetProperty("repo", out var repo) && repo.ValueKind == System.Text.Json.JsonValueKind.String && repo.GetString() == Places.AssistantChoice
                && known.Values.FirstOrDefault(r => r.Kind == "line" && r.Class == Places.MainClass) is { } her)
                press = new Press(her.Id, "say", asked);
            if (press.Verb == "say" && known.TryGetValue(press.RowId, out var target) && target is { Kind: "line", Class: Places.MainClass }) press = press with { Payload = Stamped(press.Payload, shown) };
        }
        if (press is { RowId: HomePlace.Finished, Verb: HomePlace.CaughtUpVerb })   // the one press Views answers itself: the seen mark moves to now
        {
            MarkLeft();
            lock (gate) Pulse();
            return new Answer(Compose("home", Since, Places.Tail)["place/home"], null);   // the side list's Finished band stands only while it holds something, so the answer is the place
        }
        if (press.RowId.StartsWith("need/", StringComparison.Ordinal)) press = press with { RowId = press.RowId["need/".Length..], Version = null };   // a wait's acts are those of the row it stands for
        IRowSource? source;
        lock (gate) publishers.TryGetValue(press.RowId, out source);
        if (source is null) return new Answer(null, new Words("views.refused.row"));
        return await source.PressAsync(press with { By = by }, ct);   // the unit hears who pressed from the seat, never from the press
    }

    /// <summary>The words of a send to the assistant with the place the window shows set as their `place` (one the sender put there is replaced): she is told where root is
    /// by the place Views recorded, never by what a page said.</summary>
    static System.Text.Json.JsonElement Stamped(System.Text.Json.JsonElement? payload, string? place)
    {
        var kept = payload is { ValueKind: System.Text.Json.JsonValueKind.Object } p ? p.EnumerateObject().Where(x => x.Name != Places.PlaceField).ToDictionary(x => x.Name, x => (object?)x.Value) : [];
        if (place is not null) kept[Places.PlaceField] = place;
        return System.Text.Json.JsonSerializer.SerializeToElement(kept);
    }

    /// <summary>The moment root's window last closed (the minimum when it never has): what "finished since you left" reads.</summary>
    public DateTimeOffset Since { get { lock (gate) return left; } }

    /// <summary>The window closed: the seen mark moves to now.</summary>
    public void MarkLeft()
    {
        var now = clock.GetUtcNow();
        seen.Append("left");
        lock (gate) left = now > left ? now : left;
    }

    public void Dispose() => life.Cancel();
}
