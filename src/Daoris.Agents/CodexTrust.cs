using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace Daoris.Agents;

/// <summary>Marks a folder as a trusted project in a Codex account home's `config.toml`, so Codex does not refuse the folder Daoris starts it in (an untrusted folder runs read-only and rejects the agent's own commands).
/// What Codex may do stays the run's mode. The edit is by line for the one table shape, `[projects."path"]` with `trust_level = "trusted"`: every other byte stays, a duplicate table for the path is merged into the first, the write is a
/// temporary file then a rename, and one write runs at a time per file. Taken from Orca's project-trust edit (`config-toml-project-trust.ts` and its duplicate repair, MIT): the table shape, the in-place replace, the append, the repair;
/// its hook trust, ledger and worker are left out.</summary>
internal static partial class CodexTrust
{
    const string Level = "trust_level = \"trusted\"";

    static readonly ConcurrentDictionary<string, object> Writing = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    [GeneratedRegex("""^\s*\[\s*projects\s*\.\s*(?:"((?:[^"\\]|\\.)*)"|'([^']*)')\s*\]\s*(?:#.*)?$""")]
    private static partial Regex ProjectHeader();

    [GeneratedRegex("""^\s*(?:trust_level|"trust_level"|'trust_level')\s*=""")]
    private static partial Regex LevelKey();

    /// <summary>Marks <paramref name="folder"/> trusted in the home's config, unless it already is (then no byte is written). Null where nothing went wrong, else why the file was left as it was (the start goes on).</summary>
    public static string? Mark(string home, string folder)
    {
        var path = Path.GetFullPath(Path.Combine(home, "config.toml"));
        lock (Writing.GetOrAdd(path, _ => new object()))
        {
            try
            {
                var exists = File.Exists(path);
                var before = exists ? File.ReadAllText(path) : "";
                var after = Upsert(before, Path.GetFullPath(folder));
                if (exists && after == before) return null;
                var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
                try
                {
                    File.WriteAllText(temporary, after, new UTF8Encoding(false));
                    File.Move(temporary, path, overwrite: true);
                }
                finally { File.Delete(temporary); }
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "the config could not be written"; }
        }
    }

    internal static string Upsert(string text, string folder)
    {
        var eol = text.Contains("\r\n") ? "\r\n" : "\n";
        var cr = eol == "\r\n" ? "\r" : "";
        var lines = text.Split('\n').ToList();
        var heads = new List<(int Line, bool Ours)>();
        string? open = null;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (open is null && line.TrimStart().StartsWith('['))
                heads.Add((i, ProjectHeader().Match(line) is { Success: true } m && Same(Unquote(m), folder)));
            open = Scan(line, open);
        }
        var ours = heads.Where(h => h.Ours).Select(h => h.Line).ToList();
        if (ours.Count == 0)
        {
            var head = $"[projects.\"{folder.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"]";
            var gap = text.Length == 0 ? "" : !text.EndsWith('\n') ? eol + eol : text.EndsWith(eol + eol) ? "" : eol;
            return text + gap + head + eol + Level + eol;
        }
        int End(int line) => heads.FirstOrDefault(h => h.Line > line) is { Line: > 0 } next ? next.Line : lines.Count;
        var first = ours[0];
        var kept = new List<string>();
        var set = false;
        foreach (var line in lines.GetRange(first + 1, End(first) - first - 1))
        {
            if (!LevelKey().IsMatch(line)) kept.Add(line);
            else if (!set) { kept.Add(line.TrimEnd('\r') == Level ? line : Level + cr); set = true; }   // a second trust_level in one table is dropped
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
        return text.EndsWith('\n') && !joined.EndsWith('\n') ? joined + "\n" : joined;
    }

    static string Unquote(Match m) => m.Groups[2].Success ? m.Groups[2].Value : Regex.Replace(m.Groups[1].Value, @"\\(.)", e => e.Groups[1].Value);

    static bool Same(string a, string b) =>
        string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // The state a line leaves a multi-line string in: the delimiter still open, or none (a comment and a one-line string end at their line).
    static string? Scan(string line, string? open)
    {
        for (var i = 0; i < line.Length;)
        {
            if (open is not null)
            {
                var close = line.IndexOf(open, i, StringComparison.Ordinal);
                if (close < 0) return open;
                (i, open) = (close + 3, null);
            }
            else if (line[i] == '#') break;
            else if (line[i] is '"' or '\'')
            {
                var quote = line[i];
                if (string.CompareOrdinal(line, i, new string(quote, 3), 0, 3) == 0) (i, open) = (i + 3, new string(quote, 3));
                else { for (i++; i < line.Length && line[i] != quote; i++) if (quote == '"' && line[i] == '\\') i++; i++; }
            }
            else i++;
        }
        return open;
    }
}
