using System.Text.Json.Nodes;
using Daoris.Kernel;
using static Daoris.Drivers.Json;

namespace Daoris.Drivers;

/// <summary>Codex driven natively over its CLI's `app-server` (D406): JSON-RPC lines over the process, as the usage read already speaks it. It opens or resumes a thread in the sandbox and with the
/// approvals the run's mode means (<see cref="CodexShapes.Policy"/>) and reports the ones the thread says it opened with (a wider one stops the start), serves the run's tools as the thread's `dynamicTools` (a call is the server request `item/tool/call`, answered through
/// <see cref="ServedTools"/>; no endpoint is opened), hands each approval to the gate as ACP's `session/request_permission` is, and reads a turn's text, tokens, windows and end from typed frames.
/// A turn ends by `turn/completed`; a limit, a sign-out or an overload is the error it ends with, never words. What the process starts, reaps and fails with is the base's.</summary>
internal sealed class CodexTransport(TransportStart start) : ProcessTransport(start)
{
    /// <summary>How long a stop waits for the server to say the turn is interrupted before the process is ended anyway.</summary>
    static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(5);

    TransportStart s => Start;

    // Under `turn`: the message so far (cut where a call begins), and the baseline the thread's running token total is read from for this turn.
    readonly System.Text.StringBuilder said = new();
    Tokens before = new(0, 0, 0), seen = new(0, 0, 0);
    bool baselined;
    // The thread, the turn running, the model the thread answered with, the last windows snapshot and what was last handed on of them and the context.
    volatile string? turnOf;
    string? model;
    volatile JsonNode? limits;
    IReadOnlyList<WindowUse>? windows;
    bool spendCapped;
    (long, long)? context;

    public override async Task<string> OpenAsync(string prompt, CancellationToken ct)
    {
        if (!Started(Incoming)) return conversation;
        _ = Task.Run(Exited);
        var asked = CodexShapes.PolicyOf(s.Mode);
        CodexShapes.Policy ran;
        try
        {
            await Hello(ct);
            if (served.Any && s.Resume is null) s.Core.Report(new ServerGiven(s.Core.Now, ServedTools.Name, false));   // a resumed thread keeps the tools it was started with: none is given again
            var opened = await Request(s.Resume is null ? "thread/start" : "thread/resume", Thread(asked), ct);
            var thread = Str(opened?["thread"]?["id"]) ?? throw new PeerError("the thread was given no id");
            ran = CodexShapes.Opened(opened) ?? throw new PeerError("the thread named no sandbox it opened with");
            if (CodexShapes.Width(asked, ran) > 0)
                throw new PeerError($"the thread opened wider than asked: asked {asked.Id} {asked.Box.ToJsonString()}; it opened with {ran.Id} {ran.Box.ToJsonString()}");
            (conversation, model) = (thread, Str(opened?["model"]));
        }
        catch (Exception e) when (e is PeerError or IOException)
        {
            await Failed(await ReadAsync(e));
            return conversation;
        }
        Mode = new ModeRan(ran.Id, CodexShapes.AskingOf(ran), false);   // what the thread says it opened with, never the mode asked: a narrower one is said so
        s.Core.BeginTurn();
        Turn(prompt);
        Interlocked.Exchange(ref shown, Environment.TickCount64);
        if (ran.Sandbox == "workspace-write" && s.Adapter is CodexAdapter { Preparing: { } preparing }) _ = Task.Run(() => Quiet(preparing));
        return conversation;
    }

    public override void Say(string words) => Turn(words);

    // When the last frame that showed root something came (a message's words, a call moving), and whether a command has started in this session.
    long shown = Environment.TickCount64;
    volatile bool commanded;

    /// <summary>An aid, never a stop: while the first turn of a writable session runs and no command has started, once nothing has been shown for the quiet wait, root is told why (by
    /// <paramref name="key"/>: Codex preparing its sandbox for the account) once.</summary>
    async Task Quiet(string key)
    {
        for (; ; )
        {
            var still = s.QuietWait - TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref shown));
            if (still > TimeSpan.Zero) { await Task.Delay(still); continue; }
            lock (turn) if (commanded || settled || turnId != 1) return;
            s.Core.Report(new Notice(s.Core.Now, key));
            return;
        }
    }

    // The handshake each connection opens with, the experimental API declared as a thread's fields need it.
    async Task Hello(CancellationToken ct)
    {
        await Request("initialize", new JsonObject
        {
            ["clientInfo"] = new JsonObject { ["name"] = "daoris", ["title"] = "Daoris", ["version"] = "0" },
            ["capabilities"] = new JsonObject { ["experimentalApi"] = true },
        }, ct);
        Send(new JsonObject { ["method"] = "initialized" });
    }

    // Each `account/login/completed` the server says, in order; complete once the server has ended.
    readonly System.Threading.Channels.Channel<JsonObject> logins = System.Threading.Channels.Channel.CreateUnbounded<JsonObject>();

    /// <summary>Signs the account in through the app-server's own login, in the account's home (`CODEX_HOME`). The owner asked, so it logs in, though the server may still name an
    /// account whose stored sign-in was revoked; only the machine's own sign-in is read first (`account/read`), and logged in where it names none. The browser login
    /// (`account/login/start {type: chatgpt}`: an address for the owner, which the server completes on its own localhost callback) or, where that cannot start (its port held), the
    /// device code (`chatgptDeviceCode`: an address and a one-time code) is handed to `asked`; this login's `account/login/completed` ends it, and who signed in is the usage read's
    /// that follows. A cancel, the owner's or the time limit's, before the login ended sends `account/login/cancel`; the server is ended on every path. True when signed in, false
    /// when still not, null when the server could not be asked.</summary>
    public override async Task<bool?> SignInAsync(Action<SignInPhase>? phase, Action<SignInAsk>? asked, CancellationToken ct)
    {
        var (logging, login) = (false, (string?)null);
        try
        {
            if (Launch(Incoming) is { } unstarted) throw new AgentUnstarted(s.Adapter.Id, UnstartedKind.NotStarted, s.Clean(unstarted.Message));
            _ = peer!.Ended.ContinueWith(_ => logins.Writer.TryComplete(), TaskScheduler.Default);
            phase?.Invoke(SignInPhase.Starting);
            await Hello(ct);
            if (s.MachineSignIn && await Account(ct)) return true;
            phase?.Invoke(SignInPhase.Browser);
            logging = true;
            var started = await StartLogin(ct);
            login = Str(started?["loginId"]);
            asked?.Invoke(new SignInAsk(s.Clean(Str(started?["authUrl"]) ?? Str(started?["verificationUrl"]) ?? ""), Str(started?["userCode"])));
            await foreach (var done in logins.Reader.ReadAllAsync(ct))
                if (Ends(done, login)) return LoggedIn(done, phase);
            throw new PeerError("the agent ended", fromExit: true);
        }
        catch (OperationCanceledException) when (login is not null)
        {
            while (logins.Reader.TryRead(out var done)) if (Ends(done, login)) return LoggedIn(done, phase);   // the login ended as the cancel came: its end stands
            using var grace = new CancellationTokenSource(StopGrace);
            try { await Request("account/login/cancel", new JsonObject { ["loginId"] = login }, grace.Token); }
            catch (Exception e) when (e is PeerError or IOException or OperationCanceledException) { }
            throw;
        }
        catch (Exception e) when (e is PeerError or IOException)
        {
            // Before the login starts the server could not be asked (unknown); once it starts, why it stopped is said: the login failed in its own words, or the server ended.
            if (!logging) return null;
            throw new SignInStopped(s.Adapter.Id, e is PeerError { FromExit: false } ? SignInWhy.LoginFailed : SignInWhy.Ended, s.Clean(e.Message));
        }
        finally { await ReapAsync(); }
    }

    // A completion is this login's where it names this login, or none.
    static bool Ends(JsonObject done, string? login) => Str(done["loginId"]) is not { } id || id == login;

    // The login's end: signed in where the server says it succeeded, its error otherwise.
    bool LoggedIn(JsonObject done, Action<SignInPhase>? phase)
    {
        if (done["success"] is not JsonValue success || !success.TryGetValue<bool>(out var yes) || !yes)
            throw new SignInStopped(s.Adapter.Id, SignInWhy.LoginFailed, s.Clean(Str(done["error"]) ?? "the login did not complete"));
        phase?.Invoke(SignInPhase.Checking);
        return true;
    }

    // Someone is signed in where `account/read` names an account; `refreshToken: false`, so the read never renews the stored sign-in.
    async Task<bool> Account(CancellationToken ct) => (await Request("account/read", new JsonObject { ["refreshToken"] = false }, ct))?["account"] is JsonObject;

    // The browser login, else the device code. A server with no device-code login is told apart by the Codex binary's words, the only place it is said.
    async Task<JsonNode?> StartLogin(CancellationToken ct)
    {
        try { return await Request("account/login/start", new JsonObject { ["type"] = "chatgpt" }, ct); }
        catch (PeerError browser) when (!browser.FromExit)
        {
            try { return await Request("account/login/start", new JsonObject { ["type"] = "chatgptDeviceCode" }, ct); }
            catch (PeerError device) when (!device.FromExit)
            {
                var off = device.Message.Contains("device code login is not enabled", StringComparison.OrdinalIgnoreCase);
                throw new SignInStopped(s.Adapter.Id, off ? SignInWhy.DeviceCodeOff : SignInWhy.LoginFailed, s.Clean($"{browser.Message}; then {device.Message}"));
            }
        }
    }

    /// <summary>The thread's place, sandbox and approvals, and the rest Codex would take from the account's home or the folder (<see cref="CodexShapes.Stated"/>: the copy's folders untrusted, the
    /// sandbox's fields, git's variables the process was given); a new thread also gets the run's tools (a resume has no field for them: the thread keeps those it was started with).</summary>
    JsonObject Thread(CodexShapes.Policy policy)
    {
        var git = spec?.Environment.Where(e => e.Key.StartsWith("GIT_CONFIG_", StringComparison.OrdinalIgnoreCase) && e.Value is not null).Select(e => KeyValuePair.Create(e.Key, e.Value!)) ?? [];
        var p = new JsonObject
        {
            ["cwd"] = s.WorkingDirectory, ["sandbox"] = policy.Sandbox, ["approvalPolicy"] = policy.Approval, ["approvalsReviewer"] = policy.Reviewer,
            ["config"] = CodexShapes.Stated(policy, LaunchEnvironment.Repositories(s.WorkingDirectory), git),
        };
        if (s.Model is { } asked) p["model"] = asked;
        if (s.Resume is not null) p["threadId"] = s.Resume;
        else if (served.Any) p["dynamicTools"] = new JsonArray([.. served.Listed().Select(t => { var spec = t!.DeepClone(); spec["type"] = "function"; return spec; })]);
        return p;
    }

    void Turn(string words)
    {
        BeginTurn(() => { baselined = false; said.Clear(); }, async id =>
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
        if (method == "account/login/completed") { logins.Writer.TryWrite(p ?? []); return; }
        if (Str(p?["threadId"]) != conversation) return;   // another thread's (a helper's) frames are traced nowhere here: a helper is the session
        switch (method)
        {
            case "item/agentMessage/delta" when Str(p?["delta"]) is { } text:
                Interlocked.Exchange(ref shown, Environment.TickCount64);
                lock (turn) said.Append(text);
                s.Core.Said(text);
                break;
            case "item/started" or "item/completed":
                Interlocked.Exchange(ref shown, Environment.TickCount64);
                if (Str(p?["item"]?["type"]) == "commandExecution") commanded = true;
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
        var capped = UsageReads.CodexSpendCapped(snapshot);
        if (read.Count == 0 || (windows is not null && windows.SequenceEqual(read) && capped == spendCapped)) return;
        (windows, spendCapped) = (read, capped);
        s.Core.Report(new Used(s.Core.Now, read, UsageSource.AppServer, SpendCapped: capped), record: true);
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
        var verdict = await Ask(p, CodexShapes.Ask(method, p, conversation));
        try { Send(new JsonObject { ["id"] = id, ["result"] = CodexShapes.Decision(method, verdict, p) }); }
        catch (IOException) { }
    }

    /// <summary>One call of a tool the run serves (`item/tool/call`): `ServedTools` answers it, and its text and success ride the content items the server takes.</summary>
    async Task Serve(JsonNode id, JsonObject? p)
    {
        var (text, ok) = await served.CallAsync(Str(p?["tool"]), p?["arguments"]);
        var answer = new JsonObject { ["contentItems"] = new JsonArray(new JsonObject { ["type"] = "inputText", ["text"] = text }), ["success"] = ok };
        try { Send(new JsonObject { ["id"] = id, ["result"] = answer }); }
        catch (IOException) { }
    }
}
