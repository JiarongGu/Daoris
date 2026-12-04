using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The conversations as the one selection every part of the window reads (the side list, Home's sections, the activity badge and the status counts), so
/// they cannot disagree: the lines, each in its state, and root's decision cards (rows a unit shapes as Card that wait on root or ended), and Get started's
/// steps in their order. What waits on root (`Owing`, which Home's Waiting holds; its count `Owed` is the strip's and the taskbar's) is the cards and lines that
/// wait on them and the steps that do, so Home and the strip count the same rows. A question names
/// its line (`Subject`) and stands on it: when the line waits on root too it is the same wait, so the card is the entry and the line is not a second one. A
/// line's landing and parts stand under it, and copies, asks, accounts and a role's questions are not conversations. It computes no state, wait or deadline.</summary>
public static class HomePlace
{
    public const string Waiting = "section/waiting", Moving = "section/moving", Finished = "section/finished", CaughtUpVerb = "caught-up";

    public sealed record Chosen(IReadOnlyList<Row> Waiting, IReadOnlyList<Row> Moving, IReadOnlyList<Row> Finished, IReadOnlyList<Row> Earlier, IReadOnlyDictionary<string, string> Opens, IReadOnlyList<Row>? Steps = null)
    {
        public IReadOnlyList<Row> Owing => [.. Waiting, .. (Steps ?? []).Where(s => s.State == RowState.NeedsYou)];
        public int Owed => Owing.Count;
        /// <summary>The place of the oldest of what waits on root (a step names its own, a card or a line its entry in `Opens`): where the strip's count goes.</summary>
        public string? OldestOpens => Owing.OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal).Select(r => r.Opens ?? Opens.GetValueOrDefault(r.Id)).FirstOrDefault(p => p is not null);
    }

    /// <summary>A row's moment: when it began waiting or ended, else when it was last known.</summary>
    internal static DateTimeOffset At(Row row) => row.Since ?? row.Evidence.AsOf;

    /// <summary>The selection: Waiting is what needs root, the oldest first; Moving is what works or waits, the oldest first; Finished is what ended after `seen`,
    /// the newest first; Earlier is what is idle or ended before it, the newest first. `Opens` maps each entry to the session of its line. </summary>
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
        var entries = lines.Where(l => !(l.State == RowState.NeedsYou && l.Subject is { } s && standingOn.Contains(s))).Concat(cards).ToList();
        bool Over(Row r) => r.State is RowState.Done or RowState.Failed or RowState.Stopped;
        IReadOnlyList<Row> Oldest(Func<Row, bool> where) => [.. entries.Where(where).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)];
        IReadOnlyList<Row> Newest(Func<Row, bool> where) => [.. entries.Where(where).OrderByDescending(At).ThenBy(r => r.Id, StringComparer.Ordinal)];
        var opens = new Dictionary<string, string>();
        foreach (var entry in entries)
            if ((entry.Kind == "line" ? entry.Subject : LineOf(entry)) is { } line) opens[entry.Id] = $"session/{line}";
        return new Chosen(
            Oldest(r => r.State == RowState.NeedsYou),
            Oldest(r => r.State is RowState.Working or RowState.Waiting),
            Newest(r => Over(r) && At(r) > seen),
            Newest(r => r.State == RowState.Idle || Over(r) && At(r) <= seen),
            opens, [.. all.Where(r => r.Kind == "start").OrderBy(r => r.Id, StringComparer.Ordinal)]);
    }
}
