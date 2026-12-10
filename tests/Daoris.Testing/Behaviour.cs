using System.Text;
using System.Text.Json;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>What a program is handed: its arguments, environment, folder and three byte streams; a way to take the system's
/// polite stop signal itself (the handler runs at each one, apart from the program's own steps; a program that never takes
/// it is ended by the signal, as the system's default handler ends one); a way to use the machine, committing memory it
/// keeps to its end (false when the system refuses it) and using a processor for a time (a real program does both, the
/// stand-in counts them); as a real program, also a way to start a child of its own, which inherits its streams.</summary>
public sealed record ProgramIo(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment, FilePath WorkingFolder,
    Stream Input, Stream Output, Stream Error, Action<Action> TakeStopSignal, Func<long, bool> Commit, Action<TimeSpan> Busy, Func<string, Task>? Spawn = null);

/// <summary>The behaviour stub: one small script language, run in memory by the stand-in (<see cref="FakeProcesses"/>) and as
/// a real program by this project's executable, so one check reads the same against both. The script is the first
/// argument, steps parted by `;`: `print x`, `eprint x` (to the error stream), `readline` (one line of input, printed
/// back), `echo` (every line of input until it ends), `env NAME` (its value, or `&lt;absent&gt;`), `cwd`, `args` (each further
/// argument as a JSON string), `bulk n` (n bytes and a newline), `exit n`, `hang` (until killed), `onbreak n` (the stop
/// signal taken: at each, `break` printed and the program ended with n), `onbreak ignore` (`break` printed, and on),
/// `crash` (an exception nothing catches), `alloc n` (n MiB committed and kept to its end, or `refused` printed when the
/// system refuses it), `busy n` (n ms of a processor's time used). As a real program only:
/// `spawn script` (a child running the script, its steps parted by `|`, sharing this program's streams), `churn` (short
/// children started one after another until it is ended, as a busy tool starts them), `joinconsole pid`
/// (its console left for that program's: `joined` or the system's error), `hold path` (the file held open, unshared,
/// then `holding` and the process id printed, and a hang), `nowait` (its input pipe set to no-wait and back, as some runtimes do: `ok` or the
/// system's error).</summary>
public static class Behaviour
{
    static readonly UTF8Encoding Utf8 = new(false);

    public static async Task<int> Run(ProgramIo io, CancellationToken killed)
    {
        await using var output = new StreamWriter(io.Output, Utf8) { AutoFlush = true, NewLine = "\n" };
        using var steps = CancellationTokenSource.CreateLinkedTokenSource(killed);
        var broken = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var script = Steps(io, new Speaker(output), steps.Token, broken);
        if (await Task.WhenAny(script, broken.Task) == script) return await script;
        steps.Cancel();   // the signal ended it: what the script waited on goes
        try { await script; } catch (OperationCanceledException) { }
        return await broken.Task;
    }

    /// <summary>The output, one line at a time: the signal's `break` comes from another thread and waits for the line in hand.</summary>
    sealed class Speaker(StreamWriter output)
    {
        readonly SemaphoreSlim one = new(1, 1);

        public async Task Say(string? line, CancellationToken ct)
        {
            await one.WaitAsync(ct);
            try { await output.WriteLineAsync(line); }
            finally { one.Release(); }
        }

        public void SayNow(string line)
        {
            one.Wait();
            try { output.WriteLine(line); }
            catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }   // it ended meanwhile
            finally { one.Release(); }
        }
    }

    static async Task<int> Steps(ProgramIo io, Speaker output, CancellationToken killed, TaskCompletionSource<int> broken)
    {
        await using var error = new StreamWriter(io.Error, Utf8) { AutoFlush = true, NewLine = "\n" };
        using var input = new StreamReader(io.Input, Utf8);
        foreach (var step in io.Arguments[0].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var (verb, rest) = step.IndexOf(' ') is var at and > 0 ? (step[..at], step[(at + 1)..]) : (step, "");
            switch (verb)
            {
                case "print": await output.Say(rest, killed); break;
                case "eprint": await error.WriteLineAsync(rest); break;
                case "readline": await output.Say(await input.ReadLineAsync(killed), killed); break;
                case "echo": while (await input.ReadLineAsync(killed) is { } line) await output.Say(line, killed); break;
                case "env": await output.Say(io.Environment.TryGetValue(rest, out var value) ? value : "<absent>", killed); break;
                case "cwd": await output.Say(io.WorkingFolder.Text, killed); break;
                case "args": foreach (var argument in io.Arguments.Skip(1)) await output.Say(JsonSerializer.Serialize(argument), killed); break;
                case "bulk": await output.Say(new string('x', int.Parse(rest)), killed); break;
                case "exit": return int.Parse(rest);
                case "hang": await Task.Delay(Timeout.Infinite, killed); break;
                case "spawn": _ = (io.Spawn ?? throw new NotSupportedException("only a real program spawns"))(rest.Replace('|', ';')); break;
                case "churn": for (var spawn = io.Spawn ?? throw new NotSupportedException("only a real program spawns"); !killed.IsCancellationRequested;) await spawn("exit 0").WaitAsync(killed); break;
                case "onbreak":
                    int? code = rest == "ignore" ? null : int.Parse(rest);
                    io.TakeStopSignal(() =>
                    {
                        output.SayNow("break");
                        if (code is { } ending) broken.TrySetResult(ending);
                    });
                    break;
                case "crash": throw new InvalidOperationException("the stub crashes, as asked");
                case "alloc": if (!io.Commit(long.Parse(rest) << 20)) await output.Say("refused", killed); break;
                case "busy": io.Busy(TimeSpan.FromMilliseconds(int.Parse(rest))); break;
                case "hold":
                    var held = new FileStream(rest, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                    await output.Say($"holding {Environment.ProcessId}", killed);
                    await Task.Delay(Timeout.Infinite, killed);
                    GC.KeepAlive(held);
                    break;
                case "nowait": await output.Say(NoWait(), killed); break;
                case "joinconsole": await output.Say(FreeConsole() && AttachConsole(uint.Parse(rest)) ? "joined" : $"error {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}", killed); break;
                default: throw new ArgumentException($"the stub knows no step '{step}'");
            }
        }
        return 0;
    }

    // The input pipe set to PIPE_NOWAIT and back to PIPE_WAIT, as runtimes that make their input non-blocking do.
    static string NoWait()
    {
        var input = GetStdHandle(-10);
        uint noWait = 1, wait = 0;
        if (!SetNamedPipeHandleState(input, ref noWait, IntPtr.Zero, IntPtr.Zero)) return $"error {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}";
        SetNamedPipeHandleState(input, ref wait, IntPtr.Zero, IntPtr.Zero);
        return "ok";
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr GetStdHandle(int which);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FreeConsole();

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AttachConsole(uint pid);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetNamedPipeHandleState(IntPtr pipe, ref uint mode, IntPtr maxCollection, IntPtr timeout);
}
