using System.Text;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Every row source's current rows as text, one row a line: id, kind, state, what it waits on, since, deadline, title, separated by
/// tabs; a row's children follow it, indented by two spaces. Until the views service exists (a later slice) this reads each source's
/// snapshot directly: a source is read until it has been quiet a moment.</summary>
static class RowsText
{
    static readonly TimeSpan First = TimeSpan.FromMilliseconds(700), Quiet = TimeSpan.FromMilliseconds(150);

    public static async Task<string> OfAsync(IReadOnlyList<IRowSource> sources, string? kind, CancellationToken ct)
    {
        var all = (await Task.WhenAll(sources.Select(s => SnapshotAsync(s, ct)))).SelectMany(r => r).ToDictionary(r => r.Id, r => r);
        var children = all.Values.SelectMany(r => r.Children).ToHashSet();
        var shown = kind is null ? all.Values.Where(r => !children.Contains(r.Id)) : all.Values.Where(r => r.Kind == kind);
        var text = new StringBuilder();
        foreach (var row in shown.OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal)) Print(text, row, all, 0, []);
        return text.ToString().TrimEnd('\n');
    }

    static async Task<List<Row>> SnapshotAsync(IRowSource source, CancellationToken ct)
    {
        var rows = new Dictionary<string, Row>();
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        idle.CancelAfter(First);
        try
        {
            await foreach (var change in source.Watch(idle.Token))
            {
                if (change is Upserted u) rows[u.Row.Id] = u.Row;
                else if (change is Removed r) rows.Remove(r.Id);
                idle.CancelAfter(Quiet);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        return [.. rows.Values];
    }

    static void Print(StringBuilder text, Row row, Dictionary<string, Row> all, int depth, HashSet<string> path)
    {
        text.Append(' ', depth * 2).Append(string.Join('\t', row.Id, row.Kind, row.State, row.WaitsOn is { } w ? Say(w) : "", Time(row.Since), Time(row.Deadline), Say(row.Title))).Append('\n');
        if (!path.Add(row.Id)) return;
        foreach (var child in row.Children)
            if (all.TryGetValue(child, out var found)) Print(text, found, all, depth + 1, path);
        path.Remove(row.Id);
    }

    static string Time(DateTimeOffset? at) => at is { } t ? t.ToString("O") : "";

    /// <summary>Authored content as written; chrome as its key and arguments (the catalogues are the window's).</summary>
    static string Say(Text text) => (text.Authored ?? Say(text.Words!)).ReplaceLineEndings(" ");

    /// <summary>Chrome as its key and arguments, as the rows print it.</summary>
    public static string Say(Words words) => words.Key + (words.Args is { Count: > 0 } a ? " " + string.Join(' ', a.Select(p => $"{p.Key}={p.Value}")) : "")
        + (words.Times is { Count: > 0 } times ? " " + string.Join(' ', times.Select(p => $"{p.Key}={p.Value:O}")) : "")
        + (words.Parts is { Count: > 0 } parts ? " " + string.Join(' ', parts.Select(p => $"{p.Key}=({Say(p.Value)})")) : "");
}
