using System.Diagnostics;
using Daoris.Kernel;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>The owner's seat: the shell, started as the host's child with two anonymous pipes as its standard input and output. A press on those
/// pipes is the owner's because the host opened them to that child and to nobody else (D380). Closing the window leaves the seat empty; the work
/// goes on. The shell is started with a scrubbed environment: only what a window needs, never the host's own variables.</summary>
static class Window
{
    static readonly string[] Needed = ["SystemRoot", "windir", "TEMP", "TMP", "LOCALAPPDATA", "APPDATA", "USERPROFILE", "ProgramData", "ProgramFiles", "PATH", "PATHEXT", "DOTNET_ROOT"];

    public static async Task RunAsync(Home home, ViewService views, Verbs verbs, Actor owner, Action<string> log, CancellationToken ct)
    {
        var standIn = Knobs.Shell(log);
        var path = standIn ?? Path.Combine(AppContext.BaseDirectory, "shell", "Daoris.Shell" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        if (!File.Exists(path))
        {
            log($"window: no shell at {path}; the host serves without a window");
            return;
        }
        var info = new ProcessStartInfo(path) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add("--data");
        info.ArgumentList.Add(home.Sub("shell-data"));
        info.Environment.Clear();
        foreach (var name in Needed)
            if (Environment.GetEnvironmentVariable(name) is { } value) info.Environment[name] = value;
        if (standIn is not null && Environment.GetEnvironmentVariable("DAORIS_STANDIN_PIPE") is { } pipe) info.Environment["DAORIS_STANDIN_PIPE"] = pipe;   // the test's stand-in names its own pipe
        using var shell = Process.Start(info)!;
        try
        {
            await views.ServeSeatAsync(shell.StandardOutput.BaseStream, shell.StandardInput.BaseStream, owner,
                (words, token) => words.Length == 0 ? throw new Refusal("refused: not a press") : verbs.RunAsync(words[0], words[1..], owner, token), ct);
            log("window: closed");
        }
        catch (IOException e) { log($"window: the shell's pipes broke: {e.Message}"); }
        finally { try { if (!shell.HasExited) shell.Kill(true); } catch (InvalidOperationException) { } }
    }
}
