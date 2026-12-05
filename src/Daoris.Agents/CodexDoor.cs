using System.Text.Json.Nodes;
using Daoris.Kernel;
using static Daoris.Agents.Json;

namespace Daoris.Agents;

/// <summary>Codex driven natively over its CLI's `app-server` (D404): JSON-RPC lines over the process, as the usage read already speaks it. It opens or resumes a thread in the sandbox and with the
/// approvals the run's mode means (<see cref="CodexShapes.Policy"/>), serves the run's tools as the thread's `dynamicTools` (a call is the server request `item/tool/call`, answered through
/// <see cref="ServedTools"/>; no endpoint is opened), hands each approval to the gate as ACP's `session/request_permission` is, and reads a turn's text, tokens, windows and end from typed frames.
/// A turn ends by `turn/completed`; a limit, a sign-out or an overload is the error it ends with, never words. What the process starts, reaps and fails with is the base's.</summary>
internal sealed class CodexDoor(DoorStart start) : ProcessDoor(start)
{
    /// <summary>How long a stop waits for the server to say the turn is interrupted before the process is ended anyway.</summary>
    static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(5);

    DoorStart s => Start;

    // Under `turn`: the message so far (cut where a call begins), and the baseline the thread's running token total is read from for this turn.
    readonly System.Text.StringBuilder said = new();
    Tokens before = new(0, 0, 0), seen = new(0, 0, 0);
    bool baselined;
    // The thread, the turn running, the model the thread answered with, the last windows snapshot and what was last handed on of them and the context.
    string conversation = start.Resume ?? "";
    volatile string? turnOf;
    string? model;
    volatile JsonNode? limits;
    IReadOnlyList<WindowUse>? windows;
    (long, long)? context;

    public override async Task<string> OpenAsync(string prompt, CancellationToken ct)
    {
        if (Launch(Incoming) is { } unstarted)
        {
            s.Core.Fail(s.Fatal(unstarted.Message));
            return conversation;
        }
        _ = Task.Run(Exited);
        var policy = CodexShapes.PolicyOf(s.Mode);
        try
        {
            await Request("initialize", new JsonObject
            {
                ["clientInfo"] = new JsonObject { ["name"] = "daoris", ["title"] = "Daoris", ["version"] = "0" },
                ["capabilities"] = new JsonObject { ["experimentalApi"] = true },
            }, ct);
            Send(new JsonObject { ["method"] = "initialized" });
            if (served.Any && s.Resume is null) s.Core.Report(new ServerGiven(s.Core.Now, ServedTools.Name, false));   // a resumed thread keeps the tools it was started with: none is given again
            var opened = await Request(s.Resume is null ? "thread/start" : "thread/resume", Thread(policy), ct);
            conversation = Str(opened?["thread"]?["id"]) ?? throw new PeerError("the thread was given no id");
            model = Str(opened?["model"]);
        }
        catch (Exception e) when (e is PeerError or IOException)
        {
            await Failed(await ReadAsync(e));
            return conversation;
        }
        Mode = s.Ran?.Invoke(policy.Id) ?? new ModeRan(policy.Id, Asking.Own, false);
        s.Core.BeginTurn();
        Turn(prompt);
        return conversation;
    }

    public override void Say(string words) => Turn(words);

    /// <summary>The thread's place, sandbox and approvals; a new thread also gets the run's tools (a resume has no field for them: the thread keeps those it was started with).</summary>
    JsonObject Thread(CodexShapes.Policy policy)
    {
        var p = new JsonObject { ["cwd"] = s.WorkingDirectory, ["sandbox"] = policy.Sandbox, ["approvalPolicy"] = policy.Approval, ["approvalsReviewer"] = policy.Reviewer };
        if (s.Model is { } asked) p["model"] = asked;
        if (s.Resume is not null) p["threadId"] = s.Resume;
        else if (served.Any) p["dynamicTools"] = new JsonArray([.. served.Listed().Select(t => { var spec = t!.DeepClone(); spec["type"] = "function"; return spec; })]);
        return p;
    }

    void Turn(string words)
    {
        int id;
        lock (turn)
        {
            id = ++turnId;
            settled = baselined = false;
            said.Clear();
        }
        _ = Task.Run(async () =>
        {
            var p = new JsonObject { ["threadId"] = conversation, ["input"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = words }) };
            if (s.Effort is { } effort) p["effort"] = effort;
            try
            {
                var started = Str((await Request("turn/start", p, CancellationToken.None))?["turn"]?["id"]);
                lock (turn) if (id == turnId && !settled) turnOf = started;   // a turn that ended before its reply was read leaves no id for a stop
            }
            catch (Exception e)
            {
                if (Settle(id)) await Failed(e is PeerError or IOException ? await ReadAsync(e) : s.Fatal(e.GetType().Name + ": " + e.Message));   // whatever the send met ends the turn, so none hangs
            }
        });
    }

    // The process ending under a turn that has no reply pending (its end is a notification) is that turn's failure, read from what it wrote to its error stream.
    async Task Exited()
    {
        try { await peer!.Ended; }
        catch (Exception) { }
        int id;
        lock (turn) id = turnId;
        if (id > 0 && Settle(id)) await Failed(await ReadAsync(new PeerError("the agent ended", fromExit: true)));
    }

    public override async Task InterruptAsync()
    {
        if (peer is null || turnOf is not { } running) return;   // an agent that never started, or between turns, has nothing to interrupt
        using var grace = new CancellationTokenSource(StopGrace);
        try { await Request("turn/interrupt", new JsonObject { ["threadId"] = conversation, ["turnId"] = running }, grace.Token); }
        catch (Exception e) when (e is PeerError or IOException or OperationCanceledException) { }
    }

    Task<JsonNode?> Request(string method, JsonObject parameters, CancellationToken ct) => peer!.RequestAsync(method, parameters, ct);

    void Send(JsonObject message) => peer!.Send(message);

    void Incoming(string method, JsonObject message)
    {
        var p = message["params"] as JsonObject;
        if (message["id"] is { } id)   // a server request
        {
            if (CodexShapes.IsApproval(method)) _ = Task.Run(() => Answer(id.DeepClone(), method, p ?? []));
            else if (method == "item/tool/call") _ = Task.Run(() => Serve(id.DeepClone(), p));
            else Send(new JsonObject { ["id"] = id.DeepClone(), ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "not supported" } });
            return;
        }
        if (method == "account/rateLimits/updated") { Limits(p?["rateLimits"]); return; }
        if (Str(p?["threadId"]) != conversation) return;   // another thread's (a helper's) frames are traced nowhere here: a helper is the session
        switch (method)
        {
            case "item/agentMessage/delta" when Str(p?["delta"]) is { } text:
                lock (turn) said.Append(text);
                s.Core.Said(text);
                break;
            case "item/started" or "item/completed":
                Item(p?["item"] as JsonObject, method == "item/started");
                break;
            case "thread/tokenUsage/updated":
                Usage(p?["tokenUsage"]);
                break;
            case "turn/started":
                turnOf = Str(p?["turn"]?["id"]);
                break;
            case "turn/completed":
                _ = Task.Run(() => Completed(p?["turn"]));
                break;
        }
    }

    // A call as it moves; where one begins the message so far is cut.
    void Item(JsonObject? item, bool begins)
    {
        if (Str(item?["type"]) is not ("commandExecution" or "fileChange" or "mcpToolCall" or "dynamicToolCall" ) || Str(item?["id"]) is not { } id) return;
        bool cut;
        lock (turn)
        {
            cut = begins && said.Length > 0;
            if (begins) said.Clear();
        }
        if (cut) s.Core.MessageEnded();
        var state = Str(item!["status"]) switch { "inProgress" => CallState.Open, "completed" => CallState.Done, _ => CallState.Failed };
        var server = Str(item!["server"]) ?? (Str(item!["type"]) == "dynamicToolCall" ? ServedTools.Name : null);
        s.Core.Report(new ToolCalled(s.Core.Now, id, server, Str(item!["tool"]), state));
    }

    // The account's windows as a snapshot gives them (kept for the reset of a limit), handed on when they changed.
    void Limits(JsonNode? snapshot)
    {
        limits = snapshot;
        var read = UsageReads.CodexWindows(snapshot, s.Core.Now);
        if (read.Count == 0 || (windows is not null && windows.SequenceEqual(read))) return;
        windows = read;
        s.Core.Report(new Used(s.Core.Now, read), record: true);
    }

    // The context is the last model call's tokens of the window; the thread's running total, less what it held before this turn's first call, is what the turn spent.
    void Usage(JsonNode? usage)
    {
        var total = CodexShapes.TokensOf(usage?["total"]);
        lock (turn)
        {
            if (!baselined)
            {
                var last = CodexShapes.TokensOf(usage?["last"]);
                before = new(total.Input - last.Input, total.Cached - last.Cached, total.Output - last.Output);
                baselined = true;
            }
            seen = total;
        }
        if (Number(usage?["last"]?["totalTokens"]) is { } used && Number(usage?["modelContextWindow"]) is { } size && context != ((long)used, (long)size))
        {
            context = ((long)used, (long)size);
            s.Core.Report(new ContextNow(s.Core.Now, (long)used, (long)size));
        }
    }

    async Task Completed(JsonNode? ended)
    {
        int id;
        lock (turn) id = turnId;
        if (!Settle(id)) return;
        turnOf = null;
        Tokens spent;
        lock (turn) spent = new(seen.Input - before.Input, seen.Cached - before.Cached, seen.Output - before.Output);
        if (baselined) s.Core.Report(new TurnTokens(s.Core.Now, spent, model is null ? new Dictionary<string, Tokens>() : new Dictionary<string, Tokens> { [model] = spent }));
        switch (Str(ended?["status"]))
        {
            case "completed":
                s.Core.Tier(s.Model, s.Model is null ? null : model, model);
                s.Core.TurnEnded();
                break;
            case "failed":
                await Failed(CodexShapes.Failed(ended?["error"], limits, s.Clean(Str(ended?["error"]?["message"]) ?? "the turn failed"), s.Core.Now));
                break;
            default:
                await Failed(s.Fatal("the turn was interrupted"));
                break;
        }
    }

    // The gate's own judge, by the name of the act, as for ACP; the verdict is the decision the method takes.
    async Task Answer(JsonNode id, string method, JsonObject p)
    {
        var verdict = await Ask(CodexShapes.Ask(method, p, conversation));
        try { Send(new JsonObject { ["id"] = id, ["result"] = CodexShapes.Decision(method, verdict, p) }); }
        catch (IOException) { }
    }

    /// <summary>One call of a tool the run serves (`item/tool/call`): `ServedTools` answers it, and its text and success ride the content items the server takes.</summary>
    async Task Serve(JsonNode id, JsonObject? p)
    {
        var outcome = await served.HandleAsync("tools/call", new JsonObject { ["name"] = Str(p?["tool"]), ["arguments"] = p?["arguments"]?.DeepClone() });
        var result = outcome["result"];
        var text = Str(result?["content"]?[0]?["text"]) ?? Str(outcome["error"]?["message"]) ?? "";
        var answer = new JsonObject
        {
            ["contentItems"] = new JsonArray(new JsonObject { ["type"] = "inputText", ["text"] = text }),
            ["success"] = result is not null && result["isError"]?.GetValue<bool>() != true,
        };
        try { Send(new JsonObject { ["id"] = id, ["result"] = answer }); }
        catch (IOException) { }
    }
}
