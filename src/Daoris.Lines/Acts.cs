using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daoris.Lines;

/// <summary>What a builder's permission ask comes to as an act of the closed kinds: `Kind` null is nothing the policy restricts, else a kind
/// Work's judge reads. Paths are the places the ask names, resolved against the copy.</summary>
internal sealed record Classed(string? Kind, IReadOnlyList<string> Paths);

/// <summary>The act classifier, an allow-list. `none` (a null kind) is given only to a file tool's write or edit whose real path (links and
/// junctions followed) stays inside the line's copy and outside any `.git`, `.claude` or `.mcp.json`, to a read inside the copy, and to the few read-only commands named
/// in <see cref="ReadOnlyVerbs"/> and <see cref="ReadOnlyGit"/>, matched after the command is tokenized (quotes stripped, `.exe` stripped,
/// case ignored) and only when it has no separator, pipe, redirect, substitution or `git -c`. A command that shows a named kind (a push, a
/// rewrite of history, a deletion, a reach beyond the copy) has that kind. Everything else is `unclassed`: the permissions holder reads it and
/// decides. A command is never judged safe because it avoids a list of bad words.</summary>
internal static partial class Acts
{
    public const string Unclassed = "unclassed", Push = "remote.push", Rewrite = "history.rewrite", Widen = "reach.widen", Delete = "data.delete";

    static readonly string[] Strictest = [Rewrite, Delete, Push, Widen];
    static readonly HashSet<string> Shell = new(["bash", "shell", "powershell", "pwsh", "execute", "terminal", "cmd"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Writes = new(["write", "edit", "multiedit", "notebookedit"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Deletes = new(["delete", "remove"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Reads = new(["read", "glob", "grep", "ls", "list", "notebookread"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> DeleteVerbs = new(["rm", "rmdir", "del", "rd", "remove-item", "erase"], StringComparer.OrdinalIgnoreCase);
    /// <summary>The commands that only read; the whole of what a shell may do unreviewed.</summary>
    static readonly HashSet<string> ReadOnlyVerbs = new(["ls", "dir", "cat", "type"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> ReadOnlyGit = new(["status", "diff", "log", "show"], StringComparer.Ordinal);
    static readonly HashSet<string> GitOptionsWithAnArgument = new(["-c", "-C", "--git-dir", "--work-tree", "--namespace", "--exec-path"], StringComparer.Ordinal);

    [GeneratedRegex(@"^-[a-zA-Z]*f[a-zA-Z]*$")] private static partial Regex ShortWithForce();
    [GeneratedRegex(@"(?:^|/)(?:main|master|trunk|develop)$|^release|^origin/|^refs/")] private static partial Regex SharedBranch();
    [GeneratedRegex(@"^\d*(?:>>?|<)&?")] private static partial Regex RedirectPrefix();
    [GeneratedRegex(@"^(?:--[\w-]+=|-[A-Za-z](?=[/\\~$%]|[A-Za-z]:))")] private static partial Regex OptionPrefix();
    [GeneratedRegex(@"^/[A-Za-z?]$")] private static partial Regex Switch();

    public static Classed Classify(string tool, string detail, string copy)
    {
        var json = Parse(detail);
        if (Shell.Contains(tool)) return Command(json is null ? detail : Text(json, "command", "cmd") ?? detail, copy);
        var root = Real(copy);
        var paths = Named(json).Select(p => Real(Path.GetFullPath(p, copy))).ToList();
        if (paths.Count == 0) return Reads.Contains(tool) ? new(null, paths) : new(Unclassed, paths);
        var inside = paths.All(p => Within(p, root));
        if (Writes.Contains(tool)) return new(!inside ? Widen : paths.Any(p => Guarded(Path.GetRelativePath(root, p))) ? Unclassed : null, paths);
        if (Deletes.Contains(tool)) return new(!inside ? Delete : Unclassed, paths);
        if (Reads.Contains(tool)) return new(inside ? null : Widen, paths);
        return new(Unclassed, paths);
    }

    /// <summary>The places an ask names as the window may show them: one inside the copy relative to it, one beyond it by its last name alone, so no machine
    /// path leaves the line.</summary>
    public static string Shown(IReadOnlyList<string> paths, string copy)
    {
        var root = Real(copy);
        return string.Join(", ", paths.Select(p => Beyond(p) ? p : Within(p, root) ? Path.GetRelativePath(root, p).Replace('\\', '/') : "…/" + Path.GetFileName(p.TrimEnd('/', '\\'))));
    }

    /// <summary>What an agent asked to run as the owner's card shows it: as written, but for the copy's root, which reads as a path relative to the copy, and the
    /// user's home, which reads `~`, however the input spells their separators (a JSON string doubles a backslash). Rows never leave the desktop; no other path is
    /// rewritten.</summary>
    public static string Scrubbed(string text, string copy)
    {
        const string separator = @"(?:\\\\|\\|/)";
        foreach (var (root, home) in new[] { (copy, false), (Real(copy), false), (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), true) })
        {
            var parts = root.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;   // never a drive or the file system's root alone
            var named = (root[0] is '/' or '\\' ? separator : "") + string.Join(separator, parts.Select(Regex.Escape)) + $"(?:(?<sep>{separator})|(?![\\w.-]))";
            text = Regex.Replace(text, named, m => home ? "~" + m.Groups["sep"].Value : m.Groups["sep"].Success ? "" : ".", OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None);
        }
        return text;
    }

    static Classed Command(string command, string copy)
    {
        var root = Real(copy);
        var kinds = new HashSet<string>();
        var paths = new List<string>();
        var (segments, compound) = Lex(command);
        var readOnly = !compound && segments.Count == 1;
        foreach (var words in segments)
        {
            if (words.Count == 0) continue;
            var verb = Verb(words[0]);
            var deleting = DeleteVerbs.Contains(verb);
            var tail = words.Skip(1).ToList();
            var reads = ReadOnlyVerbs.Contains(verb);
            if (verb == "git")
            {
                var (sub, args, configured) = Git(tail);
                switch (sub)
                {
                    case "push": kinds.Add(args.Any(Forced) ? Rewrite : Push); break;
                    case "reset" or "filter-branch" when args.Any(a => SharedBranch().IsMatch(a)): kinds.Add(Rewrite); break;
                    case "clean": deleting = true; break;
                }
                reads = !configured && ReadOnlyGit.Contains(sub ?? "") && !args.Any(a => a.StartsWith("--output", StringComparison.Ordinal));
            }
            readOnly &= reads;
            foreach (var word in tail)
            {
                if (Switch().IsMatch(word)) continue;   // a Windows switch such as `dir /s`, not the place `/s`
                var named = OptionPrefix().Replace(RedirectPrefix().Replace(word, ""), "");
                if (!PathLike(named)) continue;
                var path = Resolve(named, copy);
                paths.Add(path);
                if (!Within(path, root)) kinds.Add(deleting ? Delete : Widen);
            }
        }
        return new(Strictest.FirstOrDefault(kinds.Contains) ?? (readOnly ? null : Unclassed), paths);
    }

    /// <summary>`git`'s own options (`-c` and `-C` take a word), then its subcommand and the words after it; whether `-c` was used, since a
    /// configuration can make any word run anything.</summary>
    static (string? Sub, List<string> Args, bool Configured) Git(List<string> words)
    {
        var configured = false;
        var i = 0;
        for (; i < words.Count && words[i].StartsWith('-'); i++)
        {
            configured |= words[i].StartsWith("-c", StringComparison.Ordinal);
            if (GitOptionsWithAnArgument.Contains(words[i])) i++;
        }
        return i < words.Count ? (words[i], words[(i + 1)..], configured) : (null, [], configured);
    }

    static bool Forced(string arg) =>
        arg is "--mirror" or "--delete" or "-d" || arg.StartsWith("--force", StringComparison.Ordinal) || arg.Length > 1 && arg[0] == '+' || ShortWithForce().IsMatch(arg);

    static string Verb(string word)
    {
        var name = word[(word.LastIndexOfAny(['/', '\\']) + 1)..].ToLowerInvariant();
        return name.EndsWith(".exe", StringComparison.Ordinal) ? name[..^4] : name;
    }

    /// <summary>Splits a command into its segments of words as a shell reads them: quotes opened and closed inside a word are dropped, and a
    /// separator, pipe, redirect, substitution, subshell or leading assignment makes the command compound (never read-only).</summary>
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
                case ' ' or '\t' or '\r': EndWord(); break;
                case ';' or '&' or '|' or '\n' or '(' or ')':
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

    /// <summary>A word that names a place beyond a bare relative name: rooted, a drive, home or a variable, or one that climbs out with `..`.</summary>
    static bool PathLike(string word)
    {
        if (word.Length == 0 || word is "\\" || word.StartsWith('-') || word.StartsWith("$(", StringComparison.Ordinal) || word.Contains("://")) return false;
        return word.StartsWith('/') || word.StartsWith('\\') || word.StartsWith('~') || word.StartsWith('$') || word.StartsWith('%')
            || word.Length > 1 && word[1] == ':' && char.IsLetter(word[0])
            || word.Split('/', '\\').Contains("..");
    }

    static bool Beyond(string path) => path.StartsWith('~') || path.StartsWith('$') || path.StartsWith('%');

    static string Resolve(string path, string copy)
    {
        if (Beyond(path)) return path;   // home or a variable: beyond the copy
        try { return Real(Path.GetFullPath(path, copy)); }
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

    /// <summary>The path as the file system has it: each part that is a link or junction is followed to where it leads, so a place in the copy
    /// that leads out of it is outside.</summary>
    static string Real(string full, int depth = 0)
    {
        var root = Path.GetPathRoot(full) ?? "";
        var current = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (part.Length == 0) continue;
            current = Path.Combine(current, part);
            if (depth > 8) continue;
            try
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.LinkTarget is not null && info.ResolveLinkTarget(true)?.FullName is { } target) current = Real(target, depth + 1);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* not readable as a link: it stays as named */ }
        }
        return current;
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
