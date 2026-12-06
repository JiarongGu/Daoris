using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace Daoris.Agents;

/// <summary>Marks a folder as a trusted project in a Codex account home's `config.toml`, so Codex does not refuse the folder Daoris starts it in (an untrusted folder runs read-only and rejects the agent's own commands).
/// What Codex may do stays the run's mode. The edit is by line for the one table shape, `[projects."path"]` with `trust_level = "trusted"`: every other byte stays (a byte order mark too), a duplicate table for the path is merged into
/// the first, the write is a temporary file then a rename, and one write runs at a time per file. It never guesses: a projects form it does not understand, or a folder the owner marked untrusted, leaves the file as it was and is
/// said. Taken from Orca's project-trust edit (`config-toml-project-trust.ts` and its duplicate repair, MIT): the table shape, the in-place replace, the append, the repair; its hook trust, ledger and worker are left out.</summary>
internal static partial class CodexTrust
{
    const string Level = "trust_level = \"trusted\"";
    const string Key = """(?:[A-Za-z0-9_-]+|"(?:[^"\\]|\\.)*"|'[^']*')""";

    static readonly ConcurrentDictionary<string, object> Writing = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    // A whole table header: its keys, nothing after but a comment (so `[1],` in an array is no header).
    [GeneratedRegex("^\\s*\\[\\[?\\s*" + Key + "(?:\\s*\\.\\s*" + Key + ")*\\s*\\]\\]?\\s*(?:#.*)?$")]
    private static partial Regex Header();

    [GeneratedRegex("""^\s*\[\[?\s*(?:projects|"projects"|'projects')\s*[.\]]""")]
    private static partial Regex OfProjects();

    [GeneratedRegex("""^\s*(?:projects|"projects"|'projects')\s*[.=]""")]
    private static partial Regex ProjectsKey();

    [GeneratedRegex("""^\s*\[\s*projects\s*\.\s*(?:"((?:[^"\\]|\\.)*)"|'([^']*)')\s*\]\s*(?:#.*)?$""")]
    private static partial Regex ProjectHeader();

    [GeneratedRegex("""^\s*(?:trust_level|"trust_level"|'trust_level')\s*=""")]
    private static partial Regex LevelKey();

    [GeneratedRegex("""^\s*(?:trust_level|"trust_level"|'trust_level')\s*=\s*(?:"([^"]*)"|'([^']*)')\s*(?:#.*)?$""")]
    private static partial Regex LevelValue();

    /// <summary>Marks <paramref name="folder"/> trusted in the home's config, unless it already is (then no byte is written). Null where the folder is trusted after; else why the file was left as it was.</summary>
    public static string? Mark(string home, string folder)
    {
        var path = Path.GetFullPath(Path.Combine(home, "config.toml"));
        lock (Writing.GetOrAdd(path, _ => new object()))
        {
            try
            {
                var exists = File.Exists(path);
                var bytes = exists ? File.ReadAllBytes(path) : [];
                var mark = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
                var before = Encoding.UTF8.GetString(bytes, mark ? 3 : 0, bytes.Length - (mark ? 3 : 0));
                var (after, why) = Upsert(before, Path.GetFullPath(folder));
                if (why is not null) return why;
                if (exists && after == before) return null;
                var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
                try
                {
                    File.WriteAllBytes(temporary, [.. (mark ? Encoding.UTF8.Preamble.ToArray() : []), .. Encoding.UTF8.GetBytes(after)]);
                    File.Move(temporary, path, overwrite: true);
                }
                finally { File.Delete(temporary); }
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "the config could not be written"; }
        }
    }

    internal static (string Text, string? Why) Upsert(string text, string folder)
    {
        var eol = text.Contains("\r\n") ? "\r\n" : "\n";
        var cr = eol == "\r\n" ? "\r" : "";
        var lines = text.Split('\n').ToList();
        var heads = new List<(int Line, bool Ours)>();
        var unknown = false;
        string? open = null;
        var depth = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (open is not null || depth > 0 || !Header().IsMatch(line))
            {
                if (open is null && depth == 0 && ProjectsKey().IsMatch(line)) unknown = true;
                (open, depth) = Scan(line, open, depth);
                continue;
            }
            var simple = ProjectHeader().Match(line);
            if (OfProjects().IsMatch(line) && (!simple.Success || simple.Groups[1].Value.Contains("\\u", StringComparison.OrdinalIgnoreCase))) unknown = true;
            heads.Add((i, simple.Success && Same(Unquote(simple), folder)));
        }
        if (unknown) return (text, "the file holds a projects form the edit does not understand");
        var ours = heads.Where(h => h.Ours).Select(h => h.Line).ToList();
        if (ours.Count == 0)
        {
            var head = $"[projects.\"{folder.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"]";
            var gap = text.Length == 0 ? "" : !text.EndsWith('\n') ? eol + eol : text.EndsWith(eol + eol) ? "" : eol;
            return (text + gap + head + eol + Level + eol, null);
        }
        int End(int line) => heads.FirstOrDefault(h => h.Line > line) is { Line: > 0 } next ? next.Line : lines.Count;
        var ownLines = ours.SelectMany(h => lines.GetRange(h + 1, End(h) - h - 1)).Where(l => LevelKey().IsMatch(l)).ToList();
        if (ownLines.Any(l => LevelValue().Match(l.TrimEnd('\r')) is { Success: true } v && (v.Groups[1].Success ? v.Groups[1].Value : v.Groups[2].Value) == "untrusted"))
            return (text, "the folder is marked untrusted");   // the owner's choice wins
        var first = ours[0];
        var kept = new List<string>();
        var set = false;
        foreach (var line in lines.GetRange(first + 1, End(first) - first - 1))
        {
            if (!LevelKey().IsMatch(line)) kept.Add(line);
            else if (!set) { kept.Add(IsTrusted(line) ? line : Level + cr); set = true; }   // a second trust_level in one table is dropped
        }
        if (!set) kept.Insert(0, Level + cr);
        // A later table for the same path keeps what it had but its trust level, after the first one's last key.
        var carried = ours.Skip(1).SelectMany(h => lines.GetRange(h + 1, End(h) - h - 1)).Where(l => l.Trim().Length > 0 && !LevelKey().IsMatch(l));
        kept.InsertRange(kept.FindLastIndex(l => l.Trim().Length > 0) + 1, carried);
        var dropped = ours.Skip(1).SelectMany(h => Enumerable.Range(h, End(h) - h)).ToHashSet();
        var result = lines.GetRange(0, first + 1);
        result.AddRange(kept);
        result.AddRange(Enumerable.Range(End(first), lines.Count - End(first)).Where(i => !dropped.Contains(i)).Select(i => lines[i]));
        var joined = string.Join('\n', result);
        return (text.EndsWith('\n') && !joined.EndsWith('\n') ? joined + "\n" : joined, null);
    }

    static bool IsTrusted(string line) =>
        LevelValue().Match(line.TrimEnd('\r')) is { Success: true } v && (v.Groups[1].Success ? v.Groups[1].Value : v.Groups[2].Value) == "trusted";

    static string Unquote(Match m) => m.Groups[2].Success ? m.Groups[2].Value : Regex.Replace(m.Groups[1].Value, @"\\(.)", e => e.Groups[1].Value);

    static bool Same(string a, string b) =>
        string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // The state a line leaves: a multi-line string's delimiter still open, and how deep in a multi-line array (a comment and a one-line string end at their line).
    static (string? Open, int Depth) Scan(string line, string? open, int depth)
    {
        for (var i = 0; i < line.Length;)
        {
            if (open is not null)
            {
                var close = line.IndexOf(open, i, StringComparison.Ordinal);
                if (close < 0) return (open, depth);
                (i, open) = (close + 3, null);
            }
            else if (line[i] == '#') break;
            else if (line[i] is '"' or '\'')
            {
                var quote = line[i];
                if (string.CompareOrdinal(line, i, new string(quote, 3), 0, 3) == 0) (i, open) = (i + 3, new string(quote, 3));
                else { for (i++; i < line.Length && line[i] != quote; i++) if (quote == '"' && line[i] == '\\') i++; i++; }
            }
            else
            {
                depth = Math.Max(0, depth + (line[i] == '[' ? 1 : line[i] == ']' ? -1 : 0));
                i++;
            }
        }
        return (open, depth);
    }
}
