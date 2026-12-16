using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Codex.Tests;

// The provider side of the pipes. The same program runs on the driver's machine and behind the Hal service.
sealed partial class Server : Rows
{
    public static IDriver Driver(TimeProvider clock) => new CodexDriver([new("requested", 200_000)], clock);
    public readonly MemoryFiles Files = new();
    public readonly FakeProcesses Processes;
    public readonly Captures.Machine Machine;
    public readonly TaskCompletionSource Launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Launches;
    public int Resumes;
    public bool MissingRollout { get; set; }
    public FilePath? Rollout { get; set; }
    public bool MissingTurns { get; set; }
    public Action<System.Text.Json.Nodes.JsonNode>? Mismatch { get; set; }
    public bool LoseExit { get; set; }
    public string Sandbox = "elevated";
    public JsonElement ThreadSettings { get; private set; }
    public string[] Doors = [];
    public readonly List<ActId> Effects = [];
    public Func<Server, Task>? Turns;
    public bool Silent { get; set; }
    public bool RejectHome { get; set; }
    public Func<ProgramIo, object?>? Profile { get; set; }
    public bool SkipReplay { get; set; }
    public string[] History { get; set; } = [];
    public Func<CancellationToken, Task>? Reading { get; set; }
    public Action<CancellationToken>? Preparing { get; set; }
    public int? Exit { get; set; }
    public string TurnId = turnId;
    ExceptionDispatchInfo? failure;
    StreamReader input = null!;
    ProgramIo io = null!;
    CancellationToken ct;

    public Server()
    {
        Processes = new(Files) { RequiredEnvironment = new Dictionary<string, string> { ["SystemRoot"] = "required" } };
        Processes.Register("codex", Play);
        Machine = new StandIn(this, Files, Processes);
    }

    sealed class StandIn(Server server, MemoryFiles files, FakeProcesses processes) : Captures.Machine(files, processes)
    {
        public override Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) =>
            path == "/alias" ? Task.FromResult(new CallResult<FileEntry>(null, Value: new(true, 0, default, "/cast")))
                : base.StatAsync(path, ct);

        public override Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct)
        {
            server.Preparing?.Invoke(ct);
            return base.EnvironmentAsync(ct);
        }

        public override async Task<int> EndedAsync(string name, CancellationToken ct)
        {
            // Lose the receipt only after Play has checked EOF. Cancelling earlier races its read with Kill.
            var exit = await base.EndedAsync(name, ct);
            return server.LoseExit ? throw new OperationCanceledException() : exit;
        }

        public override async Task<IReadOnlyList<byte[]>> ReadFilesAsync(string folder, string suffix, CancellationToken ct)
        {
            if (server.Reading is { } reading) await reading(ct).WaitAsync(Patience.Token);
            return await base.ReadFilesAsync(folder, suffix, ct);
        }

        public override async Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
            IReadOnlyDictionary<string, string> env, CancellationToken ct)
        {
            await files.CreateFolderAsync(FilePath.Parse(folder));
            return await base.StartAsync(program, args, folder, env, ct);
        }
    }

    public void Verify() => failure?.Throw();

    public async Task<int> Play(ProgramIo program, CancellationToken killed)
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(killed, Patience.Token);
        ct = bound.Token;
        io = program;
        io.TakeStopSignal(() => { }); // Observe EOF on stdin even when stop arrives first.
        Interlocked.Increment(ref Launches);
        using var reader = input = new StreamReader(io.Input, leaveOpen: true);
        try
        {
            var init = await Request("initialize");
            Launched.TrySetResult();
            if (!Silent)
            {
                await Send(ReplyLine(init, new { codexHome = RejectHome ? "/other" : Profile == null ? "/cast" : io.Environment["CODEX_HOME"], platformFamily = "windows",
                    platformOs = "windows", userAgent = "codex" }));
                if (!RejectHome) await Handshake();
            }
            if (Exit is { } code) return code;
            Assert.Null(await input.ReadLineAsync(ct));
            return 0;
        }
        catch (Exception error)
        {
            failure = ExceptionDispatchInfo.Capture(error);
            return 1;
        }
    }

    async Task Handshake()
    {
        Assert.Equal("initialized", (await Read()).Name("method"));
        var config = await Request("config/read");
        await Send(ReplyLine(config, new { config = new { windows = new { sandbox = Sandbox } }, origins = new { },
            layers = new[] { Layer(new { type = "system", file = "/system/config.toml" }) } }));
        if (await input.ReadLineAsync(ct) is not { } line) return; // A rules refusal closes stdin here.
        var start = JsonElement.Parse(line);
        Check("ClientRequest", start);
        var settings = start.Field("params");
        var cwd = io.WorkingFolder.Text;
        var reply = ThreadResult("user", null, "readOnly", cwd, cwd, Profile?.Invoke(io), [],
            start.Name("method") == "thread/resume" ? [.. History.Select(id => WireTurn("completed", id: id))] : []);
        if (Rollout is { } rollout)
        {
            var named = JsonSerializer.SerializeToNode(reply)!;
            named["thread"]!["path"] = rollout.Text.Replace('/', '\\');
            reply = named;
        }
        if (start.Name("method") == "thread/resume")
        {
            Resumes++;
            Assert.Equal(threadId, settings.Name("threadId"));
            Assert.False(settings.TryGetProperty("dynamicTools", out _));
            foreach (var field in ThreadSettings.EnumerateObject().Where(f => f.Name != "dynamicTools"))
                Assert.True(JsonElement.DeepEquals(field.Value, settings.GetProperty(field.Name)), field.Name);
            if (Exit != null) return;
            if (MissingRollout)
            {
                await Send(JsonSerializer.Serialize(new { id = start.GetProperty("id"), error = new { code = -1, message = "no rollout" } }));
                return;
            }
            if (MissingTurns)
            {
                var frame = System.Text.Json.Nodes.JsonNode.Parse(ReplyLine(start, reply))!;
                frame["result"]!["thread"]!.AsObject().Remove("turns");
                await Send(frame.ToJsonString());
                return;
            }
            if (Mismatch != null)
            {
                var changed = JsonSerializer.SerializeToNode(reply)!;
                Mismatch(changed);
                await Send(ReplyLine(start, changed));
                return;
            }
            if (!SkipReplay) await Usage("previous", 50, 20, 12);
        }
        else
        {
            Assert.Equal("thread/start", start.Name("method"));
            ThreadSettings = settings;
            Doors = [.. settings.GetProperty("dynamicTools").EnumerateArray().Select(t => t.Name("name"))];
        }
        await Send(ReplyLine(start, reply));
        await Send(ReplyLine(await Request("mcpServerStatus/list"), new { data = Array.Empty<object>() }));
        await Send(ReplyLine(await Request("account/rateLimits/read"), new { rateLimits = new { } }));
        if (Turns != null) await Turns(this);
    }

    public async Task<JsonElement> Read() => JsonElement.Parse(Assert.IsType<string>(await input.ReadLineAsync(ct)));

    public async Task<JsonElement> Request(string method)
    {
        var request = await Read();
        Assert.Equal(method, request.Name("method"));
        Check("ClientRequest", request);
        return request;
    }

    public Task Send(string line) => io.Output.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct).AsTask();

    public Task Usage(string turnId, int inputTokens, int cachedInputTokens, int outputTokens, int? modelContextWindow = null)
    {
        var total = new { inputTokens, cachedInputTokens, outputTokens, reasoningOutputTokens = 0, totalTokens = inputTokens + outputTokens };
        return Send(Event("ThreadTokenUsageUpdatedNotification", new { threadId, turnId, tokenUsage = new { total, last = total, modelContextWindow } }));
    }

    public async Task BeginTurn(string text = "go", Task? beforeReply = null, bool confirm = true)
    {
        var request = await Request("turn/start");
        var p = request.Field("params");
        Assert.Equal((threadId, text), (p.Name("threadId"), p.Field("input")[0].Text("text")));
        if (beforeReply != null) await beforeReply.WaitAsync(ct);
        await Send(ReplyLine(request, new { turn = WireTurn("inProgress", id: TurnId) }));
        if (confirm) await Complete(new { type = "userMessage", id = "user", clientId = p.Name("clientUserMessageId"), content = Array.Empty<object>() });
    }

    public Task Complete(object item) =>
        Send(Event("ItemCompletedNotification", new { threadId, turnId = TurnId, item, completedAtMs = 2 }));

    public async Task<bool> HandBack(string result)
    {
        await Send(Event("DynamicToolCallParams", new { threadId, turnId = TurnId, callId = "c", tool = Session.HandBack,
            arguments = new { result } }, 3));
        var reply = await Read();
        Assert.Equal(3, reply.GetProperty("id").GetInt32());
        Check("DynamicToolCallResponse", reply.GetProperty("result"));
        return reply.Field("result").Flag("success");
    }

    public async Task<JsonElement> Interrupt()
    {
        var stop = await Request("turn/interrupt");
        Assert.Equal((threadId, TurnId), (stop.Field("params").Name("threadId"), stop.Field("params").Name("turnId")));
        return stop.GetProperty("id");
    }

    public Task Finish(string status = "completed") =>
        Send(Event("TurnCompletedNotification", new { threadId, turn = WireTurn(status, id: TurnId) }));

    public async Task Limit(DateTimeOffset reset)
    {
        var primary = new { usedPercent = 100, resetsAt = reset.ToUnixTimeSeconds() };
        await Send(Event("AccountRateLimitsUpdatedNotification", new { rateLimits = new { primary } }));
        await Send(Event("TurnCompletedNotification", new { threadId, turn = WireTurn("failed", Failure("usageLimitExceeded"), TurnId) }));
    }
}
