using Daoris.Copies;
using Daoris.Work;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daoris.Lines;

/// <summary>A permission ask as the one ruler for commands reads it (Work keeps the rules and their answers): the simple commands it lowers to, each an argv, or
/// none where it cannot be lowered or runs beyond the copy (then no rule matches it and the owner answers); the places a file tool names, which the owner's
/// card says; the directory its relative places are read from, none where the ask says none; and the copy's root, none where its links cannot be followed.</summary>
internal sealed record CommandText(IReadOnlyList<IReadOnlyList<string>>? Parts, IReadOnlyList<string> Places, string? Cwd, string? Root)
{
    /// <summary>The narrow patterns the owner's card suggests, one a part and five at most, as Claude Code's "don't ask again" does; none where a part runs another
    /// command or holds a word no pattern can say.</summary>
    public IReadOnlyList<string>? Suggested => Parts is { Count: > 0 and <= Suggestion.Most } parts && parts.Select(Patterns.Suggest).ToList() is var all && all.All(s => s is not null)
        ? [.. all.OfType<string>()] : null;

    /// <summary>Whether a rule's pattern matches one of the ask's parts.</summary>
    public bool Matches(IReadOnlyList<string> part, string pattern) => Patterns.Matches(pattern, part, Cwd, Root);
}

/// <summary>Lowers a permission ask to argv, as Claude Code and Codex do before they match, failing closed. A shell tool's text (Claude's `Bash` and `PowerShell`,
/// and Codex's `exec_command` in the machine's shell, PowerShell on Windows) lowers only when it is all Codex's literal subset, recognised per shell with no parser:
/// plain words, single-quoted strings (PowerShell's `''` a quote), and double-quoted ones holding no `$`, backquote or `\`, joined by `&&`, `||`, `;` and `|`.
/// Anything else cannot be lowered: braces, globs, `\` in bash, `~`, `^`, `#`, `$`, a backquote, a substitution, a redirect, a background `&`, a control character
/// or a carriage return, anything beyond ASCII, a bash word opening with `=`, and in PowerShell a bare `$ @ , %`, a `-Param:value`, an empty word, a word still
/// holding `"` or `""` within double quotes (Windows PowerShell splits such a word for a native program). A shell tool's own argv is read only as exactly a shell
/// named bare and its script (`bash|sh -c`, `powershell|pwsh [-NoProfile] -Command|-c`); any other is opaque. A known file tool is the tool and the places it
/// names; any other tool, its name and its arguments; a tool with no name is opaque. Places are read from the directory the ask says (Codex's `cwd`), one outside
/// the copy leaving the ask unmatchable; where it says none (Claude's, whose shell keeps a `cd` Daoris may never see), only a whole path is placed.</summary>
internal static class Patterns
{
    /// <summary>The shell tools, each with whether it reads PowerShell's grammar.</summary>
    static readonly Dictionary<string, bool> Shells = new(StringComparer.OrdinalIgnoreCase) { ["Bash"] = false, ["PowerShell"] = true, ["exec_command"] = OperatingSystem.IsWindows() };
    /// <summary>The tools that name a place, read as the tool and its place; any other tool is its name and all its arguments.</summary>
    static readonly HashSet<string> Files = new(["Read", "Edit", "Write", "MultiEdit", "NotebookEdit", "Grep", "Glob"], StringComparer.OrdinalIgnoreCase);
    /// <summary>The tools whose second word is a subcommand, so a suggestion keeps it.</summary>
    static readonly HashSet<string> Subcommanded = new(["git", "npm", "pnpm", "yarn", "dotnet", "cargo", "go", "pip", "uv", "make"], StringComparer.Ordinal);
    /// <summary>Commands that run another, which no suggestion names, as Claude Code offers them no rule.</summary>
    static readonly HashSet<string> Wrappers = new(["sudo", "doas", "su", "runas", "env", "xargs", "exec", "eval", "source", "nohup", "time", "timeout", "nice",
        "ionice", "stdbuf", "watch", "strace", "chroot", "command", "builtin", "sh", "bash", "zsh", "dash", "fish", "pwsh", "powershell", "cmd", "start",
        "start-process", "invoke-expression", "iex", "npx", "uvx"], StringComparer.Ordinal);
    /// <summary>Commands that move the shell's directory, which no suggestion names.</summary>
    static readonly HashSet<string> Moves = new(["cd", "chdir", "pushd", "popd", "set-location", "sl", "push-location", "pop-location"], StringComparer.Ordinal);
    static readonly TimeSpan Bound = TimeSpan.FromMilliseconds(100);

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
        return new(Argv(json) is { } given ? Unwrap(given) : Text(json, "command") is { } text ? Lower(text.Trim(), powershell) : null, [], cwd, root);
    }

    /// <summary>A shell tool's own argv, read only as exactly a shell named bare and its script, which that shell's recogniser lowers; any other is opaque.</summary>
    static IReadOnlyList<IReadOnlyList<string>>? Unwrap(IReadOnlyList<string> argv) => Script(argv) is { } s ? Lower(s.Text, s.PowerShell) : null;

    /// <summary>The script of a shell named bare in a shell tool's own argv (`bash|sh -c`, `powershell|pwsh [-NoProfile] -Command|-c`), and whether PowerShell reads it; none for any other argv.</summary>
    static (string Text, bool PowerShell)? Script(IReadOnlyList<string> argv)
    {
        if (argv.Count is < 3 or > 4 || !Pathless(argv[0]) || argv.Any(w => w.Any(c => c is < ' ' or > '~'))) return null;
        var program = Verb(argv[0]);
        if (program is "bash" or "sh") return argv is [_, "-c", var script] ? (script, false) : null;
        static bool Command(string flag) => flag.Equals("-Command", StringComparison.OrdinalIgnoreCase) || flag.Equals("-c", StringComparison.OrdinalIgnoreCase);
        var flags = argv.Skip(1).SkipLast(1).ToList();
        return program is "powershell" or "pwsh" && (flags is [var c] && Command(c) || flags is [var n, var d] && n.Equals("-NoProfile", StringComparison.OrdinalIgnoreCase) && Command(d))
            ? (argv[^1], true) : null;
    }

    /// <summary>Lowers a shell's text to its simple commands, each an argv, when every word is in the literal subset; else none.</summary>
    static IReadOnlyList<IReadOnlyList<string>>? Lower(string text, bool powershell)
    {
        if (text.Any(c => c is < ' ' or > '~' && c != '\t')) return null;   // a control character, a carriage return among them, or anything beyond ASCII
        var parts = new List<IReadOnlyList<string>>();
        var words = new List<string>();
        var word = new StringBuilder();
        bool open = false, bare = false;
        bool End()
        {
            if (!open) return true;
            var said = word.ToString();
            if (powershell && (said.Length == 0 || said.Contains('"'))) return false;   // a word Windows PowerShell drops, or splits for a native program
            if (bare && (powershell ? said.StartsWith('-') && said.Contains(':') : said.StartsWith('='))) return false;   // `-Param:value`; zsh's `=cmd`
            words.Add(said);
            (open, bare) = (false, false);
            word.Clear();
            return true;
        }
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is ' ' or '\t') { if (!End()) return null; continue; }
            if (c is ';' or '|' or '&')
            {
                var twice = c != ';' && i + 1 < text.Length && text[i + 1] == c;
                if (c == '&' && !twice || !End() || words.Count == 0) return null;   // a background job, or an empty command
                parts.Add([.. words]);
                words.Clear();
                if (twice) i++;
                continue;
            }
            if (c is '\'' or '"')
            {
                var close = i + 1;
                for (; close < text.Length; close++)
                    if (powershell && c == '\'' && text[close] == '\'' && close + 1 < text.Length && text[close + 1] == '\'') close++;   // PowerShell's `''` is a quote
                    else if (text[close] == c) break;
                if (close >= text.Length || powershell && c == '"' && close + 1 < text.Length && text[close + 1] == '"') return null;   // never closed; PowerShell's `""`
                var inner = text[(i + 1)..close];
                if (c == '"' && inner.IndexOfAny(['$', '`', '\\']) >= 0) return null;
                word.Append(powershell && c == '\'' ? inner.Replace("''", "'") : inner);
                open = true;
                i = close;
                continue;
            }
            if ("{}*?[]~^#$`()<>!".Contains(c) || !powershell && c == '\\' || powershell && c is '@' or ',' or '%') return null;
            if (!open) bare = true;
            word.Append(c);
            open = true;
        }
        if (!End() || words.Count == 0) return null;   // a trailing operator, or nothing
        parts.Add([.. words]);
        return parts;
    }

    /// <summary>The narrow pattern Claude Code's "don't ask again" offers for one simple command: a tool of subcommands' words up to its subcommand (and the script a
    /// `run` names), then `*`; any other command exactly as it was asked, one given by its path among them. None for one that runs another or moves the shell's
    /// directory, or where a word it would say holds a space, a `*`, a brace or opens with `!`.</summary>
    internal static string? Suggest(IReadOnlyList<string> argv)
    {
        if (argv.Count == 0 || Wrapper(argv) || Moves.Contains(Verb(argv[0]))) return null;
        var first = argv[0];
        var prefix = Pathless(first) && Subcommanded.Contains(Verb(first)) && argv.Count > 1 && !argv[1].StartsWith('-')
            ? argv[1] == "run" && argv.Count > 2 && !argv[2].StartsWith('-') ? 3 : 2 : 0;
        var said = prefix > 0 ? argv.Take(prefix).Select((w, n) => n == 0 ? Verb(w) : w).ToList() : [.. argv];
        return said.All(w => w.Length > 0 && !w.StartsWith('!') && w.IndexOfAny([' ', '\t', '*', '{', '}']) < 0) ? string.Join(' ', prefix > 0 ? said.Append("*") : said) : null;
    }

    /// <summary>Whether a rule's pattern matches one simple command, as Codex's prefix rules do, token by token: the program by its name (`GIT.exe` is `git`) unless it
    /// is given as a path, which only a rule naming that path matches; any other token as written; `{repo}/&lt;glob&gt;` a place inside the copy; a last `*` any
    /// remaining tokens, none of which may match a `!&lt;glob&gt;` written after it (a glob's `*` any letters).</summary>
    internal static bool Matches(string pattern, IReadOnlyList<string> argv, string? cwd, string? root)
    {
        var tokens = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var not = tokens.Where(t => t.Length > 1 && t[0] == '!').Select(t => t[1..]).ToList();
        var main = tokens.Where(t => !(t.Length > 1 && t[0] == '!')).ToList();
        var rest = main is [.., "*"];
        if (rest) main.RemoveAt(main.Count - 1);
        if (main.Count == 0 || (rest ? argv.Count < main.Count : argv.Count != main.Count)) return false;
        try
        {
            return main.Select((t, n) => Fits(t, argv[n], n == 0, cwd, root, argv[0] is "Grep" or "Glob")).All(fit => fit) && argv.Skip(main.Count).All(w => !not.Any(x => Glob(x, w, false)));
        }
        catch (RegexMatchTimeoutException) { return false; }
    }

    static bool Fits(string token, string word, bool first, string? cwd, string? root, bool search) => token.StartsWith("{repo}/", StringComparison.Ordinal)
        ? Place(word, token[7..], cwd, root, search) : first && Pathless(word) ? Verb(token) == Verb(word) : token == word;

    /// <summary>The path classifier: a word names a place inside the copy only when it is a literal path, never a provider's (`env:`, `HKLM:`), a stream's `:` past
    /// the drive, a device, long or network path (`\\?\`, `\\.\`, `\\host`), a home's `~`, a variable, a wildcard the program expands (`* ? [ ]`), a `..` (taken
    /// after any link on the way), nor one with a part ending in a dot or a space (which Windows drops); a relative one only from the directory the ask says. Then
    /// its full path, links and junctions followed, must lie in the copy's root (any case on Windows), off its `.git`, `.claude`, `.codex` and `.mcp.json`, where
    /// the glob matches it. The copy's root is no place but a search tool's own folder (`Grep`, `Glob`): never a shell word, never a write.</summary>
    static bool Place(string word, string glob, string? cwd, string? root, bool search) => Inside(word, cwd, root, rootCounts: search) is { } inside && Glob(glob, inside, true);

    /// <summary>The place a word names inside the copy, as its path from the copy's root with `/`, by the classifier above (Daoris's own tools read their paths
    /// with it too); none where the word names no such place.</summary>
    internal static string? Inside(string word, string? cwd, string? root, bool rootCounts = false)
    {
        if (root is null || word.Length == 0 || word.StartsWith('-') || word.IndexOfAny(['~', '$', '%', '*', '?', '[', ']']) >= 0 || word.Length > 2 && word.IndexOf(':', 2) >= 0
            || word.StartsWith(@"\\", StringComparison.Ordinal) || word.StartsWith("//", StringComparison.Ordinal) || cwd is null && !Path.IsPathFullyQualified(word)
            || word.Split('/', '\\').Any(p => p == ".." || p != "." && (p.EndsWith('.') || p.EndsWith(' ')))) return null;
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

    /// <summary>A glob over a place's path from the copy (`**` any path, `*` and `?` within one name; on Windows, any case), or over a word (`*` any letters), in a time bound.</summary>
    static bool Glob(string glob, string text, bool path) => Regex.IsMatch(text, "^" + Regex.Escape(glob).Replace(@"\*\*/", "\u0001").Replace(@"\*\*", "\u0002")
        .Replace(@"\*", path ? "[^/]*" : ".*").Replace(@"\?", path ? "[^/]" : ".").Replace("\u0001", "(?:.*/)?").Replace("\u0002", ".*") + "$",
        path && OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None, Bound);

    /// <summary>A command that runs another, which no suggestion names.</summary>
    static bool Wrapper(IReadOnlyList<string> words) => Verb(words[0]) is var verb && (Wrappers.Contains(verb)
        || verb == "find" && words.Any(w => w is "-exec" or "-execdir" or "-ok" or "-okdir" or "-delete")
        || Subcommanded.Contains(verb) && words.Count > 1 && words[1] is "exec" or "x" or "dlx");

    /// <summary>The places an ask names as the window may show them: one inside the copy relative to it, one beyond it by its last name alone, so no machine
    /// path leaves the line; one it gave relative, with no directory to read it from, as it gave it.</summary>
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
        var command = !Shells.ContainsKey(tool) ? null : Text(o, "command") ?? (Argv(o) is { } argv ? Script(argv)?.Text ?? string.Join(' ', argv) : null);
        return string.Join('\n', new[] { Visible(tool, true) }.Concat(title is null ? [] : [Titled(title)]).Concat(command is null ? [] : [Visible(command, true)]).Concat(o.EnumerateObject().Where(p => command is null || p.Name != "command")
            .Select(p => Visible($"{p.Name}: {(p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : JsonSerializer.Serialize(p.Value, Relaxed))}", false))));
    }

    /// <summary>The agent's own label of a call, a line of the ask labelled as its own and never the tool's name: one line, cut to eighty characters first, then every character that could hide text read `\u{XXXX}`.</summary>
    static string Titled(string title) => "title: " + Visible(string.Concat(title.ReplaceLineEndings(" ").Trim().EnumerateRunes().Take(80)), true);

    static string Visible(string text, bool ascii) => string.Concat(text.EnumerateRunes().Select(r => r.Value is '\n' or '\t' ? r.ToString()
        : Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            || ascii && r.Value > '~' ? $"\\u{{{r.Value:X4}}}" : r.ToString()));

    static bool Pathless(string word) => word.IndexOfAny(['/', '\\']) < 0;

    static string Verb(string word)
    {
        var name = word[(word.LastIndexOfAny(['/', '\\']) + 1)..].ToLowerInvariant();
        return name.EndsWith(".exe", StringComparison.Ordinal) ? name[..^4] : name;
    }

    static bool Beyond(string path) => path.StartsWith('~') || path.StartsWith('$') || path.StartsWith('%');

    static bool Within(string path, string root)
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
