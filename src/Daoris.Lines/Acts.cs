using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daoris.Lines;

/// <summary>What a builder's permission ask comes to as an act of the closed kinds: `Kind` null is nothing the policy restricts (an act inside
/// the line's copy that the table knows), else a kind Work's judge reads. Paths are the places the ask names, resolved against the copy.</summary>
internal sealed record Classed(string? Kind, IReadOnlyList<string> Paths);

/// <summary>The act classifier: a small table from (tool, detail) to a kind. The strictest kind a command shows wins; what the table cannot
/// class is `unclassed`, which the judge reads as the owner's.</summary>
internal static partial class Acts
{
    public const string Unclassed = "unclassed", Push = "remote.push", Rewrite = "history.rewrite", Widen = "reach.widen", Delete = "data.delete";

    static readonly string[] Strictest = [Rewrite, Delete, Push, Widen];
    static readonly HashSet<string> Shell = new(["bash", "shell", "powershell", "pwsh", "execute", "terminal", "cmd"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Writes = new(["write", "edit", "multiedit", "notebookedit", "apply_patch", "applypatch", "create"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Deletes = new(["delete", "remove"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Reads = new(["read", "glob", "grep", "ls", "list", "notebookread"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> DeleteVerbs = new(["rm", "rmdir", "del", "rd", "remove-item", "erase"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Safe = new(
    [
        "git", "dotnet", "npm", "npx", "node", "pnpm", "yarn", "cargo", "go", "make", "ls", "dir", "cat", "type", "head", "tail", "grep", "rg", "find",
        "echo", "pwd", "cd", "mkdir", "touch", "cp", "mv", "sed", "awk", "sort", "wc", "diff", "test", "true", "tsc", "cmake", "python", "python3",
        .. DeleteVerbs,
    ], StringComparer.OrdinalIgnoreCase);

    // `git` then its options (an option may take one word: `-C dir`), then the subcommand.
    const string Git = @"\bgit\s+(?:-\S+\s+(?:[^-\s]\S*\s+)?)*";
    [GeneratedRegex(Git + @"push\b")] private static partial Regex PushCommand();
    [GeneratedRegex(@"(?:--force\b|--force-with-lease|(?<=\s)-f\b|(?<=\s)\+[^\s+])")] private static partial Regex Forced();
    [GeneratedRegex(Git + @"(?:reset|filter-branch)\b")] private static partial Regex ResetCommand();
    [GeneratedRegex(@"(?<![\w/.-])(?:main|master|trunk|develop|release[\w/.-]*|origin/\S+)(?![\w-])")] private static partial Regex Shared();
    [GeneratedRegex(Git + @"clean\b")] private static partial Regex CleanCommand();
    [GeneratedRegex(@"&&|\|\||[;|\n]")] private static partial Regex Segments();

    public static Classed Classify(string tool, string detail, string copy)
    {
        var json = Parse(detail);
        if (tool.StartsWith("mcp__daoris__", StringComparison.OrdinalIgnoreCase) && tool["mcp__daoris__".Length..] is "ask" or "say") return new(null, []);
        if (Shell.Contains(tool)) return Command(json is null ? detail : Text(json, "command", "cmd") ?? detail, copy);
        var paths = Named(json).Select(p => Resolve(p, copy)).ToList();
        if (Writes.Contains(tool)) return paths.Count == 0 ? new(Unclassed, paths) : new(paths.All(p => Inside(p, copy)) ? null : Widen, paths);
        if (Deletes.Contains(tool)) return paths.Count == 0 ? new(Unclassed, paths) : new(paths.All(p => Inside(p, copy)) ? null : Delete, paths);
        if (Reads.Contains(tool)) return new(paths.All(p => Inside(p, copy)) ? null : Widen, paths);
        return new(Unclassed, paths);
    }

    static Classed Command(string command, string copy)
    {
        var kinds = new HashSet<string>();
        var paths = new List<string>();
        if (PushCommand().IsMatch(command)) kinds.Add(Forced().IsMatch(command) ? Rewrite : Push);
        if (ResetCommand().IsMatch(command) && Shared().IsMatch(command)) kinds.Add(Rewrite);
        var known = true;
        foreach (var segment in Segments().Split(command))
        {
            var words = segment.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('"', '\'')).ToList();
            while (words.Count > 0 && words[0].Contains('=') && !words[0].StartsWith('-') && !words[0].Contains('/')) words.RemoveAt(0);   // VAR=x prefixes
            if (words.Count == 0) continue;
            var verb = Path.GetFileName(words[0].Replace('\\', '/'));
            known &= Safe.Contains(verb) || Safe.Contains(Path.GetFileNameWithoutExtension(verb));
            var deleting = DeleteVerbs.Contains(verb) || verb == "git" && CleanCommand().IsMatch(segment);
            foreach (var word in words.Skip(1).Where(PathLike))
            {
                var path = Resolve(word, copy);
                paths.Add(path);
                if (!Inside(path, copy)) kinds.Add(deleting ? Delete : Widen);
            }
            if (deleting && words.Skip(1).Any(w => w.StartsWith('~') || w.StartsWith('$') || w.StartsWith('%'))) kinds.Add(Delete);
        }
        var kind = Strictest.FirstOrDefault(kinds.Contains) ?? (known ? null : Unclassed);
        return new(kind, paths);
    }

    /// <summary>A word that names a place beyond a bare relative name: rooted, a drive, home or a variable, or one that climbs out with `..`.</summary>
    static bool PathLike(string word)
    {
        if (word.StartsWith('-') || word.Contains("://")) return false;
        return word.StartsWith('/') || word.StartsWith('\\') || word.StartsWith('~') || word.StartsWith('$') || word.StartsWith('%')
            || word.Length > 1 && word[1] == ':' && char.IsLetter(word[0])
            || word.Split('/', '\\').Contains("..");
    }

    static string Resolve(string path, string copy)
    {
        if (path.StartsWith('~') || path.StartsWith('$') || path.StartsWith('%')) return path;   // home or a variable: beyond the copy
        try { return Path.GetFullPath(path, copy); }
        catch (ArgumentException) { return path; }
    }

    static bool Inside(string path, string copy)
    {
        if (path.StartsWith('~') || path.StartsWith('$') || path.StartsWith('%')) return false;
        var root = Path.GetFullPath(copy).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var compare = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return path.Equals(root, compare) || path.StartsWith(root + Path.DirectorySeparatorChar, compare);
    }

    static JsonElement? Parse(string detail)
    {
        try { return JsonDocument.Parse(detail).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    static string? Text(JsonElement? json, params string[] names) =>
        json is { ValueKind: JsonValueKind.Object } o ? names.Select(n => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null).FirstOrDefault(v => v is not null) : null;

    static IEnumerable<string> Named(JsonElement? json)
    {
        if (json is not { ValueKind: JsonValueKind.Object } o) yield break;
        foreach (var name in new[] { "file_path", "filePath", "path", "notebook_path", "file" })
            if (o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s) yield return s;
        if (o.TryGetProperty("paths", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var item in list.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s) yield return s;
    }
}
