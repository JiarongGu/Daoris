using System.Text;
using System.Text.Json;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>What a program is handed: its arguments, environment, folder and three byte streams.</summary>
public sealed record ProgramIo(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment, FilePath WorkingFolder,
    Stream Input, Stream Output, Stream Error);

/// <summary>The behaviour stub: one small script language, run in memory by the stand-in (<see cref="FakeProcesses"/>) and as
/// a real program by this project's executable, so one check reads the same against both. The script is the first
/// argument, steps parted by `;`: `print x`, `eprint x` (to the error stream), `readline` (one line of input, printed
/// back), `echo` (every line of input until it ends), `env NAME` (its value, or `&lt;absent&gt;`), `cwd`, `args` (each further
/// argument as a JSON string), `exit n`, `hang` (until killed).</summary>
public static class Behaviour
{
    static readonly UTF8Encoding Utf8 = new(false);

    public static async Task<int> Run(ProgramIo io, CancellationToken killed)
    {
        await using var output = new StreamWriter(io.Output, Utf8) { AutoFlush = true, NewLine = "\n" };
        await using var error = new StreamWriter(io.Error, Utf8) { AutoFlush = true, NewLine = "\n" };
        using var input = new StreamReader(io.Input, Utf8);
        foreach (var step in io.Arguments[0].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var (verb, rest) = step.IndexOf(' ') is var at and > 0 ? (step[..at], step[(at + 1)..]) : (step, "");
            switch (verb)
            {
                case "print": await output.WriteLineAsync(rest); break;
                case "eprint": await error.WriteLineAsync(rest); break;
                case "readline": await output.WriteLineAsync(await input.ReadLineAsync(killed)); break;
                case "echo": while (await input.ReadLineAsync(killed) is { } line) await output.WriteLineAsync(line); break;
                case "env": await output.WriteLineAsync(io.Environment.TryGetValue(rest, out var value) ? value : "<absent>"); break;
                case "cwd": await output.WriteLineAsync(io.WorkingFolder.Text); break;
                case "args": foreach (var argument in io.Arguments.Skip(1)) await output.WriteLineAsync(JsonSerializer.Serialize(argument)); break;
                case "exit": return int.Parse(rest);
                case "hang": await Task.Delay(Timeout.Infinite, killed); break;
                default: throw new ArgumentException($"the stub knows no step '{step}'");
            }
        }
        return 0;
    }
}
