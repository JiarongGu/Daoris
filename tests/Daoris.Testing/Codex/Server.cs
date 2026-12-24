using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

// Capture and the single-driver tests run the program on a dedicated machine.
public class StandaloneCodexServer : CodexServer
{
    public readonly MemoryFiles Files = new();
    public readonly FakeProcesses Processes;

    public StandaloneCodexServer(CancellationToken deadline) : base(deadline)
    {
        Processes = new(Files) { RequiredEnvironment = new Dictionary<string, string> { ["SystemRoot"] = "required" } };
        Processes.Register("codex", Play);
    }
}

// The provider side of the pipes. The same program runs on the driver's machine and behind the Hal service.
public class CodexServer(CancellationToken deadline) : CodexRows
{
    public readonly TaskCompletionSource Launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Launches;
    public int Resumes;
    public bool MissingRollout { get; set; }
    public FilePath? Rollout { get; set; }
    public bool MissingTurns { get; set; }
    public Action<System.Text.Json.Nodes.JsonNode>? Mismatch { get; set; }
    public string Sandbox = "elevated";
    public JsonElement ThreadSettings { get; private set; }
    public string[] Doors = [];
    public Func<CodexServer, Task>? Turns;
    public bool Silent { get; set; }
    public bool RejectHome { get; set; }
    public Func<ProgramIo, object?>? Profile { get; set; }
    public bool SkipReplay { get; set; }
    public string[] History { get; set; } = [];
    public int? Exit { get; set; }
    public CancellationToken HostQuit { get; set; }
    public string TurnId = turnId;
    readonly TaskCompletionSource failed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    ExceptionDispatchInfo? failure;
    StreamReader input = null!;
    protected ProgramIo io = null!;
    protected CancellationToken ct;

    public void Verify() => failure?.Throw();

    /// <summary>What the program's turn brings about. A program that failed never will, and says why at once.</summary>
    public async Task<T> Brings<T>(Task<T> wait)
    {
        if (await Task.WhenAny(wait, failed.Task) != wait) Verify();
        return await wait;
    }

    public async Task<int> Play(ProgramIo program, CancellationToken killed)
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(killed, deadline);
        ct = bound.Token;
        io = program;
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
            // After the scripted turns the driver closes stdin. During host shutdown HAL can kill the
            // group before the driver drains. Only that final read may end by the host's kill.
            try { Assert.Null(await input.ReadLineAsync(ct)); }
            catch (OperationCanceledException) when (killed.IsCancellationRequested && HostQuit.IsCancellationRequested && !deadline.IsCancellationRequested)
            {
                return 1;
            }
            return 0;
        }
        catch (Exception error)
        {
            failure = ExceptionDispatchInfo.Capture(error);
            failed.TrySetResult();
            return 1;
        }
    }

    async Task Handshake()
    {
        Assert.Equal("initialized", (await Read()).GetProperty("method").GetString());
        var config = await Request("config/read");
        await Send(ReplyLine(config, new { config = new { windows = new { sandbox = Sandbox } }, origins = new { },
            layers = new[] { Layer(new { type = "system", file = "/system/config.toml" }) } }));
        if (await input.ReadLineAsync(ct) is not { } line) return; // A rules refusal closes stdin here.
        var skills = JsonElement.Parse(line);
        // An account that signs in elsewhere has the person's own folder read beside it (note 117). Codex takes that folder for a project nobody trusted.
        if (skills.GetProperty("method").GetString() == "config/read")
        {
            Check("ClientRequest", skills);
            var person = io.Environment["USERPROFILE"];
            Assert.Equal(person, skills.GetProperty("params").GetProperty("cwd").GetString());
            await Send(ReplyLine(skills, new { config = new { }, origins = new { },
                layers = new[] { Layer(new { type = "project", dotCodexFolder = person + "/.codex" }, disabledReason: "not trusted") } }));
            if (await input.ReadLineAsync(ct) is not { } next) return;
            skills = JsonElement.Parse(next);
        }
        Assert.Equal("skills/list", skills.GetProperty("method").GetString());
        Check("ClientRequest", skills);
        await Send(ReplyLine(skills, new { data = Array.Empty<object>() }));
        var start = await Read();
        Check("ClientRequest", start);
        var settings = start.GetProperty("params");
        var cwd = io.WorkingFolder.Text;
        var reply = ThreadResult("user", null, "readOnly", cwd, cwd, Profile?.Invoke(io), [],
            start.GetProperty("method").GetString() == "thread/resume" ? [.. History.Select(id => WireTurn("completed", id: id))] : []);
        // The program runs at the effort it is asked for, and at its own where none is.
        if (settings.TryGetProperty("config", out var asked) && asked.ValueKind == JsonValueKind.Object
            && asked.TryGetProperty("model_reasoning_effort", out var effort))
        {
            var applied = JsonSerializer.SerializeToNode(reply)!;
            applied["reasoningEffort"] = effort.GetString();
            reply = applied;
        }
        if (Profile != null)
        {
            var named = JsonSerializer.SerializeToNode(reply)!;
            named["thread"]!["path"] = Rollout?.Text.Replace('/', '\\');
            reply = named;
        }
        if (start.GetProperty("method").GetString() == "thread/resume")
        {
            Resumes++;
            Assert.Equal(threadId, settings.GetProperty("threadId").GetString());
            Assert.False(settings.TryGetProperty("dynamicTools", out _));
            var again = Offer(settings);
            foreach (var (name, value) in Offer(ThreadSettings)) Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(value, again[name]), name);

            // A thread keeps what it was offered. Its effort is told to it at each opening.
            static System.Text.Json.Nodes.JsonObject Offer(JsonElement told)
            {
                var offer = System.Text.Json.Nodes.JsonObject.Create(told)!.DeepClone().AsObject();
                offer.Remove("dynamicTools");
                if (offer["config"] is System.Text.Json.Nodes.JsonObject config && config.Remove("model_reasoning_effort") && config.Count == 0) offer["config"] = null;
                return offer;
            }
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
            Assert.Equal("thread/start", start.GetProperty("method").GetString());
            ThreadSettings = settings;
            Doors = [.. settings.GetProperty("dynamicTools").EnumerateArray().Select(t => t.GetProperty("name").GetString()!)];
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
        Assert.Equal(method, request.GetProperty("method").GetString());
        Check("ClientRequest", request);
        return request;
    }

    public Task Send(string line) => io.Output.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct).AsTask();

    public Task Usage(string turnId, int inputTokens, int cachedInputTokens, int outputTokens, int? modelContextWindow = null)
    {
        var total = new { inputTokens, cachedInputTokens, outputTokens, reasoningOutputTokens = 0, totalTokens = inputTokens + outputTokens };
        return Send(Event("ThreadTokenUsageUpdatedNotification", new { threadId, turnId, tokenUsage = new { total, last = total, modelContextWindow } }));
    }

    /// <param name="text">The input this turn must bring, or null where the test is about something else.</param>
    public async Task BeginTurn(string? text = "go", Task? beforeReply = null, bool confirm = true)
    {
        var request = await Request("turn/start");
        var p = request.GetProperty("params");
        Assert.Equal(threadId, p.GetProperty("threadId").GetString());
        if (text != null) Assert.Equal(text, p.GetProperty("input")[0].GetProperty("text").GetString());
        if (beforeReply != null) await beforeReply.WaitAsync(ct);
        await Send(ReplyLine(request, new { turn = WireTurn("inProgress", id: TurnId) }));
        if (confirm) await Complete(new { type = "userMessage", id = "user", clientId = p.GetProperty("clientUserMessageId").GetString(), content = Array.Empty<object>() });
    }

    public Task Complete(object item) =>
        Send(Event("ItemCompletedNotification", new { threadId, turnId = TurnId, item, completedAtMs = 2 }));

    public async Task<bool> HandBack(string result)
    {
        await Send(Event("DynamicToolCallParams", new { threadId, turnId = TurnId, callId = "c", tool = "hand_back",
            arguments = new { result } }, 3));
        var reply = await Read();
        Assert.Equal(3, reply.GetProperty("id").GetInt32());
        Check("DynamicToolCallResponse", reply.GetProperty("result"));
        return reply.GetProperty("result").GetProperty("success").GetBoolean();
    }

    /// <summary>A patch as Codex does it under a read-only sandbox: it asks, and applies the change only where the answer accepts it. Returns the answer.</summary>
    public async Task<string> Patch(string id = "p")
    {
        object Item(string status) => new { type = "fileChange", id, status, changes = Array.Empty<object>() };
        await Send(Event("ItemStartedNotification", new { threadId, turnId = TurnId, item = Item("inProgress"), startedAtMs = 1 }));
        await Send(Event("FileChangeRequestApprovalParams", new { threadId, turnId = TurnId, itemId = id, startedAtMs = 1 }, id));
        var reply = await Read();
        Assert.Equal(id, reply.GetProperty("id").GetString());
        Check("FileChangeRequestApprovalResponse", reply.GetProperty("result"));
        var decision = reply.GetProperty("result").GetProperty("decision").GetString()!;
        await Complete(Item(decision == "accept" ? "completed" : "declined"));
        return decision;
    }

    public async Task<JsonElement> Interrupt()
    {
        var stop = await Request("turn/interrupt");
        var target = stop.GetProperty("params");
        Assert.Equal((threadId, TurnId), (target.GetProperty("threadId").GetString(), target.GetProperty("turnId").GetString()));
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
