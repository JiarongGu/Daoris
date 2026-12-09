using System.Text;

namespace Daoris.Hal.Windows;

/// <summary>What Windows is given to start a file, by its kind, with no system call: one runner a kind. An executable runs
/// itself, its arguments quoted for the C runtime's parser; a batch file runs through `cmd.exe`, its arguments quoted for
/// `cmd.exe` as Rust's standard library does since CVE-2024-24576 (`%` kept from expansion, quotes doubled, what it
/// cannot carry refused). A kind with no runner here (a PowerShell script, a text file) is not runnable.</summary>
static class CommandLines
{
    const int Limit = 32767;   // CreateProcessW's command line, its terminating zero included

    public abstract record Plan
    {
        Plan() { }

        public sealed record Run(string Application, string CommandLine) : Plan;

        public sealed record Refused(StartFailure Why, string Detail) : Plan;
    }

    public static Plan For(string file, IReadOnlyList<string> arguments, string systemFolder)
    {
        Plan plan = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".exe" or ".com" => new Plan.Run(file, Executable(file, arguments)),
            ".bat" or ".cmd" => Batch(file, arguments, Path.Combine(systemFolder, "cmd.exe")),
            var kind => new Plan.Refused(StartFailure.NotRunnable, $"'{file}' is a {(kind.Length == 0 ? "file with no extension" : kind + " file")}, and no runner for its kind is written"),
        };
        return plan is Plan.Run run && run.CommandLine.Length >= Limit
            ? new Plan.Refused(StartFailure.Unrepresentable, $"the command line is {run.CommandLine.Length} characters, past Windows' {Limit - 1}: give a long input through the program's input")
            : plan;
    }

    /// <summary>The environment as the block CreateProcessW reads: sorted as the system keeps its own, each entry and the block
    /// ending in a zero.</summary>
    public static string Block(IReadOnlyDictionary<string, string> environment)
    {
        var block = new StringBuilder();
        foreach (var (name, value) in environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            block.Append(name).Append('=').Append(value).Append('\0');
        return block.Append('\0').ToString();
    }

    static string Executable(string file, IReadOnlyList<string> arguments)
    {
        var line = new StringBuilder(Quote(file));
        foreach (var argument in arguments) line.Append(' ').Append(Quote(argument));
        return line.ToString();
    }

    // As the C runtime reads it back: backslashes doubled before a quote and at the end, quotes escaped; an empty argument
    // is a pair of quotes.
    static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0) return argument;
        var quoted = new StringBuilder("\"");
        for (var at = 0; at < argument.Length; at++)
        {
            var slashes = 0;
            while (at < argument.Length && argument[at] == '\\') { slashes++; at++; }
            if (at == argument.Length) { quoted.Append('\\', slashes * 2); break; }
            if (argument[at] == '"') quoted.Append('\\', slashes * 2 + 1).Append('"');
            else quoted.Append('\\', slashes).Append(argument[at]);
        }
        return quoted.Append('"').ToString();
    }

    // `cmd.exe /e:ON /v:OFF /d /c ""script" args"`: extensions on (the `%` guard needs them), delayed expansion and AutoRun
    // off, the whole line in one more pair of quotes that cmd takes off.
    static Plan Batch(string file, IReadOnlyList<string> arguments, string cmd)
    {
        if (file.Contains('"') || file.EndsWith('\\')) return new Plan.Refused(StartFailure.Unrepresentable, $"'{file}' cannot be named to cmd.exe");
        var line = new StringBuilder("cmd.exe /e:ON /v:OFF /d /c \"\"").Append(file).Append('"');
        foreach (var argument in arguments)
        {
            if (argument.IndexOfAny(['\r', '\n']) >= 0)
                return new Plan.Refused(StartFailure.Unrepresentable, "a batch file cannot be given a line break in an argument: give it through the program's input");
            line.Append(' ').Append(BatchArgument(argument));
        }
        return new Plan.Run(cmd, line.Append('"').ToString());
    }

    // Quoted when empty, ending in a backslash, or holding any ASCII symbol but `#$*+-./:?@\_` or a control character;
    // inside, a quote is doubled (with the backslashes before it), and `%` becomes `%%cd:~,%`, a no-op substring of the
    // current folder that keeps cmd from reading a `%NAME%` as a variable.
    static string BatchArgument(string argument)
    {
        const string Unquoted = @"#$*+-./:?@\_";
        var quote = argument.Length == 0 || argument.EndsWith('\\')
            || argument.Any(c => char.IsAscii(c) && !char.IsAsciiLetterOrDigit(c) && !Unquoted.Contains(c) || char.IsControl(c));
        var written = new StringBuilder();
        if (quote) written.Append('"');
        var slashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\') slashes++;
            else
            {
                if (c == '"') written.Append('\\', slashes).Append('"');
                else if (c == '%') written.Append("%%cd:~,");
                slashes = 0;
            }
            written.Append(c);
        }
        if (quote) written.Append('\\', slashes).Append('"');
        return written.ToString();
    }
}
