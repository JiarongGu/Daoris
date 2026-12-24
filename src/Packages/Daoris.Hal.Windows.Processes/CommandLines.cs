using System.Text;

namespace Daoris.Hal.Windows;

/// <summary>What Windows is given to start a file, by its kind, with no system call: one runner a kind. An executable runs
/// itself, its arguments quoted for the C runtime's parser; a batch file runs through `cmd.exe`, its arguments quoted for
/// `cmd.exe` as Rust's standard library does since CVE-2024-24576 (`%` kept from expansion, quotes doubled, whatever
/// would part an argument quoted, what it cannot carry refused). A kind with no runner here (a PowerShell script, a text
/// file) is not runnable. A batch file's `%~1` sees what its `%*` hands on, quotes doubled: right for a program it starts.
/// `cmd.exe` also sets ComSpec and PROMPT for what it runs when they are not given.</summary>
static class CommandLines
{
    const int WindowsLimit = 32767, CmdLimit = 8191;   // the command line CreateProcessW takes; the line cmd.exe reads

    public abstract record Plan
    {
        Plan() { }

        /// <summary>Batch: `cmd.exe` reads the file, line by line.</summary>
        public sealed record Run(string Application, string CommandLine, string Environment, bool Batch = false) : Plan;

        public sealed record Refused(StartFailure Why, string Detail) : Plan;
    }

    public static Plan For(string file, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string workingFolder, string systemFolder)
    {
        if (environment.Keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            return new Plan.Refused(StartFailure.Unrepresentable, $"the variable {twice.Key} is given twice, differing only in case, which Windows holds as one");
        var plan = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".exe" or ".com" => Limited(new Plan.Run(file, Executable(file, arguments), Block(environment)), WindowsLimit, "Windows'"),
            ".bat" or ".cmd" => Batch(file, arguments, environment, workingFolder, Path.Combine(systemFolder, "cmd.exe")),
            var kind => new Plan.Refused(StartFailure.NotRunnable, $"'{file}' is a {(kind.Length == 0 ? "file with no extension" : kind + " file")}, and no runner for its kind is written"),
        };
        return plan;
    }

    static Plan Limited(Plan.Run run, int limit, string whose) => run.CommandLine.Length < limit ? run
        : new Plan.Refused(StartFailure.Unrepresentable, $"the command line is {run.CommandLine.Length} characters, past {whose} {limit - 1}: give a long input through the program's input");

    /// <summary>The environment as the block CreateProcessW reads: sorted as the system keeps its own, each entry ending in a
    /// zero and the block in one more; an empty block is two zeros.</summary>
    static string Block(IReadOnlyDictionary<string, string> environment)
    {
        var block = new StringBuilder();
        foreach (var (name, value) in environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            block.Append(name).Append('=').Append(value).Append('\0');
        if (block.Length == 0) block.Append('\0');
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
    // off, the whole line in one more pair of quotes that cmd takes off. A script's name is read with its `%` expanded, so a
    // name holding one is refused; cmd cannot stand in a shared folder (it falls back to the Windows folder), nor read a
    // line of 8,191 characters or more.
    static Plan Batch(string file, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string folder, string cmd)
    {
        if (file.IndexOfAny(['"', '%']) >= 0 || file.EndsWith('\\')) return new Plan.Refused(StartFailure.Unrepresentable, $"'{file}' cannot be named to cmd.exe as it is");
        if (folder.StartsWith(@"\\", StringComparison.Ordinal))
            return new Plan.Refused(StartFailure.NoWorkingFolder, $"a batch file cannot run in the shared folder '{folder}': cmd.exe would run it in the Windows folder");
        var line = new StringBuilder("cmd.exe /e:ON /v:OFF /d /c \"\"").Append(file).Append('"');
        foreach (var argument in arguments)
        {
            if (argument.IndexOfAny(['\r', '\n']) >= 0)
                return new Plan.Refused(StartFailure.Unrepresentable, "a batch file cannot be given a line break in an argument: give it through the program's input");
            line.Append(' ').Append(BatchArgument(argument));
        }
        return Limited(new Plan.Run(cmd, line.Append('"').ToString(), Block(environment), Batch: true), CmdLimit, "cmd.exe's");
    }

    // Quoted when empty, ending in a backslash, or holding any ASCII symbol but `#$*+-./:?@\_`, a control character or a
    // space of any script (cmd parts %1..%9 at Unicode spaces too, U+180E among them); inside, a quote is doubled (with the
    // backslashes before it), and `%` becomes `%%cd:~,%`, a no-op substring of the current folder that keeps cmd from
    // reading a `%NAME%` as a variable.
    static string BatchArgument(string argument)
    {
        const string Unquoted = @"#$*+-./:?@\_";
        var quote = argument.Length == 0 || argument.EndsWith('\\')
            || argument.Any(c => char.IsAscii(c) && !char.IsAsciiLetterOrDigit(c) && !Unquoted.Contains(c) || char.IsControl(c) || char.IsWhiteSpace(c) || c == '᠎');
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
