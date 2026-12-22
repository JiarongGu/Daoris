using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Claude.Tests;

sealed class Replay : Captures.Machine
{
    readonly Recording recording;
    readonly MemoryFiles files;

    public Replay(Recording recording) : this(recording, new MemoryFiles()) { }

    Replay(Recording recording, MemoryFiles files) : this(recording, files, new FakeProcesses(files)) { }

    Replay(Recording recording, MemoryFiles files, FakeProcesses processes) : base(files, processes, new MemoryPaths())
    {
        this.recording = recording;
        this.files = files;
        processes.Register("claude", Play);
        processes.RequiredEnvironment = new Dictionary<string, string>
        {
            ["PATH"] = "required", ["SHELL"] = "original", ["CLAUDE_AUTO_BACKGROUND_TASKS"] = "1"
        };
    }

    readonly Dictionary<string, string> ids = [];
    readonly TaskCompletionSource launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
    ExceptionDispatchInfo? failure;
    public string Tree { get; private set; } = "";

    readonly TaskCompletionSource armed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Armed => armed.Task;
    public Task Launched => launched.Task;
    public Task Waiting => waiting.Task;
    public Action<ExceptionDispatchInfo>? Failed { get; set; }
    public List<StartSpec> Starts { get; } = [];
    public List<ActId> Effects { get; } = [];
    public string[] Offered { get; private set; } = [];
    public string? Refusal { get; private set; }
    public string? Transcript { get; init; }
    public Action? CheckingTranscript { get; init; }
    public bool InputClosed { get; init; }
    public bool Stubborn { get; init; }
    public bool IgnoreKill { get; init; }
    public Func<ProgramStreams, ProgramStreams?> Attach { get; init; } = streams => streams;
    public Task? HoldStart { get; init; }
    public Func<Line, Task>? Before { get; init; }
    public List<string> Stops { get; } = [];
    public string Session { get; private set; } = "";

    public static void CheckTools(string[] args)
    {
        static string Option(string[] argv, string flag) => argv[Array.IndexOf(argv, flag) + 1];
        string[] excluded = [.. Recordings.TurnStarters, "SendMessage", "EnterWorktree", "ExitWorktree", "Agent(isolation:worktree)"];
        Assert.Equivalent(excluded, Option(args, "--disallowedTools").Split(','), strict: true);
        var expected = JsonNode.Parse(Option(Recordings.FirstLimit.Arguments, "--settings"))!;
        var actual = JsonNode.Parse(Option(args, "--settings"))!;
        var asks = expected["permissions"]!["ask"]!.AsArray();
        foreach (var tool in new[] { "DesignSync", "PublishPlugin", "PushNotification", "ShareOnboardingGuide",
            "Artifact", "SendUserFile", "ClaudeDesign" }) asks.Add(tool);
        var launched = actual["permissions"]!["ask"]!;
        Assert.Equivalent(asks.Deserialize<string[]>(), launched.Deserialize<string[]>(), strict: true);
        expected["permissions"]!["ask"] = launched.DeepClone();
        Assert.True(JsonNode.DeepEquals(expected, actual));
    }

    static string SessionArgument(IReadOnlyList<string> args)
    {
        for (var i = 0; i + 1 < args.Count; i++)
            if (args[i] is "--session-id" or "--resume") return args[i + 1];
        throw new ArgumentException("missing session argument");
    }

    public void Verify() => failure?.Throw();

    public bool Live()
    {
        Verify();
        return LiveTree;
    }

    public override Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct)
    {
        CheckingTranscript?.Invoke();
        return Task.FromResult(new CallResult<FileEntry>(null, Value: path == Transcript ? new(false, 10, default) : null));
    }

    public override async Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct)
    {
        await files.CreateFolderAsync(FilePath.Parse(folder));
        var result = await base.StartAsync(program, args, folder, env, ct);
        Starts.Add(Start);
        var started = result.Value!;
        Tree = started.Tree;
        if (InputClosed) started.Streams!.Input.Dispose();
        var attached = started with { Streams = Attach(started.Streams!) };
        if (HoldStart != null) await HoldStart.WaitAsync(Patience.Token);
        return result with { Value = attached };
    }

    public override Task<int> EndedAsync(string name, CancellationToken ct)
    {
        Assert.Equal(Tree, name);
        waiting.TrySetResult();
        return base.EndedAsync(name, ct);
    }

    public override Task<CallResult> StopAsync(string name, CancellationToken ct)
    {
        Stops.Add("stop " + name);
        return base.StopAsync(name, ct);
    }

    public override Task<CallResult> KillAsync(string name, CancellationToken ct)
    {
        Stops.Add("kill " + name);
        if (IgnoreKill) return new TaskCompletionSource<CallResult>().Task.WaitAsync(ct);
        return base.KillAsync(name, ct);
    }

    public async Task<int> Play(ProgramIo io, CancellationToken killed)
    {
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(killed, Patience.Token);
        var ct = guard.Token;
        try
        {
            Session = SessionArgument(io.Arguments);
            Assert.True(Guid.TryParseExact(Session, "D", out _));
            ids.Add(SessionArgument(recording.Arguments), Session);
            io.TakeStopSignal(() => Task.CompletedTask);
            armed.TrySetResult();
            using var input = new StreamReader(io.Input, new UTF8Encoding(false, true), false, leaveOpen: true);
            var effects = recording.Effects.ToLookup(e => e.After, e => e.Act);
            foreach (var (index, line) in recording.Lines.Index())
            {
                if (Before != null) await Before(line).WaitAsync(ct);
                switch (line.Side)
                {
                    case Side.In:
                        Check(line, await input.ReadLineAsync(ct));
                        launched.TrySetResult();
                        break;
                    case Side.Out or Side.Error:
                        var stream = line.Side == Side.Out ? io.Output : io.Error;
                        await stream.WriteAsync(line.Bytes ?? Encoding.UTF8.GetBytes(Expand(line.Wire) + "\n"), ct);
                        break;
                    case Side.Exit:
                        await CheckExit(input, line, ct);
                        return int.Parse(line.Wire);
                }
                Effects.AddRange(effects[index + 1]);
            }
            Assert.Null(await input.ReadLineAsync(ct));
            if (Stubborn) await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        catch (OperationCanceledException) when (killed.IsCancellationRequested) { return 9; }
        catch (Exception e)
        {
            failure = ExceptionDispatchInfo.Capture(e);
            Failed?.Invoke(failure);
            launched.TrySetException(e);
            armed.TrySetException(e);
            return 1;
        }
    }

    async Task CheckExit(StreamReader input, Line line, CancellationToken ct)
    {
        using var probe = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var extra = new StringBuilder();
        var next = new char[1];
        try
        {
            while (true)
            {
                var read = input.ReadAsync(next, probe.Token);
                if (!read.IsCompleted) probe.Cancel();
                if (await read == 0) break;
                extra.Append(next[0]);
                if (next[0] == '\n') break;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        Assert.True(extra.Length == 0, $"{recording.Cli} {line.Source}\nexpected exit\nactual {extra}");
    }

    string Expand(string wire) => Regex.Replace(wire, @"\$[\w-]+|\b[\da-fA-F-]{36}\b", match => ids.GetValueOrDefault(match.Value, match.Value));

    void Check(Line line, string? actual)
    {
        JsonElement frame;
        try
        {
            Assert.NotNull(actual);
            frame = JsonElement.Parse(actual);
            if (frame.GetProperty("type").GetString()! is "user" or "control_request")
            {
                var key = frame.GetProperty("type").GetString()! == "user" ? "uuid" : "request_id";
                var id = Guid.ParseExact(frame.GetProperty(key).GetString()!, "D").ToString();
                Assert.DoesNotContain(id, ids.Values);
                ids.Add(JsonElement.Parse(line.Wire).GetProperty(key).GetString()!, id);
            }
            Assert.True(JsonElement.DeepEquals(JsonElement.Parse(Expand(line.Wire)), frame));
        }
        catch (Exception e)
        {
            throw new Xunit.Sdk.XunitException($"{recording.Cli} {line.Source}\nexpected {Expand(line.Wire)}\nactual {actual ?? "EOF"}", e);
        }
        if (frame.GetProperty("type").GetString()! != "control_response" || !frame.GetProperty("response").TryGetProperty("response", out var reply)) return;
        if (reply.TryGetProperty("message", out var why)) Refusal = why.GetString();
        if (!reply.TryGetProperty("mcp_response", out var rpc) || !rpc.TryGetProperty("result", out var result)) return;
        if (result.TryGetProperty("tools", out var tools)) Offered = [.. tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()!)];
        if (result.TryGetProperty("isError", out var error) && error.GetBoolean()) Refusal = result.GetProperty("content")[0].GetProperty("text").GetString()!;
    }
}
