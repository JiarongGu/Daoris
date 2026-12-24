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
    public MemoryFiles Files => files;

    /// <summary>A stubborn program's time to end passes on the clock given.</summary>
    public Replay(Recording recording, TimeProvider? clock = null) : this(recording, new MemoryFiles(), clock) { }

    Replay(Recording recording, MemoryFiles files, TimeProvider? clock) : this(recording, files, new FakeProcesses(files), clock) { }

    Replay(Recording recording, MemoryFiles files, FakeProcesses processes, TimeProvider? clock) : base(files, processes, new MemoryPaths(), clock ?? processes.Clock)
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
    readonly TaskCompletionSource ending = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource strayed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    ExceptionDispatchInfo? failure;
    public string Tree { get; private set; } = "";

    public Task Launched => launched.Task;
    public Task Ending => ending.Task;
    public Action<ExceptionDispatchInfo>? Failed { get; set; }
    /// <summary>Fails where the driver leaves the tape, and otherwise never ends.</summary>
    public Task Strayed => strayed.Task;
    public List<StartSpec> Starts { get; } = [];
    public List<ActId> Effects { get; } = [];
    /// <summary>What the driver sent where the tape takes <see cref="Recordings.Anything"/>, for the test to judge.</summary>
    public List<JsonElement> Answers { get; } = [];
    public string[] Offered { get; private set; } = [];
    public string? Refusal { get; private set; }
    public string? Transcript { get; init; }
    public Action? CheckingTranscript { get; init; }
    public bool InputClosed { get; init; }
    public bool Stubborn { get; init; }
    public bool Endless { get; init; }
    public Func<ProgramStreams, ProgramStreams?> Attach { get; init; } = streams => streams;
    public Task? HoldStart { get; init; }
    public Func<Line, Task>? Before { get; init; }
    public string Session { get; private set; } = "";

    /// <summary>The launch differs from the first capture's in the tools it leaves out and in asking about every own tool (note 80): those the
    /// capture asked about, those its program listed, and three that publish and were not listed.</summary>
    public static void CheckTools(string[] args)
    {
        static string Option(string[] argv, string flag) => argv[Array.IndexOf(argv, flag) + 1];
        string[] excluded = [.. Recordings.TurnStarters, "SendMessage", "EnterWorktree", "ExitWorktree", "Agent(isolation:worktree)"];
        Assert.Equivalent(excluded, Option(args, "--disallowedTools").Split(','), strict: true);
        var expected = JsonNode.Parse(Option(Recordings.FirstLimit.Arguments, "--settings"))!;
        var actual = JsonNode.Parse(Option(args, "--settings"))!;
        var launched = actual["permissions"]!["ask"]!;
        var asks = launched.Deserialize<string[]>()!;
        var listed = JsonNode.Parse(Recordings.Inventory.Wire)!["tools"].Deserialize<string[]>()!.Where(tool => !tool.StartsWith("mcp__"));
        Assert.Distinct(asks);
        Assert.Empty(expected["permissions"]!["ask"].Deserialize<string[]>()!.Concat(listed).Except(excluded)
            .Concat(["Artifact", "SendUserFile", "ClaudeDesign"]).Except(asks));
        Assert.Empty(asks.Intersect(excluded));
        Assert.All(asks, tool => Assert.NotNull(Codec.Classify(tool)));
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
        IReadOnlyDictionary<string, string> env, ProgramGrace grace, CancellationToken ct)
    {
        await files.CreateFolderAsync(FilePath.Parse(folder));
        var result = await base.StartAsync(program, args, folder, env, grace, ct);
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
        return base.EndedAsync(name, ct);
    }

    public override Task EndAsync(string name, CancellationToken ct)
    {
        Assert.Equal(Tree, name);
        ending.TrySetResult();
        return Endless ? new TaskCompletionSource().Task.WaitAsync(ct) : base.EndAsync(name, ct);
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
            using var input = new StreamReader(io.Input, new UTF8Encoding(false, true), false, leaveOpen: true);
            var effects = recording.Effects.ToLookup(e => e.After, e => e.Act);
            foreach (var (index, line) in recording.Lines.Index())
            {
                if (Before != null) await Before(line).WaitAsync(ct);
                switch (line.Side)
                {
                    case Side.In when line == Recordings.Anything:
                        Answers.Add(JsonElement.Parse(Assert.IsType<string>(await input.ReadLineAsync(ct))));
                        break;
                    case Side.In:
                        Check(line, await Next(input, io, line, ct));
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
            Assert.Null(await Next(input, io, null, ct));
            if (Stubborn) await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        catch (OperationCanceledException) when (killed.IsCancellationRequested) { return 9; }
        catch (Exception e)
        {
            failure = ExceptionDispatchInfo.Capture(e);
            Failed?.Invoke(failure);
            launched.TrySetException(e);
            strayed.TrySetException(e);
            return 1;
        }
    }

    const string Settings = "\"get_settings\"";

    /// <summary>The next line the driver sent. A tape without its question about settings answers it with an error, as an older program does.</summary>
    static async Task<string?> Next(StreamReader input, ProgramIo io, Line? expected, CancellationToken ct)
    {
        while (await input.ReadLineAsync(ct) is { } sent)
        {
            if (!sent.Contains(Settings) || expected?.Wire.Contains(Settings) == true) return sent;
            var id = JsonElement.Parse(sent).GetProperty("request_id").GetString();
            await io.Output.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                { type = "control_response", response = new { subtype = "error", request_id = id, error = "unknown request" } }) + "\n"), ct);
        }
        return null;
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
                if (next[0] != '\n') continue;
                if (!extra.ToString().Contains(Settings)) break;
                extra.Clear();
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
