using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The conversations as the one selection every part of the window reads (the side list, Home's Needs you, the status counts and the strip), so
/// they cannot disagree. Every session stands as its own row in the side list, in the band of its state. What waits on root (`Owing`: the cards and the sessions that wait
/// without a card standing on them, and the Get started steps that wait; its count `Owed` is the strip's and the taskbar's) is counted by what waits, so a session with
/// two cards counts two, and each wait stands as one `need/` entry. Her session (the row of class `main`) is no board row: it stands first in the side as a `thread/` row with
/// the sessions she opened (the `link/` rows her unit published, each made live from its session's row) nested under it, its glyph the most urgent of the thread. A step is not a card, and is not a `need/` entry: Needs you holds none, and Get started is the section
/// that waits. A question names its session (`Subject`) and stands on it: when the session waits on root too it is the same wait, so the card is the entry and the session is not a
/// second one. Copies, accounts and a role's questions are not conversations. It computes no state, wait or deadline.</summary>
public static class HomePlace
{
    public const string Waiting = "section/waiting", Moving = "side/moving", Finished = "side/finished", CaughtUpVerb = "caught-up";

    /// <summary>The bands (Waiting holds the `need/` entries, the others the sessions' rows), what waits on root (`Owes`, the cards and sessions that wait), where each entry opens, the
    /// Get started steps, and the rows Views made (`Made`: one entry for each wait).</summary>
    public sealed record Chosen(IReadOnlyList<Row> Waiting, IReadOnlyList<Row> Moving, IReadOnlyList<Row> Finished, IReadOnlyList<Row> Earlier, IReadOnlyDictionary<string, string> Opens, IReadOnlyList<Row>? Steps = null,
        IReadOnlyList<Row>? Owes = null, IReadOnlyList<Row>? Made = null)
    {
        /// <summary>The cards and sessions that wait on root, each one wait: what the window announces, whichever session it is on.</summary>
        public IReadOnlyList<Row> Waits => Owes ?? Waiting;
        public IReadOnlyList<Row> Owing => [.. Waits.Concat((Steps ?? []).Where(s => s.State == RowState.NeedsYou)).OrderBy(r => r.Deadline ?? DateTimeOffset.MaxValue).ThenBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)];
        public int Owed => Owing.Count;
        /// <summary>The place of the oldest of what waits on root (a step names its own, a card or a session its entry in `Opens`): where the strip's count goes.</summary>
        public string? OldestOpens => Owing.Select(r => r.Opens ?? Opens.GetValueOrDefault(r.Id)).FirstOrDefault(p => p is not null);
    }

    /// <summary>A row's moment: when it began waiting or ended, else when it was last known.</summary>
    internal static DateTimeOffset At(Row row) => row.Since ?? row.Evidence.AsOf;

    /// <summary>The selection: Waiting is what needs root, soonest deadline first; Moving is what works or waits, the oldest first; Finished is what ended after `seen`,
    /// the newest first; Earlier is what is idle or ended before it, the newest first. `Opens` maps each session's row, each card on one and each wait to the session.</summary>
    public static Chosen Select(IEnumerable<Row> rows, DateTimeOffset seen)
    {
        var all = rows.ToList();
        var sessions = all.Where(r => r.Kind == "line").ToList();
        // The session a row is about, by the first segment of its subject: the session whose key it names (a say is `<session>/say-…`, a delivery question `<session>/<commit>`).
        string? SessionOf(Row row)
        {
            var first = row.Subject?.Split('/')[0];
            return first is not null && sessions.Any(l => l.Subject == first) ? first : null;
        }
        var cards = all.Where(r => r.Shape == Shape.Card && r.State is RowState.NeedsYou or RowState.Done or RowState.Failed or RowState.Stopped).ToList();
        var standingOn = cards.Where(c => c.State == RowState.NeedsYou).Select(SessionOf).OfType<string>().ToHashSet();
        bool Alone(Row l) => !(l.State == RowState.NeedsYou && l.Subject is { } s && standingOn.Contains(s));
        var opens = new Dictionary<string, string>();
        var made = new List<Row>();
        // Her session and what she opened: each link reads its session's row (state, wait, time), so the stream's handout and the side's nested rows are the same rows; the thread
        // is her session's row wearing the most urgent state of its members, in the order the units judge (needs you, failed, working, waiting, stopped, then done or idle).
        var linked = all.Where(r => r.Kind == "link").Select(link => sessions.FirstOrDefault(l => l.Subject == link.Subject) is { } own ? link with { State = own.State, WaitsOn = own.WaitsOn, Since = own.Since ?? link.Since, Deadline = own.Deadline } : link)
            .Select(link => link with { Opens = $"session/{link.Subject}" }).OrderBy(link => link.Figures?.GetValueOrDefault("order") ?? long.MaxValue).ThenBy(link => link.Id, StringComparer.Ordinal).ToList();   // the assistant's stated order (the record's), the id where none is stated: never the order the rows arrived in
        foreach (var link in linked) opens[link.Id] = link.Opens!;
        made.AddRange(linked);
        static int Urgency(RowState s) => s switch { RowState.NeedsYou => 0, RowState.Failed => 1, RowState.Working => 2, RowState.Waiting => 3, RowState.Stopped => 4, _ => 5 };
        foreach (var mine in sessions.Where(l => l.Class == "main" && l.Subject is not null))
            made.Add(mine with { Id = $"thread/{mine.Subject}", Kind = "thread", State = linked.Select(l => l.State).Prepend(mine.State).OrderBy(Urgency).First(), Children = [.. linked.Select(l => l.Id)], Opens = $"session/{mine.Subject}", Form = null });
        // Every session stands as its own row in the band of its state (a session that waits on root stands as its wait, below); its card and its row open its session.
        foreach (var session in sessions.Where(l => l.Subject is not null)) opens[session.Id] = $"session/{session.Subject}";
        foreach (var card in cards.Where(c => SessionOf(c) is not null)) opens[card.Id] = $"session/{SessionOf(card)}";
        var owes = cards.Where(c => c.State == RowState.NeedsYou).Concat(sessions.Where(l => l.State == RowState.NeedsYou && Alone(l))).ToList();

        // What needs root, each wait a line of its own (its session, its cause, its deadline) with the card inside it: the one list Home and the side show, soonest deadline first; the first stands open.
        var steps = all.Where(r => r.Kind == "start").OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        var chosen = new Chosen([], [], [], [], opens, steps, owes);
        var needs = chosen.Owing.Select((w, at) =>
        {
            var session = w.Kind == "line" ? w : SessionOf(w) is { } k ? sessions.First(l => l.Subject == k) : null;
            var id = $"need/{w.Id}";
            if ((w.Opens ?? opens.GetValueOrDefault(w.Id)) is { } to) opens[id] = to;
            return new Row(id, "need", w.Version + (session?.Version ?? 0), session?.Title ?? w.Title, session?.Detail ?? w.Detail, RowState.NeedsYou, w.WaitsOn ?? session?.WaitsOn, At(w), w.Deadline, w.Shape == Shape.Card ? [] : w.Acts, w.Evidence, w.Shape == Shape.Card ? [w.Id] : [], Shape.Entry, w.Subject, Class: at == 0 ? "stated fold-open" : "stated fold");
        }).ToList();
        made.AddRange(needs);
        var board = sessions.Where(l => l.State != RowState.NeedsYou && l.Class != "main").ToList();
        bool Over(Row r) => r.State is RowState.Done or RowState.Failed or RowState.Stopped;
        IReadOnlyList<Row> Oldest(Func<Row, bool> where) => [.. board.Where(where).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)];
        IReadOnlyList<Row> Newest(Func<Row, bool> where) => [.. board.Where(where).OrderByDescending(At).ThenBy(r => r.Id, StringComparer.Ordinal)];
        return new Chosen(
            needs,
            Oldest(r => r.State is RowState.Working or RowState.Waiting),
            Newest(r => Over(r) && At(r) > seen),
            Newest(r => r.State == RowState.Idle || Over(r) && At(r) <= seen),
            opens, steps, owes, made);
    }
}
