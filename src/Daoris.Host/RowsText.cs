using System.Text;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Every row source's current rows as text, one row a line: id, kind, state, what it waits on, since, deadline, title, separated by
/// tabs; a row's children follow it, indented by two spaces. The rows are the views service's snapshot of what its sources published so far.</summary>
static class RowsText
{
    public static string Of(IReadOnlyList<Row> rows, string? kind)
    {
        var all = rows.ToDictionary(r => r.Id, r => r);
        var children = all.Values.SelectMany(r => r.Children).ToHashSet();
        var shown = kind is null ? all.Values.Where(r => !children.Contains(r.Id)) : all.Values.Where(r => r.Kind == kind);
        var text = new StringBuilder();
        foreach (var row in shown.OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal)) Print(text, row, all, 0, []);
        return text.ToString().TrimEnd('\n');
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
