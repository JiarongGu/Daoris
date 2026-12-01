using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>Home as a pure function over the rows the units judged: which rows stand in which of three sections, in what order. It computes no
/// state, wait, deadline or act; it only chooses and orders by the fields the rows already carry.</summary>
public static class HomePlace
{
    public const string Waiting = "section/waiting", Moving = "section/moving", Finished = "section/finished", CaughtUpVerb = "caught-up";

    /// <summary>A row's moment: when it began waiting or ended, else when it was last known.</summary>
    internal static DateTimeOffset At(Row row) => row.Since ?? row.Evidence.AsOf;

    /// <summary>The ids of each section, top-level rows only (a row another names as its child stands under it, not on Home). Waiting on you is
    /// every row that needs the owner, the oldest first; Moving now is what works or waits, the oldest first; Finished since you left is
    /// what ended after `seen`, the newest first.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Sections(IEnumerable<Row> rows, DateTimeOffset seen)
    {
        var all = rows.ToList();
        var children = all.SelectMany(r => r.Children).ToHashSet();
        var top = all.Where(r => !children.Contains(r.Id)).ToList();
        IReadOnlyList<string> Ids(IEnumerable<Row> chosen) => [.. chosen.Select(r => r.Id)];
        return new Dictionary<string, IReadOnlyList<string>>
        {
            [Waiting] = Ids(top.Where(r => r.State == RowState.NeedsYou).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)),
            [Moving] = Ids(top.Where(r => r.State is RowState.Working or RowState.Waiting).OrderBy(At).ThenBy(r => r.Id, StringComparer.Ordinal)),
            [Finished] = Ids(top.Where(r => r.State is RowState.Done or RowState.Failed && At(r) > seen).OrderByDescending(At).ThenBy(r => r.Id, StringComparer.Ordinal)),
        };
    }

    public static readonly IReadOnlyList<(string Id, string Title)> Titles =
        [(Waiting, "views.home.waiting"), (Moving, "views.home.moving"), (Finished, "views.home.finished")];
}
