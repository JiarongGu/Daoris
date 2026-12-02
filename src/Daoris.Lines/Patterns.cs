using Daoris.Copies;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daoris.Lines;

/// <summary>A permission ask as the one ruler for commands reads it (Work keeps the rules and their answers). Words are its command text's words where a rule may name it
/// at all, else none; Text is that command text, which a regex reads; Places are the places a file tool names, resolved against the copy, which the owner's card says.</summary>
internal sealed record CommandText(IReadOnlyList<string>? Words, string Text, IReadOnlyList<string> Places, string Copy, string Root)
{
    /// <summary>The narrow pattern the owner's card suggests, as Claude Code's "don't ask again" does: a tool of subcommands' words up to its subcommand (and the script
    /// a `run` names), then `*`; any other command exactly as it was asked, one with a path in its first word among them. None where no rule may name the ask.</summary>
    public string? Suggested => Words is not [var first, ..] ? null
        : Patterns.Pathless(first) && Patterns.Subcommanded.Contains(Patterns.Verb(first)) && Words.Count > 1 && !Words[1].StartsWith('-')
            ? string.Join(' ', Words.Take(Words[1] == "run" && Words.Count > 2 && !Words[2].StartsWith('-') ? 3 : 2).Select((w, n) => n == 0 ? Patterns.Verb(w) : w).Append("*"))
            : Text;

    /// <summary>Whether a rule's pattern matches the ask; never where no rule may name it.</summary>
    public bool Matches(string pattern) => Words is { } words && Patterns.Matches(pattern, words, Text, Copy, Root);
}

/// <summary>Every permission ask is a command text: a shell's command; a file tool and the places it names (`Edit build/out.txt`); any other tool, its name and its
/// arguments. A rule may name only a plain command: never a compound or unparseable one (a separator, a carriage return among them, a pipe, redirect, substitution,
/// subshell, leading assignment, unclosed quote, or a typographic quote PowerShell reads as a quote), nor one that runs another (an exec wrapper, `find -exec` or
/// `-delete`, a package tool's `exec`), as Claude Code offers those no rule.</summary>
internal static class Patterns
{
    static readonly HashSet<string> Shell = new(["bash", "shell", "powershell", "pwsh", "execute", "terminal", "cmd"], StringComparer.OrdinalIgnoreCase);
    /// <summary>The tools whose second word is a subcommand, so a suggestion keeps it.</summary>
    internal static readonly HashSet<string> Subcommanded = new(["git", "npm", "pnpm", "yarn", "dotnet", "cargo", "go", "pip", "uv", "make"], StringComparer.Ordinal);
    static readonly HashSet<string> Wrappers = new(["sudo", "doas", "su", "runas", "env", "xargs", "exec", "eval", "source", "nohup", "time", "timeout", "nice", "ionice", "stdbuf",
        "watch", "strace", "chroot", "command", "builtin", "sh", "bash", "zsh", "dash", "fish", "pwsh", "powershell", "cmd", "start", "start-process", "invoke-expression", "iex", "npx", "uvx"], StringComparer.Ordinal);

    public static CommandText Read(string tool, string detail, string copy)
    {
        var json = Parse(detail);
        var root = CopyPaths.Real(copy);
        if (Shell.Contains(tool))
        {
            var command = (json is null ? detail : Text(json, "command", "cmd") ?? detail).Trim();
            var (segments, compound) = Lex(command);
            return new(!compound && segments.Count == 1 && !Wrapper(segments[0]) ? segments[0] : null, command, [], copy, root);
        }
        var named = Named(json).ToList();
        var said = named.Count > 0 ? named : Arguments(json).ToList();   // a file tool's places, else the tool's arguments
        return new([tool, .. said], string.Join(' ', [tool, .. said.Select(w => w.Contains(' ') ? $"\"{w}\"" : w)]), [.. named.Select(p => CopyPaths.Real(Path.GetFullPath(p, copy)))], copy, root);
    }

    /// <summary>Whether a rule's pattern matches an ask's words, as Claude Code's rules do: a regex written `/…/` against its text; else word by word, `*` any run of words
    /// (none among them) and inside a word any letters, `{repo}/&lt;glob&gt;` a word naming a place inside the copy, off its guarded places, whose path from it the glob
    /// matches (`**` any path), the first word by its name (`GIT.exe` is `git`) unless it holds a path, any other word as written.</summary>
    internal static bool Matches(string pattern, IReadOnlyList<string> words, string text, string copy, string root)
    {
        if (pattern.Length > 2 && pattern[0] == '/' && pattern[^1] == '/')
            try { return Regex.IsMatch(text, pattern[1..^1], RegexOptions.None, TimeSpan.FromMilliseconds(100)); }
            catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException) { return false; }
        var (segments, compound) = Lex(pattern);
        if (compound || segments.Count != 1) return false;
        var want = segments[0];
        bool At(int p, int w) => p == want.Count ? w == words.Count
            : want[p] == "*" ? At(p + 1, w) || w < words.Count && At(p, w + 1)
            : w < words.Count && Fits(want[p], words[w], p == 0, copy, root) && At(p + 1, w + 1);
        return At(0, 0);
    }

    static bool Fits(string want, string word, bool first, string copy, string root)
    {
        if (!want.StartsWith("{repo}/", StringComparison.Ordinal))
            return first && Pathless(word) ? Verb(want) == Verb(word) : want.Contains('*') ? Glob(want, word, false) : want == word;
        var path = Resolve(word, copy);
        return !word.StartsWith('-') && Within(path, root) && Path.GetRelativePath(root, path).Replace('\\', '/') is var inside && inside != "." && !Guarded(inside) && Glob(want[7..], inside, true);
    }

    /// <summary>A glob over a place's path from the copy (`**` any path, `*` and `?` within one name), or over a word (`*` any letters).</summary>
    static bool Glob(string glob, string text, bool path) =>
        Regex.IsMatch(text, "^" + Regex.Escape(glob).Replace(@"\*\*/", "\u0001").Replace(@"\*\*", "\u0002").Replace(@"\*", path ? "[^/]*" : ".*").Replace(@"\?", path ? "[^/]" : ".")
            .Replace("\u0001", "(?:.*/)?").Replace("\u0002", ".*") + "$");

    /// <summary>A command that runs another, which no rule names.</summary>
    static bool Wrapper(List<string> words) => Verb(words[0]) is var verb && (Wrappers.Contains(verb)
        || verb == "find" && words.Any(w => w is "-exec" or "-execdir" or "-ok" or "-okdir" or "-delete")
        || Subcommanded.Contains(verb) && words.Count > 1 && words[1] is "exec" or "x" or "dlx");

    /// <summary>The places an ask names as the window may show them: one inside the copy relative to it, one beyond it by its last name alone, so no machine
    /// path leaves the line.</summary>
    public static string Shown(IReadOnlyList<string> paths, string copy)
    {
        var root = CopyPaths.Real(copy);
        return string.Join(", ", paths.Select(p => Beyond(p) ? p : Within(p, root) ? Path.GetRelativePath(root, p).Replace('\\', '/') : "…/" + Path.GetFileName(p.TrimEnd('/', '\\'))));
    }

    internal static bool Pathless(string word) => word.IndexOfAny(['/', '\\']) < 0;

    internal static string Verb(string word)
    {
        var name = word[(word.LastIndexOfAny(['/', '\\']) + 1)..].ToLowerInvariant();
        return name.EndsWith(".exe", StringComparison.Ordinal) ? name[..^4] : name;
    }

    /// <summary>Splits a command into its segments of words as a shell reads them: quotes opened and closed inside a word are dropped, and a
    /// separator (a carriage return among them, a line's end to PowerShell), pipe, redirect, substitution, subshell or leading assignment makes the command
    /// compound, as does a typographic quote anywhere (U+2018 to U+201E, which PowerShell reads as quotes where bash reads letters).</summary>
    static (List<List<string>> Segments, bool Compound) Lex(string command)
    {
        var segments = new List<List<string>> { new() };
        var word = new StringBuilder();
        var inWord = false;
        var compound = false;
        char quote = '\0';
        void EndWord()
        {
            if (!inWord) return;
            var current = segments[^1];
            if (current.Count == 0 && Regex.IsMatch(word.ToString(), @"^\w+=")) compound = true;   // an assignment before the verb
            current.Add(word.ToString());
            word.Clear();
            inWord = false;
        }
        for (var i = 0; i < command.Length; i++)
        {
            var c = command[i];
            if (c is >= '‘' and <= '„') compound = true;
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                else
                {
                    word.Append(c);
                    if (quote == '"' && (c == '`' || c == '$' && i + 1 < command.Length && command[i + 1] == '(')) compound = true;
                }
                continue;
            }
            switch (c)
            {
                case '\'' or '"': quote = c; inWord = true; break;
                case ' ' or '\t': EndWord(); break;
                case ';' or '&' or '|' or '\n' or '\r' or '(' or ')':
                    EndWord();
                    compound = true;
                    if (segments[^1].Count > 0) segments.Add([]);
                    break;
                case '`': compound = true; word.Append(c); inWord = true; break;
                case '$' when i + 1 < command.Length && command[i + 1] == '(': compound = true; word.Append("$("); i++; inWord = true; break;
                case '<' or '>': compound = true; word.Append(c); inWord = true; break;
                default: word.Append(c); inWord = true; break;
            }
        }
        if (quote != '\0') compound = true;   // an unclosed quote: not read as anyone would
        EndWord();
        segments.RemoveAll(s => s.Count == 0);
        return (segments, compound);
    }

    static bool Beyond(string path) => path.StartsWith('~') || path.StartsWith('$') || path.StartsWith('%');

    static string Resolve(string path, string copy)
    {
        if (Beyond(path)) return path;   // home or a variable: beyond the copy
        try { return CopyPaths.Real(Path.GetFullPath(path, copy)); }
        catch (ArgumentException) { return path; }
    }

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
        && (parts.Contains(".git", StringComparer.OrdinalIgnoreCase) || parts.Contains(".claude", StringComparer.OrdinalIgnoreCase) || parts[^1].Equals(".mcp.json", StringComparison.OrdinalIgnoreCase));

    static JsonElement? Parse(string detail)
    {
        try { return JsonDocument.Parse(detail).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    static string? Text(JsonElement? json, params string[] names) =>
        json is { ValueKind: JsonValueKind.Object } o ? names.Select(n => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null).FirstOrDefault(v => v is not null) : null;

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
