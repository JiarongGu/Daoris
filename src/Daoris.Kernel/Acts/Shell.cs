using System.Text;

namespace Daoris.Kernel;

/// <summary>Lowers a shell's text to argv, as Claude Code and Codex do before they match, failing closed; pure, one grammar for every driver. A shell tool's text lowers only when it is all Codex's literal subset,
/// recognised per shell with no parser: plain words, single-quoted strings (PowerShell's `''` a quote), and double-quoted ones holding no `$`, backquote or `\`, joined by `&&`, `||`, `;` and `|`.
/// Anything else cannot be lowered: braces, globs, `\` in bash, `~`, `^`, `#`, `$`, a backquote, a substitution, a redirect, a background `&`, a control character
/// or a carriage return, anything beyond ASCII, a bash word opening with `=`, and in PowerShell a bare `$ @ , %`, a `-Param:value`, an empty word, a word still
/// holding `"` or `""` within double quotes (Windows PowerShell splits such a word for a native program). A shell tool's own argv is read only as exactly a shell
/// named bare and its script (`bash|sh|zsh -c` or `-lc`, `powershell|pwsh [-NoProfile] -Command|-c`); any other is opaque.</summary>
public static class Shell
{
    /// <summary>A shell tool's own argv, read only as exactly a shell named bare and its script, which that shell's recogniser lowers; any other is opaque.</summary>
    public static IReadOnlyList<IReadOnlyList<string>>? Unwrap(IReadOnlyList<string> argv) => Script(argv) is { } s ? Lower(s.Text, s.PowerShell) : null;

    /// <summary>The script of a shell named bare in a shell tool's own argv (`bash|sh|zsh -c` or `-lc`, `powershell|pwsh [-NoProfile] -Command|-c`), and whether PowerShell reads it; none for any other argv.</summary>
    public static (string Text, bool PowerShell)? Script(IReadOnlyList<string> argv)
    {
        if (argv.Count is < 3 or > 4 || !Pathless(argv[0]) || argv.Any(w => w.Any(c => c is < ' ' or > '~'))) return null;
        var program = Verb(argv[0]);
        if (program is "bash" or "sh" or "zsh") return argv is [_, "-c" or "-lc", var script] ? (script, false) : null;
        static bool Command(string flag) => flag.Equals("-Command", StringComparison.OrdinalIgnoreCase) || flag.Equals("-c", StringComparison.OrdinalIgnoreCase);
        var flags = argv.Skip(1).SkipLast(1).ToList();
        return program is "powershell" or "pwsh" && (flags is [var c] && Command(c) || flags is [var n, var d] && n.Equals("-NoProfile", StringComparison.OrdinalIgnoreCase) && Command(d))
            ? (argv[^1], true) : null;
    }

    /// <summary>Lowers a shell's text to its simple commands, each an argv, when every word is in the literal subset; else none.</summary>
    public static IReadOnlyList<IReadOnlyList<string>>? Lower(string text, bool powershell)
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

    public static bool Pathless(string word) => word.IndexOfAny(['/', '\\']) < 0;

    /// <summary>A program by its name: its last part, lower case, without `.exe`.</summary>
    public static string Verb(string word)
    {
        var name = word[(word.LastIndexOfAny(['/', '\\']) + 1)..].ToLowerInvariant();
        return name.EndsWith(".exe", StringComparison.Ordinal) ? name[..^4] : name;
    }
}
