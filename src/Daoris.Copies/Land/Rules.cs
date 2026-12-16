using Daoris.Kernel;

namespace Daoris.Copies;

public sealed record MergeRules(string[] Generated, Dictionary<string, string> Records)
{
    public string? Invalid()
    {
        foreach (var glob in Generated)
            if (string.IsNullOrWhiteSpace(glob) || glob.StartsWith('!') || glob.IndexOfAny(['\\', '[', ']']) >= 0 ||
                glob.Trim('/').Split('/').Any(s => s is "" or "." or ".." || s.Contains("**") && s != "**"))
                return $"Invalid delivery.generated pattern '{glob}'.";
        foreach (var (path, column) in Records)
            if (string.IsNullOrWhiteSpace(column) || string.IsNullOrWhiteSpace(path) || path.Contains('\\') ||
                path.Split('/').Any(s => s is "" or "." or "..") || IsGenerated(path))
                return $"Give delivery.records a distinct file and an id column for '{path}'.";
        return null;
    }

    // Use the kernel's word glob within a path segment. Only ** crosses a slash.
    public bool IsGenerated(string path)
    {
        var parts = path.Split('/');
        foreach (var glob in Generated)
        {
            var folder = glob.EndsWith('/');
            var pattern = glob.Trim('/');
            if (!glob.TrimEnd('/').Contains('/'))
            {
                if (folder ? parts.SkipLast(1).Any(s => Glob.Word(pattern, s)) : Glob.Word(pattern, parts[^1])) return true;
                continue;
            }
            var positions = new HashSet<int> { 0 };
            foreach (var segment in pattern.Split('/'))
            {
                if (positions.Count == 0) break;
                if (segment == "**")
                {
                    for (var i = positions.Min(); i <= parts.Length; i++) positions.Add(i);
                }
                else positions = [.. positions.Where(i => i < parts.Length && Glob.Word(segment, parts[i])).Select(i => i + 1)];
            }
            if (folder ? positions.Any(i => i < parts.Length) : positions.Contains(parts.Length)) return true;
        }
        return false;
    }

    sealed record Table(string Prefix, string Suffix, Dictionary<string, string> Entries);

    static Table? Parse(string text, string column)
    {
        if (text.Contains('\0') || text.Contains('\uFFFD')) return null;
        var lines = text.Split('\n');
        static string[] Cells(string line) => line.Trim().Trim('|').Split('|', StringSplitOptions.TrimEntries);
        Table? found = null;
        for (var i = 0; i + 1 < lines.Length; i++)
        {
            if (!lines[i].StartsWith('|') || !lines[i + 1].StartsWith('|')) continue;
            var header = Cells(lines[i]);
            var key = Array.IndexOf(header, column);
            if (key < 0 || !Cells(lines[i + 1]).All(c => c.Trim(':').Length >= 3 && c.Trim(':').All(ch => ch == '-'))) continue;
            if (found is not null || Array.LastIndexOf(header, column) != key) return null;
            var entries = new Dictionary<string, string>();
            var end = i + 2;
            for (; end < lines.Length && lines[end].StartsWith('|'); end++)
            {
                var cells = Cells(lines[end]);
                if (cells.Length <= key || cells[key].Length == 0 || !entries.TryAdd(cells[key], lines[end])) return null;
            }
            found = new(string.Join('\n', lines[..(i + 2)]), string.Join('\n', lines[end..]), entries);
        }
        return found;
    }

    // An absent key is a deletion. Never resurrect it just because the other
    // writer still has the old row. Prose outside the table must agree too.
    public static string? Rows(string column, string before, string line, string change)
    {
        if (Parse(before, column) is not { } b || Parse(line, column) is not { } l || Parse(change, column) is not { } c)
            return null;
        var conflict = false;
        string? Choose(string? old, string? left, string? right)
        {
            if (left == right || old == right) return left;
            if (old == left) return right;
            conflict = true;
            return null;
        }
        var result = new List<string?> { Choose(b.Prefix, l.Prefix, c.Prefix) };
        foreach (var key in l.Entries.Keys.Union(c.Entries.Keys))
            if (Choose(b.Entries.GetValueOrDefault(key), l.Entries.GetValueOrDefault(key), c.Entries.GetValueOrDefault(key)) is { } row)
                result.Add(row);
        result.Add(Choose(b.Suffix, l.Suffix, c.Suffix));
        return conflict ? null : string.Join('\n', result);
    }
}
