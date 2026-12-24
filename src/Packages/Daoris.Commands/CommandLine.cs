using System.Text;
using System.Text.RegularExpressions;

namespace Daoris.Commands;

public enum LineFault { OpenQuote, ShellSyntax, NoProgram }

/// <summary>The line cannot be read as one program and its arguments. The message says what to write instead.</summary>
public sealed class CommandLineException(LineFault fault, string message, string mark = "", int at = 0) : FormatException(message)
{
    public LineFault Fault { get; } = fault;
    /// <summary>What stands in the way, and which character of the line it is, from 1.</summary>
    public string Mark { get; } = mark;
    public int At { get; } = at;
}

/// <summary>One program and its arguments, written as a line: a project's check or landing, a person's command. The same line gives the
/// same arguments on every system, and no shell reads it. Whitespace parts the arguments and quotes hold them together, `"…"` and `'…'`
/// alike. A backslash, `$`, `%` or `*` stays part of a path or a pattern. A quote inside an argument is written the way any shell's users
/// write it: in the other kind of quotes, doubled, or as `\"`. In a path of Linux a backslash before a space or a symbol is sh's own, as its
/// completion writes `/mnt/d/two\ words/a\ \(2\)`.
///
/// What would run otherwise than it reads is refused, such as `a &amp;&amp; b`, which would start `a` alone. A symbol that parts no two commands
/// is an argument: `find … ;`. A script is text for a shell: <see cref="Script"/> finds one that reads it as it is written.
/// Arguments already given as a list never come through here.</summary>
public static partial class CommandLine
{
    /// <param name="Quote">The quotes that held it, `+` for both kinds, or none. What a backslash held counts as held by `"`.</param>
    readonly record struct Word(string Text, char Quote = '\0');

    /// <summary>The words of a line that starts no program.</summary>
    public static string[] Words(string text) => [.. Read(text).Select(word => word.Text)];

    public static string[] Program(string text)
    {
        var line = text.Trim();
        return Read(line, (syntax, at) => throw NeedsShell(line, syntax, at)) is [var program, ..] words && !string.IsNullOrWhiteSpace(program.Text)
            ? [.. words.Select(word => word.Text)] : throw new CommandLineException(LineFault.NoProgram, "Name a program.");
    }

    /// <summary>What runs a script. bash is given the text as its one last argument, and so is PowerShell. On Windows it is a shell that is always there
    /// wherever one reads the script as it is written. Windows PowerShell knows no `&amp;&amp;` outside quotes. cmd does, but takes the quotes in a single
    /// argument for a program's. So where there are quotes, or a line that goes on in the next one, it is given the words, and whoever starts it
    /// writes them side by side with quotes around each that holds a space. PowerShell 7 reads what neither can.</summary>
    public static string[] Script(string text, bool windows)
    {
        // sh takes the `\r` of a line copied from Windows for a part of its last word.
        if (!windows) return ["bash", "-c", text.Replace("\r\n", "\n", StringComparison.Ordinal)];
        var line = text.Trim();
        var joins = line.Contains("&&") || line.Contains("||");
        // A backtick is PowerShell's `\`, and `&` starts a program there. Neither means that to cmd or to this reading.
        if (!line.Contains('`') && !line.StartsWith('&'))
            try
            {
                bool joined = false, lines = false;
                var words = Read(line, (syntax, _) => { joined |= syntax is "&&" or "||"; lines |= syntax == "\n"; });
                joins = joined;
                if (!lines && (joins || OnlyCmd(words)) && Cmd(line, words) is { } given) return ["cmd", "/d", "/c", .. given];
            }
            catch (CommandLineException) { }   // A quote is open. The shell says so in its own words.
        return [joins ? "pwsh" : "powershell", "-NoProfile", "-Command", text];
    }

    /// <summary>What cmd is given to read this line as it is written, or null where it would run something else.</summary>
    static string[]? Cmd(string line, List<Word> words)
    {
        var whole = line.AsSpan().IndexOfAny('\r', '\n') < 0 && words.TrueForAll(word => word.Quote == '\0');
        for (var at = 0; at < words.Count; at++)
        {
            var (text, quote) = words[at];
            var begins = Begins(words, at);
            // `$` begins a variable of PowerShell, and `;` parts two commands there.
            if (text.Contains('\n') || text.Contains('$') && quote != '\'') return null;
            if (quote == '\0')
            {
                if (text.Contains(';') || !whole && text.Contains('^') || begins && NotCmd().IsMatch(text)) return null;
                // `cd D:\work` leaves cmd on the drive it was on, and what follows would run there.
                if (begins && Changes(text) && at + 1 < words.Count && words[at + 1].Text is [_, ':', ..]) return null;
            }
            // Only a space brings the quotes back that keep these from cmd. A `"` within ends them, and a variable is read in them all the same.
            else if (text.AsSpan().IndexOfAny("&|<>^%") >= 0
                && (text.AsSpan().IndexOfAny(' ', '\t') < 0 || text.Contains('"') || quote != '"' && text.Contains('%'))) return null;
        }
        // cmd takes a `^` away unless it stands before a symbol, where that is what it is for.
        if (whole) return Caret().IsMatch(line) ? null : [line];
        // A quote right after `/c` goes, with the last one of the line. `@` starts what follows it, and nothing else.
        return [.. words[0].Quote == '\0' ? Array.Empty<string>() : ["@"], .. words.Select(word => word.Text)];
    }

    /// <summary>Whether PowerShell would run something else, or nothing: a program in quotes with an argument after it, `cd /d` or `%PATH%`.</summary>
    static bool OnlyCmd(List<Word> words)
    {
        for (var at = 0; at < words.Count; at++)
        {
            var (text, quote) = words[at];
            if (quote is '\0' or '"' && Variable().IsMatch(text)) return true;
            if (!Begins(words, at) || at + 1 == words.Count || words[at + 1] is not { Text: [var next, ..] argument }) continue;
            if (quote == '\0' ? Changes(text) && argument.Equals("/d", StringComparison.OrdinalIgnoreCase)
                : text.AsSpan().IndexOfAny('/', '\\') >= 0 && next is not ('|' or '&' or '<' or '>')) return true;
        }
        return false;
    }

    static bool Begins(List<Word> words, int at) => at == 0 || words[at - 1] is { Quote: '\0', Text: "&&" or "||" or "|" or "&" };
    static bool Changes(string command) => command.Equals("cd", StringComparison.OrdinalIgnoreCase) || command.Equals("chdir", StringComparison.OrdinalIgnoreCase);

    // How a command begins that cmd cannot start: `./tool`, PowerShell's `&` and its names for its own commands.
    [GeneratedRegex(@"^(\.{1,2}/|(&|ls|cat|cp|mv|rm|pwd|sleep)$|[A-Z][a-z]+-[A-Z])")]
    private static partial Regex NotCmd();

    [GeneratedRegex(@"\^(?![&|<>])")]
    private static partial Regex Caret();

    // In capitals, as Windows names its own. The `%an%n` of a format for Git is not one.
    [GeneratedRegex("%[A-Z][A-Z0-9_]+%")]
    private static partial Regex Variable();

    /// <summary>A line <see cref="Program"/> reads back as exactly these arguments.</summary>
    public static string Write(IEnumerable<string> arguments) => string.Join(' ', arguments.Select(Written));

    static string Written(string argument, int at)
    {
        var plain = argument.Length > 0 && argument.AsSpan().IndexOfAny("\"';|&<>()!") < 0 && !argument.Any(char.IsWhiteSpace)
            && (at > 0 || !argument.Contains('=')) && !(argument.Contains('/') && argument.Contains('\\'));
        return plain ? argument : !argument.Contains('"') ? $"\"{argument}\"" : "'" + argument.Replace("'", "''", StringComparison.Ordinal) + "'";
    }

    /// <param name="mark">Told of each thing outside quotes that means something only to a shell, and where it is. Without it the line starts no program.</param>
    static List<Word> Read(string line, Action<string, int>? mark = null)
    {
        var command = mark is not null;
        var words = new List<Word>();
        var word = new StringBuilder();
        bool started = false, escaped = false;   // escaped: this word already holds a quote written as `\"`
        var folders = false;   // a `\"` has ended a folder's name. Another reading had it go on, so no later one is taken for the middle of a path.
        var closed = -1;
        var quote = '\0';
        void End()
        {
            if (started) words.Add(new(word.ToString(), quote));
            word.Clear();
            started = escaped = false;
            quote = '\0';
        }
        void Held(char by) => quote = quote == '\0' || quote == by ? by : '+';
        for (var at = 0; at < line.Length; at++)
        {
            var c = line[at];
            var slashed = started && at > 0 && line[at - 1] == '\\';
            if (slashed && (c == '"' && (escaped || folders || Ends(line, at + 1) || !IsFolder(word)) || c == '\'' && closed == at - 2))
            {
                word[^1] = c;   // the `\` before it
                Held('"');
                if (c == '"') escaped = true;
                else closed = at;   // `'it'\''s'`: the next quote goes on with the argument
            }
            else if (slashed && " ';|&<>()!$#[]{}".Contains(c) && IsLinux(word)) { word[^1] = c; Held('"'); }
            // Inside a word a single quote is an apostrophe, as in O'Brien, unless a value begins there: --name='two words'.
            else if (c == '"' || c == '\'' && (!started || closed == at - 1 || line[at - 1] == '='))
            {
                Held(c);
                closed = at = Quoted(line, at, word);
                started = true;
                folders |= c == '"' && word is [.., '\\'];
            }
            else if (command && slashed && word.Length == 1 && c is ';' or '|' or '&' or '<' or '>' or '(' or ')' or '!' && Ends(line, at + 1))
            {
                word[0] = c;   // `\;` alone, as sh wants an argument that is a symbol
                Held('"');
            }
            else if (command && at == 0 && c == '&' && Ends(line, 1)) { }   // PowerShell's way to start a program whose path is in quotes
            else if (command && Syntax(line, at, started, word, words.Count == 0 && closed < 0) is { } syntax)
            {
                mark!(syntax, at);
                if (syntax is "&&" or "||" or "&" or "|" or ";")
                {
                    End();
                    words.Add(new(syntax));
                    at += syntax.Length - 1;
                }
                else { word.Append(c); started = true; }
            }
            // The wide space of Chinese and Japanese belongs to a folder's name there. Between words it was typed for a plain one.
            else if (!char.IsWhiteSpace(c) || c == '\u3000' && Holds(word, '/', '\\')) { word.Append(c); started = true; }
            else if (command && c is '\r' or '\n')
            {
                // The mark a shell's line ends with to go on in the next one.
                if (started && word.Length == 1 && line[at - 1] is '\\' or '`' or '^')
                {
                    word.Clear();
                    started = false;
                }
                else
                {
                    mark!("\n", at);
                    End();
                }
                if (c == '\r' && at + 1 < line.Length && line[at + 1] == '\n') at++;
            }
            else End();
        }
        End();
        return words;
    }

    /// <summary>Adds what the quote opened here holds and gives the place of the quote that closes it.</summary>
    static int Quoted(string line, int open, StringBuilder word)
    {
        var inner = false;   // within a pair of quotes the argument itself holds
        for (var from = open + 1; ;)
        {
            var at = line.IndexOf(line[open], from);
            if (at < 0)
                throw new CommandLineException(LineFault.OpenQuote, $"The quote {line[open]} opened at character {open + 1} is not closed.", line[open..(open + 1)], open + 1);
            word.Append(line, from, at - from);
            // At the end of an argument the backslash ends a folder's name: "C:\two words\".
            if (line[at] == '"' && at > from && line[at - 1] == '\\' && (inner || !Ends(line, at + 1))) word[^1] = '"';
            else if (at + 1 < line.Length && line[at + 1] == line[at]) word.Append(line[at++]);
            else return at;
            (inner, from) = (!inner, at + 1);
        }
    }

    static bool Ends(string line, int at) => at >= line.Length || char.IsWhiteSpace(line[at]);

    // C:\ or src\, where a quote begins the rest of a path, but not {\ or =\, where it is a quote of the argument's own.
    static bool IsFolder(StringBuilder word) => word.Length > 1 && (char.IsLetterOrDigit(word[^2]) || !char.IsAscii(word[^2]) || word[^2] is '.' or '_' or '-' or '%' or ')' || word.Length == 3 && word[1] == ':');

    // /work/draft\ or --to=./x\, where sh's completion goes on with a space or a symbol of the name. `src\`, `D:/x\` and `/out:x\` are folders of Windows.
    static bool IsLinux(StringBuilder word)
    {
        var path = word.ToString(0, word.Length - 1);
        path = path[(path.IndexOf('=') + 1)..];
        return !path.Contains('\\') && (path.StartsWith("./", StringComparison.Ordinal) || path.StartsWith("../", StringComparison.Ordinal)
            || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith('/') && !path.Contains(':'));
    }

    static bool Holds(StringBuilder word, char one, char other) => !All(word, c => c != one && c != other);

    /// <summary>What a shell would act on at this character outside quotes, or none where it belongs to an argument.</summary>
    static string? Syntax(string line, int at, bool started, StringBuilder word, bool first)
    {
        var c = line[at];
        if (string.CompareOrdinal(line, at, "&&", 0, 2) == 0 || string.CompareOrdinal(line, at, "||", 0, 2) == 0 || string.CompareOrdinal(line, at, "$(", 0, 2) == 0)
            return line.Substring(at, 2);
        // `CI=1 tool`: only a shell sets a variable so.
        if (c == '=' && first && started && !char.IsDigit(word[0]) && All(word, letter => char.IsAsciiLetterOrDigit(letter) || letter == '_')) return $"{word}=";
        if (c is not (';' or '|' or '&' or '<' or '>')) return null;
        if (c is '<' or '>')
        {
            // A redirection begins a word or follows a stream's number. `>=1.2`, `<name>` and `a->b` are words.
            if (started && !All(word, char.IsDigit)) return null;
            var end = at;
            while (!Ends(line, end)) end++;
            var rest = line[at..end];
            if (rest is [_, '=', _, ..] || c == '<' && rest.Contains('>')) return null;
            if (started || rest.Length > 1) return word + rest;
        }
        else if (!Ends(line, at + 1) && started) return null;   // in an address, a pattern or a list of folders
        // Alone, with nothing or only an option after it, it can part no two commands.
        if (!started && Ends(line, at + 1) && line.AsSpan(at + 1).TrimStart() is var next && (next.IsEmpty ? c != '&' : next[0] == '-')) return null;
        return c.ToString();
    }

    static bool All(StringBuilder word, Func<char, bool> are)
    {
        for (var at = 0; at < word.Length; at++) if (!are(word[at])) return false;
        return true;
    }

    static CommandLineException NeedsShell(string line, string syntax, int at) => new(LineFault.ShellSyntax,
        (syntax == "\n" ? "A line break" : $"`{syntax}`") + " means something only to a shell, and this line is started without one, so part of it would not run as written. " +
        $"Hand the whole line to a shell: {Write(Script(line, windows: true))} on Windows, {Write(Script(line, windows: false))} on Linux. If it is an argument, put it in quotes.",
        syntax, at + 1);
}
