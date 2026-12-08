using Daoris.Kernel;

namespace Daoris.Access;

/// <summary>The pattern grammar of a `run` rule and its matching, over an act's argv and nothing else (D412): token by token as Codex's prefix rules do, the program by its name (`GIT.exe` is `git`) unless it is
/// given as a path, which only a rule naming that path matches; any other token as written; `{repo}/&lt;glob&gt;` a place inside the work area; a last `*` any remaining tokens, none of which may match a `!&lt;glob&gt;`
/// written in the pattern (a glob's `*` any letters). A bare `*` matches no argv: the rule names the delegation, not a command. A glob that overruns its bound throws
/// <see cref="System.Text.RegularExpressions.RegexMatchTimeoutException"/>, which the gate reads as matching only where its rule is stricter than allow. Suggestions for a card are written in the same grammar.</summary>
public static class Matcher
{
    static readonly HashSet<string> Subcommanded = new(["git", "npm", "pnpm", "yarn", "dotnet", "cargo", "go", "pip", "uv", "make"], StringComparer.Ordinal);
    /// <summary>Commands that run another, which no suggestion names, as Claude Code offers them no rule.</summary>
    static readonly HashSet<string> Wrappers = new(["sudo", "doas", "su", "runas", "env", "xargs", "exec", "eval", "source", "nohup", "time", "timeout", "nice",
        "ionice", "stdbuf", "watch", "strace", "chroot", "command", "builtin", "sh", "bash", "zsh", "dash", "fish", "pwsh", "powershell", "cmd", "start",
        "start-process", "invoke-expression", "iex", "npx", "uvx"], StringComparer.Ordinal);
    /// <summary>Commands that move the shell's directory, which no suggestion names.</summary>
    static readonly HashSet<string> Moves = new(["cd", "chdir", "pushd", "popd", "set-location", "sl", "push-location", "pop-location"], StringComparer.Ordinal);

    /// <summary>Whether a rule's pattern matches one simple command of an act, its places read through this evaluation's resolution.</summary>
    public static bool Matches(string pattern, IReadOnlyList<string> argv, Resolution area)
    {
        var tokens = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var not = tokens.Where(t => t.Length > 1 && t[0] == '!').Select(t => t[1..]).ToList();
        var main = tokens.Where(t => !(t.Length > 1 && t[0] == '!')).ToList();
        var rest = main is [.., "*"];
        if (rest) main.RemoveAt(main.Count - 1);
        if (main.Count == 0 || (rest ? argv.Count < main.Count : argv.Count != main.Count)) return false;
        return main.Select((t, n) => Fits(t, argv[n], n == 0, area, argv[0] is "Grep" or "Glob")).All(fit => fit) && argv.Skip(main.Count).All(w => !not.Any(x => Globs.Match(x, w, false)));   // a glob that overruns throws: the gate applies the statement only where it is stricter than allow
    }

    static bool Fits(string token, string word, bool first, Resolution area, bool search) => token.StartsWith("{repo}/", StringComparison.Ordinal)
        ? area.Inside(word, search) is { } inside && Globs.Match(token[7..], inside, true) : first && Shell.Pathless(word) ? Shell.Verb(token) == Shell.Verb(word) : token == word;

    /// <summary>The narrow pattern Claude Code's "don't ask again" offers for one simple command: a tool of subcommands' words up to its subcommand (and the script a
    /// `run` names), then `*`; any other command exactly as it was asked, one given by its path among them. None for one that runs another or moves the shell's
    /// directory, or where a word it would say holds a space, a `*`, a brace or opens with `!`.</summary>
    public static string? Suggest(IReadOnlyList<string> argv)
    {
        if (argv.Count == 0 || Wrapper(argv) || Moves.Contains(Shell.Verb(argv[0]))) return null;
        var first = argv[0];
        var prefix = Shell.Pathless(first) && Subcommanded.Contains(Shell.Verb(first)) && argv.Count > 1 && !argv[1].StartsWith('-')
            ? argv[1] == "run" && argv.Count > 2 && !argv[2].StartsWith('-') ? 3 : 2 : 0;
        var said = prefix > 0 ? argv.Take(prefix).Select((w, n) => n == 0 ? Shell.Verb(w) : w).ToList() : [.. argv];
        return said.All(w => w.Length > 0 && !w.StartsWith('!') && w.IndexOfAny([' ', '\t', '*', '{', '}']) < 0) ? string.Join(' ', prefix > 0 ? said.Append("*") : said) : null;
    }

    /// <summary>A command that runs another, which no suggestion names.</summary>
    static bool Wrapper(IReadOnlyList<string> words) => Shell.Verb(words[0]) is var verb && (Wrappers.Contains(verb)
        || verb == "find" && words.Any(w => w is "-exec" or "-execdir" or "-ok" or "-okdir" or "-delete")
        || Subcommanded.Contains(verb) && words.Count > 1 && words[1] is "exec" or "x" or "dlx");
}

/// <summary>One evaluation's resolution of an act's words through the work area (the kernel's port): each word is asked once and kept for this evaluation only, so every rule of one walk sees the same answer and none is kept past it.</summary>
public sealed class Resolution(ActCommand? command, IWorkArea area)
{
    readonly Dictionary<(string, bool), string?> asked = [];

    /// <summary>The place the word names, asked of the area once in this evaluation.</summary>
    public string? Inside(string word, bool rootCounts)
    {
        if (!asked.TryGetValue((word, rootCounts), out var inside)) asked[(word, rootCounts)] = inside = area.Inside(word, command?.Cwd, command?.Root, rootCounts);
        return inside;
    }
}
