using System.Security.Cryptography;
using System.Text;
using Daoris.Kernel;

namespace Daoris.Copies;

sealed record GitResult(int ExitCode, string Error, bool TimedOut);

/// <summary>The external git, for the acts the library cannot do (network: fetch, push, pull). The real git, no shell, no window,
/// UTF-8, a timeout and a tree kill on each call; one writer per repository (the scheduler's key).</summary>
sealed class GitRunner
{
    const string Holder = "copies";

    static readonly string[] Locating =
    [
        "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_COMMON_DIR",
        "GIT_PREFIX", "GIT_NAMESPACE", "GIT_CEILING_DIRECTORIES", "GIT_DISCOVERY_ACROSS_FILESYSTEM", "GIT_CONFIG", "GIT_CONFIG_COUNT",
    ];

    readonly HeldProcesses processes;
    readonly Scheduler scheduler;
    readonly TimeSpan timeout;
    readonly IReadOnlyDictionary<string, string?> inherited;
    readonly (string File, IReadOnlyDictionary<string, string> Env) git;

    public GitRunner(HeldProcesses processes, Scheduler scheduler, TimeSpan timeout, IReadOnlyDictionary<string, string?>? inherited = null)
    {
        this.processes = processes;
        this.scheduler = scheduler;
        this.timeout = timeout;
        this.inherited = inherited ?? EnvironmentVariables();
        git = Locate(this.inherited.GetValueOrDefault("PATH"));
    }

    public async Task<GitResult> RunAsync(string folder, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        await using var writer = await scheduler.TakeAsync(AdmissionRequest.Key(WriterKind(folder), Holder), ct);

        List<string> line = ["-c", "core.longpaths=true"];
        line.AddRange(arguments);
        var spec = new ProcessSpec(git.File, line, folder, Environment(), true, null);

        await using var process = processes.Start(spec, Holder);
        _ = Drain(process.Lines);
        var error = Collect(process.ErrorLines);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bound.CancelAfter(timeout);
        try
        {
            var code = await process.Exited.WaitAsync(bound.Token);
            return new GitResult(code, await error, false);
        }
        catch (OperationCanceledException)
        {
            await process.EndTreeAsync();
            ct.ThrowIfCancellationRequested();
            return new GitResult(-1, await error, true);
        }
    }

    /// <summary>The environment git runs in: the inherited one without any variable that locates a repository, long paths on, and
    /// the launcher's own settings where the launcher was bypassed.</summary>
    internal IReadOnlyDictionary<string, string?> Environment()
    {
        var env = new Dictionary<string, string?>(inherited, StringComparer.OrdinalIgnoreCase);
        foreach (var name in Locating) env.Remove(name);
        foreach (var (key, value) in git.Env) env[key] = value;
        env["GIT_TERMINAL_PROMPT"] = "0";
        return env;
    }

    /// <summary>The real git. Git for Windows' `cmd\git.exe` only starts `mingw64\bin\git.exe`; it is bypassed when both exist beside
    /// `usr\bin\sh.exe`, with the settings the launcher would have made. Anything else runs as found.</summary>
    static (string File, IReadOnlyDictionary<string, string> Env) Locate(string? path)
    {
        var name = OperatingSystem.IsWindows() ? "git.exe" : "git";
        var found = (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => Path.Combine(folder.Trim('"'), name)).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("git is not on PATH", name);
        var launcher = Path.GetDirectoryName(found)!;
        var root = Path.GetDirectoryName(launcher)!;
        var real = Path.Combine(root, "mingw64", "bin", name);
        var sh = Path.Combine(root, "usr", "bin", "sh.exe");
        if (!OperatingSystem.IsWindows() || !string.Equals(Path.GetFileName(launcher), "cmd", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(real) || !File.Exists(sh)) return (found, new Dictionary<string, string>());
        var tools = $"{Path.Combine(root, "mingw64", "bin")}{Path.PathSeparator}{Path.Combine(root, "usr", "bin")}";
        return (real, new Dictionary<string, string> { ["PATH"] = $"{tools}{Path.PathSeparator}{path}", ["MSYSTEM"] = "MINGW64" });
    }

    static IReadOnlyDictionary<string, string?> EnvironmentVariables() =>
        System.Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string?)e.Value, StringComparer.OrdinalIgnoreCase);

    static string WriterKind(string folder)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder).ToLowerInvariant())))[..12];
        return $"git/{key}";
    }

    /// <summary>Reads a stream to its end and keeps nothing: standard output is drained so a full pipe never stalls git.</summary>
    static async Task Drain(IAsyncEnumerable<string> lines)
    {
        try { await foreach (var _ in lines) { } }
        catch (Exception e) when (e is ObjectDisposedException or IOException or InvalidOperationException) { }
    }

    static async Task<string> Collect(IAsyncEnumerable<string> lines)
    {
        var text = new StringBuilder();
        try { await foreach (var line in lines) text.AppendLine(line); }
        catch (Exception e) when (e is ObjectDisposedException or IOException or InvalidOperationException) { }
        return text.ToString();
    }
}
