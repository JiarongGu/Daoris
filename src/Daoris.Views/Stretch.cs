using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>A stretch of work between two passages of words. One line counts what it folds away. What a person follows stands beside it:
/// the latest act while the stretch grows, whatever still runs, each door, and the latest few changes.</summary>
static class Stretch
{
    /// <summary>A longer one splits, so no line counts more than a person would open.</summary>
    public const int Most = 100;
    const int Changes = 6;

    static readonly (string Key, Deed[] Of)[] kinds =
    [
        ("changed", [Deed.Write, Deed.Edit, Deed.Delete, Deed.Move]), ("read", [Deed.Read]), ("searched", [Deed.Search, Deed.List]),
        ("ran", [Deed.Run]), ("web", [Deed.Fetch, Deed.WebSearch]), ("delegated", [Deed.Delegate]), ("used", [Deed.Other]), ("planned", [Deed.Plan]),
    ];

    /// <summary>The rows that differ now: any line that folds or stands anew, and the stretch itself.</summary>
    public static IEnumerable<Row> Fold(Row work, IReadOnlyList<(Row Line, Act? Act)> lines, bool growing, long pos)
    {
        var folds = new bool[lines.Count];
        var changes = 0;
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            var (line, act) = lines[i];
            var stands = growing && i == lines.Count - 1
                || act is not null && (line.Ended is null || act.Door || act.Changes && changes++ < Changes);
            folds[i] = !stands;
        }
        // A count of one says less than the line it would hide.
        if (folds.Count(f => f) < 2) Array.Clear(folds);
        foreach (var (i, (line, _)) in lines.Index())
            if (line.Folded != folds[i]) yield return line with { Version = pos, Folded = folds[i] };
        var hidden = lines.Where((_, i) => folds[i]).ToList();
        var counts = Count(lines, hidden).ToArray();
        var failed = hidden.Count(l => l.Act is { Failed: true });
        yield return work with
        {
            Version = pos, At = lines.Max(l => l.Line.At), Ended = growing ? null : lines.Max(l => l.Line.Ended ?? l.Line.At),
            Counts = counts.Length == 0 ? null : counts,
            Trouble = failed == 0 ? null : Words.Count("did.failed", failed),
            Delta = hidden.Any(l => l.Act is { Changes: true }) ? Total(lines.Select(l => l.Line.Delta)) : null,
        };
    }

    // A kind with something folded away counts all of its own, so the number holds however many of them stand.
    static IEnumerable<Words> Count(IReadOnlyList<(Row Line, Act? Act)> lines, List<(Row Line, Act? Act)> hidden)
    {
        var any = false;
        foreach (var (key, deeds) in kinds)
        {
            bool Is((Row Line, Act? Act) line) => line.Act is { Door: false } act && deeds.Contains(act.Does);
            if (!hidden.Any(Is)) continue;
            any = true;
            var all = lines.Where(Is).ToList();
            yield return Words.Count($"did.{key}", key is "changed" or "read" ? all.SelectMany(l => l.Act!.Places).Distinct().Count() : all.Count);
        }
        if (hidden.Count(l => l.Line.Kind == "diagnostic") is > 0 and var unread) yield return Words.Count("did.unreadable", unread);
        else if (!any && hidden.Count > 0) yield return Words.Count("did.thought", hidden.Count);
    }

    static Delta? Total(IEnumerable<Delta?> parts) =>
        parts.OfType<Delta>().Aggregate((Delta?)null, (sum, part) => new((sum?.Added ?? 0) + part.Added, (sum?.Removed ?? 0) + part.Removed));
}
