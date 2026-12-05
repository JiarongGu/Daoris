using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The conversations as the one selection every part of the window reads (the side list, Home's sections, the activity badge and the status counts), so
/// they cannot disagree. Home is a board of threads: what root said at a repository (a row of kind `ask`) with the sessions opened for it, which appears once, where its
/// leading session stands (the first by needs you, failed, working, waiting, stopped, done: Views copies that row's state, wait, deadline and moment and computes none of its own).
/// A thread stands open while it needs root, with its decision cards inside it; a card or a line that belongs to no thread stands on the board as itself. What waits on root
/// (`Owing`: the cards and the lines that wait without a card standing on them, and the Get started steps that wait; its count `Owed` is the strip's and the taskbar's) is
/// counted by what waits, so a thread with two cards counts two. A step is not a card: Home's Needs you holds none, and Get started is the section that waits. A question names
/// its line (`Subject`) and stands on it: when the line waits on root too it is the same wait, so the card is the entry and the line is not a second one. Copies, accounts and a
/// role's questions are not conversations. It computes no state, wait or deadline.</summary>
public static class HomePlace
{
    public const string Waiting = "section/waiting", Moving = "side/moving", Finished = "side/finished", CaughtUpVerb = "caught-up";

    /// <summary>The bands (their members threads, or an entry that is none), what waits on root (`Owes`, the cards and lines that wait, in the board's order), where each entry opens, the
    /// Get started steps, and the rows Views made (`Made`: the threads of the side list, and one entry for each wait).</summary>
    public sealed record Chosen(IReadOnlyList<Row> Waiting, IReadOnlyList<Row> Moving, IReadOnlyList<Row> Finished, IReadOnlyList<Row> Earlier, IReadOnlyDictionary<string, string> Opens, IReadOnlyList<Row>? Steps = null,
        IReadOnlyList<Row>? Owes = null, IReadOnlyList<Row>? Made = null)
    {
        /// <summary>The cards and lines that wait on root, each one wait: what the window announces, whatever thread it stands in.</summary>
        public IReadOnlyList<Row> Waits => Owes ?? Waiting;
        public IReadOnlyList<Row> Owing => [.. Waits.Concat((Steps ?? []).Where(s => s.State == RowState.NeedsYou)).OrderBy(r => r.Deadline ?? DateTimeOffset.MaxValue).ThenBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)];
        public int Owed => Owing.Count;
        /// <summary>The place of the oldest of what waits on root (a step names its own, a card or a line its entry in `Opens`): where the strip's count goes.</summary>
        public string? OldestOpens => Owing.Select(r => r.Opens ?? Opens.GetValueOrDefault(r.Id)).FirstOrDefault(p => p is not null);
    }

    /// <summary>The thread a said row (`ask/<id>`) stands as, else null: where an act that made a said (root's words sent from Home) is shown.</summary>
    public static string? ThreadOf(string id) => id.StartsWith("ask/", StringComparison.Ordinal) ? $"thread/{id["ask/".Length..]}" : null;

    /// <summary>A row's moment: when it began waiting or ended, else when it was last known.</summary>
    internal static DateTimeOffset At(Row row) => row.Since ?? row.Evidence.AsOf;



    /// <summary>How urgent a state is for the thread that holds it: the leading session is the lowest.</summary>
    static int Urgency(RowState state) => state switch { RowState.NeedsYou => 0, RowState.Failed => 1, RowState.Working => 2, RowState.Waiting => 3, RowState.Stopped => 4, RowState.Done => 5, _ => 6 };

    /// <summary>The selection: Waiting is what needs root, the oldest first; Moving is what works or waits, the oldest first; Finished is what ended after `seen`,
    /// the newest first; Earlier is what is idle or ended before it, the newest first. `Opens` maps each entry (and what waits inside a thread, and each session line of a thread of several) to the session of its line.</summary>
    public static Chosen Select(IEnumerable<Row> rows, DateTimeOffset seen)
    {
        var all = rows.ToList();
        var lines = all.Where(r => r.Kind == "line").ToList();
        // The line a row is about, by the first segment of its subject: the line (a session) whose key it names (a say is `<line>/say-…`, a delivery question `<session>/<commit>`).
        string? LineOf(Row row)
        {
            var first = row.Subject?.Split('/')[0];
            return first is not null && lines.Any(l => l.Subject == first) ? first : null;
        }
        var cards = all.Where(r => r.Shape == Shape.Card && r.State is RowState.NeedsYou or RowState.Done or RowState.Failed or RowState.Stopped).ToList();
        var standingOn = cards.Where(c => c.State == RowState.NeedsYou).Select(LineOf).OfType<string>().ToHashSet();
        bool Alone(Row l) => !(l.State == RowState.NeedsYou && l.Subject is { } s && standingOn.Contains(s));
        var opens = new Dictionary<string, string>();
        var made = new List<Row>();
        // Every session stands as its own row in the band of its state (a session that waits on root stands as its wait, below); its card and its row open its session.
        foreach (var line in lines.Where(l => l.Subject is not null)) opens[line.Id] = $"session/{line.Subject}";
        foreach (var card in cards.Where(c => LineOf(c) is not null)) opens[card.Id] = $"session/{LineOf(card)}";
        var owes = cards.Where(c => c.State == RowState.NeedsYou).Concat(lines.Where(l => l.State == RowState.NeedsYou && Alone(l))).ToList();

        // What root said at a repository is a thread, which the window shows in no list: it is what a said (`ask/<id>`) is brought into view as, and holds its sessions.
        foreach (var said in all.Where(r => r.Kind == "ask").OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            var mine = said.Children.Select(c => lines.FirstOrDefault(l => l.Id == c)).OfType<Row>().ToList();   // a session whose line is not published is counted and has no child
            var lead = mine.OrderBy(l => Urgency(l.State)).ThenBy(At).ThenBy(l => l.Id, StringComparer.Ordinal).FirstOrDefault() ?? said;
            var repositories = string.Join(", ", mine.Select(l => l.Detail?.Authored).Where(d => !string.IsNullOrEmpty(d)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
            made.Add(new Row(ThreadOf(said.Id)!, "thread", said.Version + mine.Sum(l => l.Version), said.Title, repositories.Length == 0 ? null : Text.Written(repositories), lead.State, lead.WaitsOn,
                lead == said ? said.Since : At(lead), lead.Deadline, [], lead.Evidence, [.. mine.Select(l => l.Id)], Shape.Entry, said.Subject ?? said.Id["ask/".Length..], lead.Subject is null ? null : $"session/{lead.Subject}", Class: "fold"));
        }

        // What needs root, each wait a line of its own (its session, its cause, its deadline) with the card inside it: the one list Home and the side show, soonest deadline first; the first stands open.
        var steps = all.Where(r => r.Kind == "start").OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        var chosen = new Chosen([], [], [], [], opens, steps, owes);
        var needs = chosen.Owing.Select((w, at) =>
        {
            var line = w.Kind == "line" ? w : LineOf(w) is { } k ? lines.First(l => l.Subject == k) : null;
            var id = $"need/{w.Id}";
            if ((w.Opens ?? opens.GetValueOrDefault(w.Id)) is { } to) opens[id] = to;
            return new Row(id, "need", w.Version + (line?.Version ?? 0), line?.Title ?? w.Title, line?.Detail ?? w.Detail, RowState.NeedsYou, w.WaitsOn ?? line?.WaitsOn, At(w), w.Deadline, w.Shape == Shape.Card ? [] : w.Acts, w.Evidence, w.Shape == Shape.Card ? [w.Id] : [], Shape.Entry, w.Subject, Class: at == 0 ? "stated fold-open" : "stated fold");
        }).ToList();
        made.AddRange(needs);
        var board = lines.Where(l => l.State != RowState.NeedsYou).ToList();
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
