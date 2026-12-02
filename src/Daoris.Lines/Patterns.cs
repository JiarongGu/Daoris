using Daoris.Copies;
using Daoris.Work;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daoris.Lines;

/// <summary>A permission ask as the one ruler for commands reads it (Work keeps the rules and their answers): the simple commands it lowers to, each an argv, or
/// none where it cannot be lowered (then no rule matches it and the owner answers); and the places a file tool names, resolved against the copy, which the
/// owner's card says.</summary>
internal sealed record CommandText(IReadOnlyList<IReadOnlyList<string>>? Parts, IReadOnlyList<string> Places, string Copy, string Root)
{
    /// <summary>The narrow patterns the owner's card suggests, one a part and five at most, as Claude Code's "don't ask again" does; none where a part runs another
    /// command or holds a word no pattern can say.</summary>
    public IReadOnlyList<string>? Suggested => Parts is { Count: > 0 and <= Suggestion.Most } parts && parts.Select(Patterns.Suggest).ToList() is var all && all.All(s => s is not null)
        ? [.. all.OfType<string>()] : null;

    /// <summary>Whether a rule's pattern matches one of the ask's parts.</summary>
    public bool Matches(IReadOnlyList<string> part, string pattern) => Patterns.Matches(pattern, part, Copy, Root);
}

/// <summary>Lowers a permission ask to argv, as Claude Code and Codex do before they match, failing closed. A shell's text lowers only when it is all Codex's literal
/// subset, recognised per shell with no parser: plain words, single-quoted strings (PowerShell's `''` a quote), and double-quoted ones holding no `$`, backquote or
/// `\`, joined by `&&`, `||`, `;` and `|`. Anything else (braces, globs, `\`, `~`, `^`, `#`, `$`, a backquote, a substitution, a redirect, a background `&`, a
/// control character or a carriage return, anything beyond ASCII, a bash word opening with `=`, and in PowerShell a bare `$ @ , %` or a `-Param:value`) cannot be
/// lowered, and `cmd` is always opaque. Argv a harness sends itself (Codex's) is taken as given, its `bash -lc` or `powershell -Command` script lowered. A known
/// file tool is the tool and the place it names; any other tool, its name and its arguments.</summary>
internal static class Patterns
{
    static readonly HashSet<string> Bash = new(["bash", "shell", "execute", "terminal"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> PowerShell = new(["powershell", "pwsh"], StringComparer.OrdinalIgnoreCase);
    /// <summary>The tools that name a place, read as the tool and its place; any other tool is its name and all its arguments.</summary>
    static readonly HashSet<string> Files = new(["Read", "Edit", "Write", "MultiEdit", "NotebookEdit", "Grep", "Glob"], StringComparer.OrdinalIgnoreCase);
    /// <summary>The tools whose second word is a subcommand, so a suggestion keeps it.</summary>
    static readonly HashSet<string> Subcommanded = new(["git", "npm", "pnpm", "yarn", "dotnet", "cargo", "go", "pip", "uv", "make"], StringComparer.Ordinal);
    /// <summary>Commands that run another, which no suggestion names, as Claude Code offers them no rule.</summary>
    static readonly HashSet<string> Wrappers = new(["sudo", "doas", "su", "runas", "env", "xargs", "exec", "eval", "source", "nohup", "time", "timeout", "nice",
        "ionice", "stdbuf", "watch", "strace", "chroot", "command", "builtin", "sh", "bash", "zsh", "dash", "fish", "pwsh", "powershell", "cmd", "start",
        "start-process", "invoke-expression", "iex", "npx", "uvx"], StringComparer.Ordinal);
    static readonly TimeSpan Bound = TimeSpan.FromMilliseconds(100);

    public static CommandText Read(string tool, string detail, string copy)
    {
        var json = Parse(detail);
        var root = CopyPaths.Real(copy);
        if (Files.Contains(tool))
        {
            var named = Named(json).ToList();
            return new([[tool, .. named]], [.. named.Select(p => CopyPaths.Real(Path.GetFullPath(p, copy)))], copy, root);
        }
        if (Argv(json) is { } given) return new(Unwrap(given), [], copy, root);   // argv a harness sent itself, whatever its tool is called
        var powershell = PowerShell.Contains(tool);
        var cmd = tool.Equals("cmd", StringComparison.OrdinalIgnoreCase);
        if (!powershell && !cmd && !Bash.Contains(tool)) return new([[tool, .. Arguments(json)]], [], copy, root);
        return new(cmd ? null : Lower((json is null ? detail : Text(json, "command", "cmd") ?? detail).Trim(), powershell), [], copy, root);
    }

    /// <summary>Argv as a harness sent it: a shell's script lowered by its shell's recogniser, cmd's opaque, any other taken as given.</summary>
    static IReadOnlyList<IReadOnlyList<string>>? Unwrap(IReadOnlyList<string> argv)
    {
        if (argv.Count == 0 || argv.Any(w => w.Any(c => c is < ' ' or > '~'))) return null;
        var program = Verb(argv[0]);
        if (program is "bash" or "sh" or "zsh" && argv.Count == 3 && argv[1] is "-c" or "-lc") return Lower(argv[2], false);
        var script = argv.ToList().FindIndex(w => w.Equals("-Command", StringComparison.OrdinalIgnoreCase) || w.Equals("-c", StringComparison.OrdinalIgnoreCase));
        if (program is "powershell" or "pwsh" && script >= 0) return script == argv.Count - 2 ? Lower(argv[^1], true) : null;
        return program == "cmd" ? null : [argv];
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
                if (close >= text.Length) return null;   // never closed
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
    /// `run` names), then `*`; any other command exactly as it was asked, one given by its path among them. None for one that runs another, or where a word it would
    /// say holds a space, a `*`, a brace or opens with `!`.</summary>
    internal static string? Suggest(IReadOnlyList<string> argv)
    {
        if (argv.Count == 0 || Wrapper(argv)) return null;
        var first = argv[0];
        var prefix = Pathless(first) && Subcommanded.Contains(Verb(first)) && argv.Count > 1 && !argv[1].StartsWith('-')
            ? argv[1] == "run" && argv.Count > 2 && !argv[2].StartsWith('-') ? 3 : 2 : 0;
        var said = prefix > 0 ? argv.Take(prefix).Select((w, n) => n == 0 ? Verb(w) : w).ToList() : [.. argv];
        return said.All(w => w.Length > 0 && !w.StartsWith('!') && w.IndexOfAny([' ', '\t', '*', '{', '}']) < 0) ? string.Join(' ', prefix > 0 ? said.Append("*") : said) : null;
    }

    /// <summary>Whether a rule's pattern matches one simple command, as Codex's prefix rules do, token by token: the program by its name (`GIT.exe` is `git`) unless it
    /// is given as a path, which only a rule naming that path matches; any other token as written; `{repo}/&lt;glob&gt;` a place inside the copy; a last `*` any
    /// remaining tokens, none of which may match a `!&lt;glob&gt;` written after it (a glob's `*` any letters).</summary>
    internal static bool Matches(string pattern, IReadOnlyList<string> argv, string copy, string root)
    {
        var tokens = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var not = tokens.Where(t => t.Length > 1 && t[0] == '!').Select(t => t[1..]).ToList();
        var main = tokens.Where(t => !(t.Length > 1 && t[0] == '!')).ToList();
        var rest = main is [.., "*"];
        if (rest) main.RemoveAt(main.Count - 1);
        if (main.Count == 0 || (rest ? argv.Count < main.Count : argv.Count != main.Count)) return false;
        try
        {
            return main.Select((t, n) => Fits(t, argv[n], n == 0, copy, root)).All(fit => fit) && argv.Skip(main.Count).All(w => !not.Any(x => Glob(x, w, false)));
        }
        catch (RegexMatchTimeoutException) { return false; }
    }

    static bool Fits(string token, string word, bool first, string copy, string root) => token.StartsWith("{repo}/", StringComparison.Ordinal)
        ? Place(word, token[7..], copy, root) : first && Pathless(word) ? Verb(token) == Verb(word) : token == word;

    /// <summary>The path classifier: a word names a place inside the copy only when it is a literal path, never a provider's (`env:`, `HKLM:`), a stream's `:` past
    /// the drive, a device, long or network path (`\\?\`, `\\.\`, `\\host`), a home's `~`, a variable, nor one with a part ending in a dot or a space (which Windows
    /// drops). Then its full path, links and junctions followed, must lie in the copy's root (any case on Windows), off its `.git`, `.claude` and `.mcp.json`, where
    /// the glob matches it.</summary>
    static bool Place(string word, string glob, string copy, string root)
    {
        if (word.Length == 0 || word.StartsWith('-') || word.IndexOfAny(['~', '$', '%']) >= 0 || word.Length > 2 && word.IndexOf(':', 2) >= 0
            || word.StartsWith(@"\\", StringComparison.Ordinal) || word.StartsWith("//", StringComparison.Ordinal)
            || word.Split('/', '\\').Any(p => p is not ("." or "..") && (p.EndsWith('.') || p.EndsWith(' ')))) return false;
        string path;
        try { path = CopyPaths.Real(Path.GetFullPath(word, copy)); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { return false; }
        if (!Within(path, root)) return false;
        var inside = Path.GetRelativePath(root, path).Replace('\\', '/');
        return inside != "." && !Guarded(inside) && Glob(glob, inside, true);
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
    /// path leaves the line.</summary>
    public static string Shown(IReadOnlyList<string> paths, string copy)
    {
        var root = CopyPaths.Real(copy);
        return string.Join(", ", paths.Select(p => Beyond(p) ? p : Within(p, root) ? Path.GetRelativePath(root, p).Replace('\\', '/') : "…/" + Path.GetFileName(p.TrimEnd('/', '\\'))));
    }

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

    /// <summary>A place in the copy whose write changes more than the work: git's own (`.git`), and the agent's own settings and servers (`.claude`, `.mcp.json`), where a
    /// builder in ask mode could switch its asks off.</summary>
    static bool Guarded(string path) => path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) is var parts
        && (parts.Contains(".git", StringComparer.OrdinalIgnoreCase)
            || parts.Contains(".claude", StringComparer.OrdinalIgnoreCase)
            || parts[^1].Equals(".mcp.json", StringComparison.OrdinalIgnoreCase));

    static JsonElement? Parse(string detail)
    {
        try { return JsonDocument.Parse(detail).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    static string? Text(JsonElement? json, params string[] names) =>
        json is { ValueKind: JsonValueKind.Object } o
            ? names.Select(n => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null).FirstOrDefault(v => v is not null)
            : null;

    /// <summary>The argv a harness sends itself (`command` as an array of strings, Codex's), or none.</summary>
    static IReadOnlyList<string>? Argv(JsonElement? json) => json is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty("command", out var v)
        && v.ValueKind == JsonValueKind.Array && v.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String) ? [.. v.EnumerateArray().Select(e => e.GetString()!)] : null;

    /// <summary>A tool's arguments as text: each string as written, any other value as its JSON.</summary>
    static IEnumerable<string> Arguments(JsonElement? json) => json is { ValueKind: JsonValueKind.Object } o
        ? o.EnumerateObject().Select(p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.GetRawText()) : [];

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
