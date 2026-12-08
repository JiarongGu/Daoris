using Daoris.Access;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Work;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daoris.Sessions;

/// <summary>A permission ask as the one ruler for commands reads it (Work keeps the rules and their answers): the simple commands it lowers to, each an argv, or
/// none where it cannot be lowered or runs beyond the copy (then no rule matches it and root answers); the places a file tool names, which root's
/// card says; the directory its relative places are read from, none where the ask says none; and the copy's root, none where its links cannot be followed.</summary>
internal sealed record CommandText(IReadOnlyList<IReadOnlyList<string>>? Parts, IReadOnlyList<string> Places, string? Cwd, string? Root)
{
    /// <summary>The narrow patterns root's card suggests, one a part and five at most, as Claude Code's "don't ask again" does; none where a part runs another
    /// command or holds a word no pattern can say.</summary>
    public IReadOnlyList<string>? Suggested => Parts is { Count: > 0 and <= Suggestion.Most } parts && parts.Select(Matcher.Suggest).ToList() is var all && all.All(s => s is not null)
        ? [.. all.OfType<string>()] : null;

    /// <summary>The act's command: the parts with where they are read from and the copy's root; none where the ask could not be lowered.</summary>
    public ActCommand? Command => Parts is null ? null : new(Parts, Cwd, Root);
}

/// <summary>Reads a permission ask as the provider sends it into what the act holds, failing closed: a shell tool's text and its own argv lower through the kernel's one grammar (`Shell`). A known file tool is the tool and the places it
/// names; any other tool, its name and its arguments; a tool with no name is opaque. Places are read from the directory the ask says (Codex's `cwd`), one outside
/// the copy leaving the ask unmatchable; where it says none (Claude's, whose shell keeps a `cd` Daoris may never see), only a whole path is placed.</summary>
internal static class Patterns
{
    /// <summary>The shell tools, each with whether it reads PowerShell's grammar.</summary>
    static readonly Dictionary<string, bool> Shells = new(StringComparer.OrdinalIgnoreCase) { ["Bash"] = false, ["PowerShell"] = true, ["exec_command"] = OperatingSystem.IsWindows() };
    /// <summary>The tools that name a place, read as the tool and its place; any other tool is its name and all its arguments.</summary>
    static readonly HashSet<string> Files = new(["Read", "Edit", "Write", "MultiEdit", "NotebookEdit", "Grep", "Glob"], StringComparer.OrdinalIgnoreCase);

    public static CommandText Read(string tool, string detail, string copy)
    {
        var json = Parse(detail);
        var root = CopyPaths.Real(copy);
        var said = tool.Equals("exec_command", StringComparison.OrdinalIgnoreCase) ? Text(json, "cwd") : null;   // only Codex's shell tool says where it runs
        var cwd = said is null ? null : Resolved(said, copy);
        if (said is not null && (cwd is null || root is null || !Within(cwd, root))) return new(null, [], null, root);   // run beyond the copy: no rule's
        if (Files.Contains(tool))
        {
            var named = Named(tool, json).ToList();
            return new([[tool, .. named]], [.. named.Select(p => Path.IsPathFullyQualified(p) || cwd is not null ? Resolved(p, cwd ?? copy) ?? p : p)], cwd, root);
        }
        if (!Shells.TryGetValue(tool, out var powershell)) return new(tool.Length == 0 ? null : [[tool, .. Arguments(json)]], [], cwd, root);
        return new(Argv(json) is { } given ? Shell.Unwrap(given) : Text(json, "command") is { } text ? Shell.Lower(text.Trim(), powershell) : null, [], cwd, root);
    }

    /// <summary>The path classifier: a word names a place inside the copy only when it is a literal path, never a provider's (`env:`, `HKLM:`), a stream's `:` past
    /// the drive, a device, long or network path (`\\?\`, `\\.\`, `\\host`), a home's `~`, a variable, a wildcard the program expands (`* ? [ ]`), a `..` (taken
    /// after any link on the way), nor one with a part ending in a dot or a space (which Windows drops); a relative one only from the directory the ask says. Then
    /// its full path, links and junctions followed, must lie in the copy's root (any case on Windows), off its `.git`, `.claude`, `.codex` and `.mcp.json`; the
    /// place is that path from the root with `/`, which a rule's glob is then matched against (`Matcher`). The copy's root is no place but a search tool's own folder (`Grep`, `Glob`): never a shell word, never a write.</summary>
    internal static string? Inside(string word, string? cwd, string? root, bool rootCounts = false)
    {
        if (root is null || word.Length == 0 || word.StartsWith('-') || word.IndexOfAny(['~', '$', '%', '*', '?', '[', ']']) >= 0 || word.Length > 2 && word.IndexOf(':', 2) >= 0
            || word.StartsWith(@"\\", StringComparison.Ordinal) || word.StartsWith("//", StringComparison.Ordinal) || cwd is null && !Path.IsPathFullyQualified(word)
            || word.Split('/', '\\').Any(p => p != "." && (p.EndsWith('.') || p.EndsWith(' ')))) return null;
        if (Resolved(word, cwd ?? root) is not { } path || !Within(path, root) || path.Split('/', '\\').Contains("..")) return null;
        var inside = Path.GetRelativePath(root, path).Replace('\\', '/');
        return inside == "." ? rootCounts ? "" : null : CopyPaths.Guarded(inside) ? null : inside;
    }

    /// <summary>A path's full form from a directory, links and junctions followed; none where it cannot be read as a path or its links cannot be followed.</summary>
    static string? Resolved(string path, string from)
    {
        try { return CopyPaths.Real(Path.GetFullPath(path, from)); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    /// <summary>The places an ask names as the window may show them: one inside the copy relative to it, one beyond it by its last name alone, so no machine
    /// path leaves the session; one it gave relative, with no directory to read it from, as it gave it.</summary>
    public static string Shown(IReadOnlyList<string> paths, string copy)
    {
        var root = CopyPaths.Real(copy) ?? copy;
        return string.Join(", ", paths.Select(p => Beyond(p) || !Path.IsPathFullyQualified(p) ? p
            : Within(p, root) ? Path.GetRelativePath(root, p).Replace('\\', '/') : "…/" + Path.GetFileName(p.TrimEnd('/', '\\'))));
    }

    static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>An ask as a person reads it, decoded but never prettier than the truth: the tool, then a shell tool's command (an argv its script where a shell named
    /// bare runs one, else its words joined), then each other argument a line as `name: value`, a text as written and any other value as its JSON; a detail that is
    /// no JSON object follows the tool as it came. Every character that could hide or reorder text (a control character but a line break or a tab, a format
    /// character such as a direction override or a zero-width one, a line or paragraph separator) reads `\u{XXXX}`, and so does anything beyond ASCII in a command.</summary>
    public static string Readable(string tool, string detail, string? title = null)
    {
        if (Parse(detail) is not { ValueKind: JsonValueKind.Object } o) return Visible($"{tool} {detail}", false) + (title is null ? "" : "\n" + Titled(title));
        var command = !Shells.ContainsKey(tool) ? null : Text(o, "command") ?? (Argv(o) is { } argv ? Shell.Script(argv)?.Text ?? string.Join(' ', argv) : null);
        return string.Join('\n', new[] { Visible(tool, true) }.Concat(title is null ? [] : [Titled(title)]).Concat(command is null ? [] : [Visible(command, true)]).Concat(o.EnumerateObject().Where(p => command is null || p.Name != "command")
            .Select(p => Visible($"{p.Name}: {(p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : JsonSerializer.Serialize(p.Value, Relaxed))}", false))));
    }

    /// <summary>The agent's own label of a call, a line of the ask labelled as its own and never the tool's name: one line, cut to eighty characters first, then every character that could hide text read `\u{XXXX}`.</summary>
    static string Titled(string title) => "title: " + Visible(string.Concat(title.ReplaceLineEndings(" ").Trim().EnumerateRunes().Take(80)), true);

    static string Visible(string text, bool ascii) => string.Concat(text.EnumerateRunes().Select(r => r.Value is '\n' or '\t' ? r.ToString()
        : Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            || ascii && r.Value > '~' ? $"\\u{{{r.Value:X4}}}" : r.ToString()));

    static bool Beyond(string path) => path.StartsWith('~') || path.StartsWith('$') || path.StartsWith('%');

    internal static bool Within(string path, string root)
    {
        if (Beyond(path)) return false;
        var compare = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
 root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return path.Equals(root, compare) || path.StartsWith(root + Path.DirectorySeparatorChar, compare);
    }

    static JsonElement? Parse(string detail)
    {
        try { return JsonDocument.Parse(detail).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    static string? Text(JsonElement? json, params string[] names) =>
        json is { ValueKind: JsonValueKind.Object } o
            ? names.Select(n => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null).FirstOrDefault(v => v is not null)
            : null;

    /// <summary>The argv a shell tool sends itself (`command` as an array of strings), or none.</summary>
    static IReadOnlyList<string>? Argv(JsonElement? json) => json is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty("command", out var v)
        && v.ValueKind == JsonValueKind.Array && v.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String) ? [.. v.EnumerateArray().Select(e => e.GetString()!)] : null;

    /// <summary>A tool's arguments as text: each string as written, any other value as its JSON.</summary>
    static IEnumerable<string> Arguments(JsonElement? json) => json is { ValueKind: JsonValueKind.Object } o
        ? o.EnumerateObject().Select(p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.GetRawText()) : [];

    /// <summary>The places a file tool names, a search's pattern among them where it names a place of its own (whole, or by `..`).</summary>
    static IEnumerable<string> Named(string tool, JsonElement? json)
    {
        if (json is not { ValueKind: JsonValueKind.Object } o) yield break;
        foreach (var name in new[] { "file_path", "filePath", "path", "notebook_path", "file" })
            if (o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s) yield return s;
        if (o.TryGetProperty("paths", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var item in list.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s) yield return s;
        if (tool.Equals("Glob", StringComparison.OrdinalIgnoreCase) && Text(json, "pattern") is { } pattern && (Path.IsPathRooted(pattern) || pattern.Split('/', '\\').Contains("..")))
            yield return pattern;
    }
}
