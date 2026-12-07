using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Host.Tests;

/// <summary>A folder under the worktree's ignored `_fixtures/`, never OS temp.</summary>
sealed class Scratch : IDisposable
{
    public string Path { get; }

    public Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx"))) root = System.IO.Path.GetDirectoryName(root)!;
        Path = System.IO.Path.Combine(root, "_fixtures", "host-tests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
    }

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>A scratch repository on `main`, made with the plain git command line (the tests' fixture maker).</summary>
sealed class Repo
{
    public string Folder { get; }

    public Repo(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(Folder);
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "t");
        Git("config", "user.email", "t@example.invalid");
        Git("config", "commit.gpgsign", "false");
        Git("config", "core.autocrlf", "false");
        File.WriteAllText(System.IO.Path.Combine(Folder, "a.txt"), "one\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "base");
    }

    public string Git(params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = Folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(name);
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(Patience.Span)) { process.Kill(true); throw new TimeoutException($"git {string.Join(' ', args)}"); }
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.WaitAsync(Patience.Span).GetAwaiter().GetResult()}");
        return output.WaitAsync(Patience.Span).GetAwaiter().GetResult();
    }
}

/// <summary>What a finished client or refused host said.</summary>
sealed record Ran(int Exit, string Out, string Error);

/// <summary>A home under scratch, the host executable started over it (`daoris-host serve`), and the client mode of the same executable.
/// Disposing ends every host this started, process tree and all.</summary>
sealed class Home : IDisposable
{
    public static readonly string Exe = System.IO.Path.Combine(AppContext.BaseDirectory, "daoris-host" + (OperatingSystem.IsWindows() ? ".exe" : ""));
    public static readonly string StubExe = System.IO.Path.Combine(AppContext.BaseDirectory, "Daoris.Drivers.Stub" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    readonly Scratch scratch = new();
    readonly List<Process> started = [];
    readonly FileSystemWatcher watcher;
    /// <summary>Told at each write the host makes in its home (a fact, a bus message, a log line), the copies' git trees aside.</summary>
    public Signal Wrote { get; } = new();
    public string Folder => scratch.Sub("home");
    string Work => scratch.Sub("work");

    public Home()
    {
        Directory.CreateDirectory(Folder);
        var copies = System.IO.Path.Combine(Folder, "copies", "slots") + System.IO.Path.DirectorySeparatorChar;   // the copies' git trees, which a read of the rows writes too
        watcher = new FileSystemWatcher(Folder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
        FileSystemEventHandler told = (_, e) => { if (!e.FullPath.StartsWith(copies, StringComparison.OrdinalIgnoreCase)) Wrote.Tell(); };
        watcher.Changed += told;
        watcher.Created += told;
        watcher.Deleted += told;
        watcher.Renamed += (sender, e) => told(sender, e);
        watcher.Error += (_, _) => Wrote.Tell();   // events were lost: look again
        watcher.EnableRaisingEvents = true;
        // Claude's adapter is started as the stand-in agent: the toolchain's record names it as that kind's program.
        File.WriteAllText(System.IO.Path.Combine(Folder, "toolchain.json"),
            JsonSerializer.Serialize(new Dictionary<string, object> { ["claude-code"] = new { package = "stub", version = "stub", path = StubExe, cli = StubExe } }));
    }

    public string Registry => scratch.Sub("registry");

    /// <summary>One version of a package in the folder that stands for a registry: a one-file node program that answers `initialize`
    /// (or, with `broken`, writes its reason and exits).</summary>
    public void Publish(string package, string version, bool broken = false)
    {
        var folder = System.IO.Path.Combine(Registry, package.Replace('/', System.IO.Path.DirectorySeparatorChar), version);
        Directory.CreateDirectory(folder);
        File.WriteAllText(System.IO.Path.Combine(folder, "package.json"),
            JsonSerializer.Serialize(new { name = package, version, bin = new Dictionary<string, string> { ["agent"] = "index.js" } }));
        File.WriteAllText(System.IO.Path.Combine(folder, "index.js"), broken
            ? "process.stderr.write('boom: the adapter cannot start\\n'); process.exit(3);"
            : "require('readline').createInterface({ input: process.stdin }).on('line', l => { const m = JSON.parse(l); if (m.method === 'initialize') "
              + "process.stdout.write(JSON.stringify({ jsonrpc: '2.0', id: m.id, result: { protocolVersion: 1, agentCapabilities: {} } }) + '\\n'); });");
    }

    /// <summary>The environment that makes the host install from the folder standing for a registry, not from npm (a test knob).</summary>
    public IDictionary<string, string> FromRegistry => new Dictionary<string, string> { ["DAORIS_HOST_TESTING"] = "1", ["DAORIS_HOST_REGISTRY"] = Registry };

    public string Toolchain => File.ReadAllText(System.IO.Path.Combine(Folder, "toolchain.json"));

    public Repo NewRepo(string name = "r") => new(System.IO.Path.Combine(Work, name));

    Process Launch(IEnumerable<string> args, IDictionary<string, string>? env)
    {
        var info = new ProcessStartInfo(Exe) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = args.FirstOrDefault() == "serve", UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        info.Environment["DAORIS_HOME"] = Folder;
        foreach (var (k, v) in env ?? new Dictionary<string, string>()) info.Environment[k] = v;
        return Process.Start(info)!;
    }

    /// <summary>`daoris-host serve` over this home, once it says it is serving; the tests open the console seat (`--seat console`), which is off unless asked for.</summary>
    public async Task<Server> ServeAsync(IDictionary<string, string>? env = null, bool consoleSeat = true)
    {
        var process = Launch(consoleSeat ? ["serve", "--seat", "console"] : ["serve"], env);
        lock (started) started.Add(process);
        var server = new Server(process);
        seat = server;
        await server.Said.UntilAsync(() => Task.FromResult(server.Output.Contains("serving") || server.Ended), () => "the host never served: " + server.Output + server.Error);
        if (!server.Output.Contains("serving")) throw new InvalidOperationException("the host ended without serving: " + server.Output + server.Error);
        return server;
    }

    /// <summary>A command of the client mode, or a second `serve`, to its end; one that does not end by the tests' hang guard is killed and fails.</summary>
    public async Task<Ran> RunAsync(params string[] args)
    {
        using var process = Launch(args, null);
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var stop = new CancellationTokenSource(Patience.Span);
        try { await process.WaitForExitAsync(stop.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("daoris-host " + string.Join(' ', args) + " did not end"); }
        await Task.WhenAll(output, error).WaitAsync(Patience.Span);   // a grandchild holding a pipe fails the test, never holds it
        return new Ran(process.ExitCode, output.Result, error.Result);
    }

    Server? seat;

    /// <summary>A press typed at the console of the host this home last served: root's.</summary>
    public Task<JsonObject> SeatAsync(params string[] press) => (seat ?? throw new InvalidOperationException("no host is served")).PressAsync(press);

    /// <summary>A press at the seat that must succeed; its words.</summary>
    public async Task<string> OkAsync(params string[] press)
    {
        var reply = await SeatAsync(press);
        return reply["ok"]!.GetValue<bool>() ? reply["text"]!.GetValue<string>() : throw new InvalidOperationException($"the seat refused {string.Join(' ', press)}: {reply["text"]}");
    }

    /// <summary>What `host.log` holds now ("" before it exists); it is read while the host may be writing.</summary>
    public string LogText()
    {
        var path = System.IO.Path.Combine(Folder, "host.log");
        if (!File.Exists(path)) return "";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(stream).ReadToEnd();
    }

    /// <summary>Waits until the log shows what the test wants (a wait that never ends fails with the log).</summary>
    public Task LogUntilAsync(string what, Func<string, bool> done) =>
        Wrote.UntilAsync(() => Task.FromResult(done(LogText())), () => "never saw in host.log: " + what + "; it holds: " + LogText());

    /// <summary>What `host.lock` says of its holder: `{ pid, pipe }`. It is readable while held.</summary>
    public JsonObject Lock()
    {
        using var stream = new FileStream(System.IO.Path.Combine(Folder, "host.lock"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonNode.Parse(new StreamReader(stream).ReadToEnd())!.AsObject();
    }

    /// <summary>One JSON line to a pipe of the host, its one-line answer.</summary>
    public async Task<JsonObject> LineAsync(string pipe, object press)
    {
        await using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var stop = new CancellationTokenSource(Patience.Span);
        await client.ConnectAsync(stop.Token);
        await client.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(press) + "\n"), stop.Token);
        await client.FlushAsync(stop.Token);
        var answer = await new StreamReader(client, Encoding.UTF8).ReadLineAsync(stop.Token);
        return JsonNode.Parse(answer ?? throw new InvalidOperationException("the host closed with no answer"))!.AsObject();
    }

    /// <summary>A press on root's pipe as root's verbs take it: a verb and its arguments, nothing else.</summary>
    public Task<JsonObject> RootPressAsync(string verb, params string[] args) => LineAsync(Lock()["pipe"]!.GetValue<string>(), new { verb, args });

    /// <summary>Waits for a client command's output to satisfy the test, run again at each write the host makes in its home (what it shows changes as the host
    /// writes its facts); a wait that never ends fails with the last output.</summary>
    public async Task<string> UntilAsync(string what, Func<string, bool> done, params string[] args)
    {
        Ran? last = null;
        await Wrote.UntilAsync(async () => { last = await RunAsync(args); return last.Exit == 0 && done(last.Out); }, () => "never saw: " + what + "; the last answer: " + last?.Out + last?.Error);
        return last!.Out;
    }

    public void Dispose()
    {
        lock (started)
            foreach (var p in started)
            {
                try { if (!p.HasExited) { p.Kill(true); p.WaitForExit(10_000); } } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                p.Dispose();
            }
        watcher.Dispose();
        scratch.Dispose();
    }
}

/// <summary>A host this test started: what it has said, and its end.</summary>
sealed class Server
{
    readonly StringBuilder output = new(), error = new();
    public Process Process { get; }

    public Server(Process process)
    {
        Process = process;
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) { ended = true; Said.Tell(); return; }
            lock (output) output.AppendLine(e.Data);
            if (e.Data.StartsWith("{\"ok\":", StringComparison.Ordinal)) { replies.Enqueue(e.Data); arrived.Release(); }   // an answer to a press at the seat
            Said.Tell();
        };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (error) error.AppendLine(e.Data); Said.Tell(); };
        process.Exited += (_, _) => Said.Tell();   // a child it left may hold its output open past its end
        process.EnableRaisingEvents = true;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    readonly SemaphoreSlim typing = new(1, 1), arrived = new(0);
    readonly System.Collections.Concurrent.ConcurrentQueue<string> replies = new();

    /// <summary>One press typed at the host's console, its one-line answer.</summary>
    public async Task<JsonObject> PressAsync(string[] press)
    {
        await typing.WaitAsync();
        try
        {
            await Process.StandardInput.WriteLineAsync(string.Join(' ', press.Select(w => "\"" + w.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"")));   // the command line's words, each quoted
            await Process.StandardInput.FlushAsync();
            if (!await arrived.WaitAsync(Patience.Span)) throw new TimeoutException("the seat never answered: " + Output);
            replies.TryDequeue(out var line);
            return JsonNode.Parse(line!)!.AsObject();
        }
        finally { typing.Release(); }
    }

    public string Output { get { lock (output) return output.ToString(); } }
    public string Error { get { lock (error) return error.ToString(); } }
    /// <summary>Told at each line the host says on either stream, at the end of its output, and at its exit.</summary>
    public Signal Said { get; } = new();
    /// <summary>The process is gone: its output has ended, or it has exited.</summary>
    public bool Ended => ended || Process.HasExited;
    volatile bool ended;
    public int Pid => Process.Id;

    /// <summary>Killed where it stands, as a crash would: nothing released, no word said.</summary>
    public void Crash()
    {
        Process.Kill(true);
        Process.WaitForExit(10_000);
    }
}

/// <summary>Told each time what a test waits on may have changed (a line said, a file written, a change pushed); a wait looks again at each telling, never on a
/// timer alone, and only the hang guard ends one whose telling never comes.</summary>
sealed class Signal
{
    /// <summary>The least time between the end of one look and the start of the next: a busy host tells at every write, and a look may start a client process.</summary>
    static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(100);

    TaskCompletionSource next = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Tell() => Interlocked.Exchange(ref next, new(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();

    /// <summary>Until <paramref name="done"/> holds, looked at first and again at each telling, a <see cref="Gap"/> at least after the last look; a wait the guard
    /// ends fails saying <paramref name="failure"/>. The guard is read at every pass: a host that tells all the time never leaves a telling to wait for.</summary>
    public async Task UntilAsync(Func<Task<bool>> done, Func<string> failure)
    {
        using var guard = new CancellationTokenSource(Patience.Span);
        while (true)
        {
            var told = Volatile.Read(ref next).Task;   // taken before the look, so a telling during it is not missed
            if (await done()) return;
            try
            {
                guard.Token.ThrowIfCancellationRequested();
                await Task.WhenAll(told, Task.Delay(Gap, guard.Token)).WaitAsync(guard.Token);
            }
            catch (OperationCanceledException) { throw new TimeoutException(failure()); }
        }
    }
}
