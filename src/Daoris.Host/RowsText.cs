using System.Text;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Every row source's current rows as text, one row a line: id, kind, state, what it waits on, since, deadline, title, separated by
/// tabs; a row's children follow it, indented by two spaces. The rows are the units' alone, never the owner's window (the assistant's conversation, the composers, the set-up): the command line is anonymous. Each
/// source's snapshot is what its feed yields before it would wait, read with no timer.</summary>
static class RowsText
{
    public static async Task<string> OfAsync(IReadOnlyList<IRowSource> sources, string? kind, CancellationToken ct)
    {
        var all = (await Task.WhenAll(sources.Select(s => SnapshotAsync(s, ct)))).SelectMany(r => r).ToDictionary(r => r.Id, r => r);
        var children = all.Values.SelectMany(r => r.Children).ToHashSet();
        var shown = kind is null ? all.Values.Where(r => !children.Contains(r.Id)) : all.Values.Where(r => r.Kind == kind);
        var text = new StringBuilder();
        foreach (var row in shown.OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal)) Print(text, row, all, 0, []);
        return text.ToString().TrimEnd('\n');
    }

    /// <summary>A feed yields its snapshot before it waits: the rows come back already completed, and the first that would wait ends the snapshot.</summary>
    static async Task<List<Row>> SnapshotAsync(IRowSource source, CancellationToken ct)
    {
        var rows = new Dictionary<string, Row>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var feed = source.Watch(stop.Token).GetAsyncEnumerator(stop.Token);
        while (true)
        {
            var next = feed.MoveNextAsync();
            if (!next.IsCompleted)
            {
                stop.Cancel();
                try { await next; } catch (OperationCanceledException) { }
                break;
            }
            if (!next.Result) break;
            if (feed.Current is Upserted u) rows[u.Row.Id] = u.Row;
            else if (feed.Current is Removed r) rows.Remove(r.Id);
        }
        ct.ThrowIfCancellationRequested();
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
