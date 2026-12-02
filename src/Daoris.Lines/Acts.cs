using Daoris.Copies;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daoris.Lines;

/// <summary>What a builder's permission ask comes to as an act of the closed kinds: `Kind` null is nothing the policy restricts, else a kind
/// Work's judge reads. Paths are the places the ask names, resolved against the copy. Match is the ask as an owner's "always" names it, as Claude Code's
/// prefix rules do: a command's first word, or its first two for a tool of subcommands (`git push`, `npm test`); a file tool's kind; none for a compound command.</summary>
internal sealed record Classed(string? Kind, IReadOnlyList<string> Paths)
{
    public string? Match { get; init; }
}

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
    /// <summary>The tools whose second word is a subcommand, so a match names it too.</summary>
    static readonly HashSet<string> Subcommanded = new(["git", "npm", "npx", "pnpm", "yarn", "dotnet", "cargo", "go", "gh", "docker", "kubectl", "pip"], StringComparer.Ordinal);

    [GeneratedRegex(@"^-[a-zA-Z]*f[a-zA-Z]*$")] private static partial Regex ShortWithForce();
    [GeneratedRegex(@"(?:^|/)(?:main|master|trunk|develop)$|^release|^origin/|^refs/")] private static partial Regex SharedBranch();
    [GeneratedRegex(@"^\d*(?:>>?|<)&?")] private static partial Regex RedirectPrefix();
    [GeneratedRegex(@"^(?:--[\w-]+=|-[A-Za-z](?=[/\\~$%]|[A-Za-z]:))")] private static partial Regex OptionPrefix();
    [GeneratedRegex(@"^/[A-Za-z?]$")] private static partial Regex Switch();

    public static Classed Classify(string tool, string detail, string copy)
    {
        var json = Parse(detail);
        if (Shell.Contains(tool)) return Command(json is null ? detail : Text(json, "command", "cmd") ?? detail, copy);
        var classed = Files(tool, json, copy);
        return classed with { Match = classed.Kind };
    }

    static Classed Files(string tool, JsonElement? json, string copy)
    {
        var root = CopyPaths.Real(copy);
        var paths = Named(json).Select(p => CopyPaths.Real(Path.GetFullPath(p, copy))).ToList();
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
        var root = CopyPaths.Real(copy);
        return string.Join(", ", paths.Select(p => Beyond(p) ? p : Within(p, root) ? Path.GetRelativePath(root, p).Replace('\\', '/') : "…/" + Path.GetFileName(p.TrimEnd('/', '\\'))));
    }

    static Classed Command(string command, string copy)
    {
        var root = CopyPaths.Real(copy);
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
        return new(Strictest.FirstOrDefault(kinds.Contains) ?? (readOnly ? null : Unclassed), paths)
            { Match = compound || segments.Count != 1 ? null : Verb(segments[0][0]) is var first && Subcommanded.Contains(first) && segments[0].Count > 1 && !segments[0][1].StartsWith('-') ? $"{first} {segments[0][1]}" : first };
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
