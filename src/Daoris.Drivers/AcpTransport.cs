using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using static Daoris.Drivers.Json;

namespace Daoris.Drivers;

/// <summary>The protocol transport: JSON-RPC lines over the agent's input and output (the Agent Client Protocol). It opens or resumes a
/// conversation, sets model and effort before the first prompt, and reads a turn's stop reason and last message as the run's facts.
/// A failure is read from an error reply or a process exit; the last message of a turn that ended normally is read only for a limit or
/// a sign-out that begins it.</summary>
internal sealed partial class AcpTransport(TransportStart start) : ProcessTransport(start)
{
    TransportStart s => Start;
    readonly System.Text.StringBuilder lastMessage = new();
    // Under `turn`: the server and tool each MCP call was first named with (Codex names them only when the call opens), the context and the live
    // windows last handed on (an adapter repeats them).
    readonly Dictionary<string, (string Server, string? Tool)> named = [];
    (long, long)? context;
    IReadOnlyList<WindowUse>? windows;
    string? acknowledged;
    // The mode the agent last said it runs in, how many updates have said one, and whether the open succeeded (only then is a mode said, and a change a fact).
    volatile string? mode;
    int modeHeard;
    volatile bool opened;
    volatile bool replaying;

    public override async Task<string> OpenAsync(string prompt, CancellationToken ct)
    {
        // A kind handed its key never starts without one held, and its account is signed out: Gemini would sign in with a key its own sign-in saved on the machine instead
        // (0.72.1 `contentGenerator.ts` createContentGeneratorConfig, `apiKey || GEMINI_API_KEY || loadApiKey()`, the system keychain).
        if (s.Adapter.TakesKey && s.Key?.Invoke() is null)
        {
            s.Core.Fail(new Failure(EndKind.Access, null, null, "no key is held for this account"));
            return conversation;
        }
        if (!Started(Incoming)) return conversation;
        try
        {
            await Open(ct);
        }
        catch (Exception e) when (e is PeerError or IOException)
        {
            await Failed(await Reading(e));
            return conversation;
        }
        Mode = Ran(mode);   // read before the first prompt goes: an update the turn brings is a later fact, never the mode it opened in
        opened = true;
        s.Core.BeginTurn();
        Turn(prompt);
        return conversation;
    }

    public override void Say(string words) => Turn(words);

    ModeRan? Ran(string? id) => id is null ? null : s.Ran?.Invoke(id) ?? new ModeRan(id, Asking.Own, false);

    /// <summary>Asks whether the agent is signed in: initialize, then the agent's own `auth/status` where it offers one (Claude's adapter takes a
    /// session while signed out, so a session says nothing), else whether it takes a session. Signed out, the agent's own login runs by the method it
    /// offered that bills no use (a terminal command run here, or its `authenticate`; the owner completes it where it says, and what it asks is handed to `asked`), and the question is asked again. True when signed
    /// in, false when still not, null when the agent could not be asked. Nothing reaches the run's core.</summary>
    public override async Task<bool?> SignInAsync(Action<SignInPhase>? phase, Action<SignInAsk>? asked, CancellationToken ct)
    {
        this.asked = asked;
        var authenticating = false;
        try
        {
            if (Launch(Incoming) is { } unstarted) throw new AgentUnstarted(s.Adapter.Id, UnstartedKind.NotStarted, s.Clean(unstarted.Message));
            phase?.Invoke(SignInPhase.Starting);   // inside the guard: whatever the step's listener does, the agent started is ended
            var init = await Request("initialize", SignInHello(), ct);
            if (s.Adapter.TakesKey)
            {
                // Its key, then a session, and no other sign-in in its place (Gemini's would be Google's own login): a refused key signs it out, any other failure is said in its words.
                try { await Authenticate(ct); return await SignedIn(init, ct); }
                catch (PeerError e) when (SignsOut(e)) { return false; }
                catch (PeerError e) when (!e.FromExit) { throw new SignInStopped(s.Adapter.Id, SignInWhy.LoginFailed, s.Clean(e.Message)); }
            }
            if (await SignedIn(init, ct)) return true;
            if (AcpShapes.OwnerMethod(init) is not { } method) throw new SignInStopped(s.Adapter.Id, SignInWhy.NoMethod);
            authenticating = true;
            phase?.Invoke(SignInPhase.Browser);
            if (method.Command is { } login)
            {
                // The agent's own login, which a client runs in a terminal (Claude's): run here in the account's home, its address handed on as it says it. When it ends, whatever
                // it came to, the agent is started again and asked, since what it wrote is read from the home by a start that began after it.
                await RunLoginAsync(login, ct);
                await ReapAsync();
                if (Launch(Incoming) is not null) return null;
                authenticating = false;
                phase?.Invoke(SignInPhase.Checking);
                return await SignedIn(await Request("initialize", SignInHello(), ct), ct);
            }
            try { await Request("authenticate", new JsonObject { ["methodId"] = method.Id }, ct); }
            catch (PeerError e) when (SignsOut(e)) { return false; }
            authenticating = false;
            phase?.Invoke(SignInPhase.Checking);
            return await SignedIn(init, ct);
        }
        catch (Exception e) when (e is PeerError or IOException)
        {
            // Before the login runs the agent could not be asked (unknown); once it runs, why it stopped is said: the login failed in its own words, or the agent ended.
            if (!authenticating) return null;
            throw new SignInStopped(s.Adapter.Id, e is PeerError { FromExit: false } ? SignInWhy.LoginFailed : SignInWhy.Ended, s.Clean(e.Message));
        }
        finally { await ReapAsync(); }
    }

    Action<SignInAsk>? asked;

    // The login program run as the agent is (its account's home and nothing else of the host's); the first https address it writes, on either stream, is the owner's to open.
    async Task RunLoginAsync(Command login, CancellationToken ct)
    {
        HeldProcess held;
        try { held = s.Held.Start(s.Spec() with { Program = login.Program, Arguments = login.Arguments }, s.Owner); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { throw new SignInStopped(s.Adapter.Id, SignInWhy.LoginFailed, "the login program could not start"); }
        await using var disposing = held;
        var given = 0;
        async Task Read(IAsyncEnumerable<string> lines)
        {
            try
            {
                await foreach (var line in lines)
                    if (Address().Match(line) is { Success: true } found && Interlocked.Exchange(ref given, 1) == 0) asked?.Invoke(new SignInAsk(s.Clean(found.Value), null));
            }
            catch (Exception e) when (e is IOException or InvalidDataException) { }
        }
        var reading = Task.WhenAll(Read(held.Lines), Read(held.ErrorLines));
        using (ct.Register(() => _ = held.EndTreeAsync())) await held.Exited.WaitAsync(ct);
        await reading.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None).ContinueWith(_ => { });
    }

    // An address as a terminal prints it, a hyperlink escape round it or not: it ends at a space or at either escape's end.
    [System.Text.RegularExpressions.GeneratedRegex(@"https://[^\s\u0007\u001b]+")]
    private static partial System.Text.RegularExpressions.Regex Address();

    // An agent that cannot say yet ("unknown") is asked again until it does, for at most the status wait; past it the agent could not be asked.
    async Task<bool> SignedIn(JsonNode? init, CancellationToken ct)
    {
        if (!AcpShapes.OffersAuthStatus(init)) return await Takes(ct);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            if (AcpShapes.Authenticated(await Request("auth/status", new JsonObject(), ct)) is { } known) return known;
            if (waited.Elapsed >= s.StatusWait) throw new PeerError("the agent kept answering auth/status with unknown");
            await Task.Delay(100, ct);
        }
    }

    async Task<bool> Takes(CancellationToken ct)
    {
        try { await Request("session/new", Cwd(), ct); return true; }
        catch (PeerError e) when (SignsOut(e)) { return false; }
    }

    /// <summary>The session's place and the one server the agent may call: the caller's tools, served here over this connection (`type: acp`).</summary>
    JsonObject Cwd() => new()
    {
        ["cwd"] = s.WorkingDirectory,
        ["mcpServers"] = served.Any ? new JsonArray(new JsonObject { ["type"] = "acp", ["name"] = ServedTools.Name, ["serverId"] = ServedTools.Name }) : new JsonArray(),
    };

    /// <summary>The `initialize` this client sends: the transport's, and the toolchain's handshake's.</summary>
    internal static JsonObject Hello() => new() { ["protocolVersion"] = 1, ["clientCapabilities"] = new JsonObject { ["sessionFailure"] = true } };

    /// <summary>The `initialize` of a sign-in: the transport's, and the terminal login an adapter needs to offer its own (recorded 2026-12-04: Claude lists none without it; the
    /// method comes with the command to run, `_meta["terminal-auth"]`). A run does not declare it, since it answers no login.</summary>
    internal static JsonObject SignInHello()
    {
        var hello = Hello();
        var capabilities = hello["clientCapabilities"]!.AsObject();
        capabilities["auth"] = new JsonObject { ["terminal"] = true };
        capabilities["_meta"] = new JsonObject { ["terminal-auth"] = true };
        return hello;
    }

    AcpDialect Dialect => s.Adapter.Dialect;

    // A kind handed its key over the protocol gets it here, in `authenticate` alone, before any session: never in its environment, a file or an argument.
    Task Authenticate(CancellationToken ct) => Request("authenticate", Dialect.Authenticate(s.Key?.Invoke()) ?? throw new PeerError("no key is held for this account"), ct);

    // The one reading of the protocol's -32000 (wherever it keeps its code: `authenticate` and `session/new`, a run's opening and a sign-in's): a sign-out. A kind handed its key
    // answers it for whatever its auth or its session's setup threw (Gemini 0.72.1: `acpRpcDispatcher.ts` authenticate, `acpSessionManager.ts` newSession), so there only words
    // that refuse the key sign it out, and any other is a failure in its words.
    bool SignsOut(Exception e) => e is PeerError { Code: AuthRequired } refused && (!s.Adapter.TakesKey || s.Read(refused.Message).Kind == EndKind.Access);

    async Task Open(CancellationToken ct)
    {
        var init = await Request("initialize", Hello(), ct);
        if (s.Adapter.TakesKey) await Authenticate(ct);
        var capabilities = init?["agentCapabilities"];
        var cwd = Cwd();
        foreach (var server in (cwd["mcpServers"] as JsonArray ?? []).Select(g => Str(g?["name"])).OfType<string>()) s.Core.Report(new ServerGiven(s.Core.Now, server, false));
        JsonNode? opened;
        if (s.Resume is null)
        {
            opened = await Request("session/new", cwd, ct);
            conversation = Str(opened?["sessionId"]) ?? throw new PeerError("session/new named no conversation");
        }
        else
        {
            var resume = capabilities?["sessionCapabilities"]?["resume"] is not null;
            var load = capabilities?["loadSession"] is JsonValue flag && flag.TryGetValue<bool>(out var offered) && offered;
            if (!resume && !load) throw new PeerError("the agent can neither resume nor load a conversation");
            cwd["sessionId"] = s.Resume;
            replaying = !resume;
            opened = await Request(resume ? "session/resume" : "session/load", cwd, ct);
            replaying = false;
        }
        mode = AcpShapes.Mode(opened);
        acknowledged = Dialect.OpenedModel(opened);   // where the agent names its model at the open rather than in a config option, that is the model acknowledged
        // Not asked of a refusal: a reader that is not read-only must not start. The mode set is the one the agent runs once it answers, unless an update it sent
        // since says otherwise (Claude's comes before its answer; Codex was not seen to send one).
        if (s.ModeId is { } asked)
        {
            var heard = Volatile.Read(ref modeHeard);
            await Request("session/set_mode", new JsonObject { ["sessionId"] = conversation, ["modeId"] = asked }, ct);
            if (Volatile.Read(ref modeHeard) == heard) mode = asked;
        }
        foreach (var (category, value) in new[] { (AcpShapes.ModelCategory, s.Model), (AcpShapes.EffortCategory, s.Effort) })
        {
            // The ids are the agent's own, named by the options its session offered (Claude: model, effort; Codex: model, reasoning_effort).
            if (value is null || AcpShapes.ConfigId(opened, category) is not { } id) continue;
            try
            {
                var set = await Request("session/set_config_option", new JsonObject { ["sessionId"] = conversation, ["configId"] = id, ["value"] = value }, ct);
                if (category == AcpShapes.ModelCategory) acknowledged = AcpShapes.CurrentValue(set, id);
            }
            catch (PeerError e) when (!e.FromExit) { /* refused: the run goes on, and the tier is asked but not acknowledged */ }
        }
    }

    void Turn(string words)
    {
        BeginTurn(() => lastMessage.Clear(), async id =>
        {
            try
            {
                var result = await Request("session/prompt", new JsonObject
                {
                    ["sessionId"] = conversation,
                    ["prompt"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = words }),
                }, CancellationToken.None);
                if (Settle(id)) await Stopped(Str(result?["stopReason"]) ?? "", result);
                else Spent(result);   // a result after another ending settled the turn: its tokens were spent all the same
            }
            catch (Exception e) when (e is PeerError or IOException)
            {
                if (Settle(id)) await Failed(await Reading(e));
            }
        });
    }

    // A prompt's result that holds usage says what the turn spent, however the turn ended; one that holds none adds nothing.
    void Spent(JsonNode? result)
    {
        if (Dialect.TurnUsage(result) is { } used) s.Core.Report(new TurnTokens(s.Core.Now, used.Turn, used.ByModel));
    }

    // The prompt's result says the turn's tokens, whatever its stop, and the model that ran.
    async Task Stopped(string reason, JsonNode? result)
    {
        string last;
        lock (turn) last = lastMessage.ToString().Trim();
        Spent(result);
        switch (reason)
        {
            case "end_turn":
                if (last.Length > 0 && s.ReadFinal(last) is { } failure) { await Failed(failure); return; }
                s.Core.Tier(s.Model, acknowledged, Dialect.ModelThatRan(result));
                s.Core.TurnEnded();
                return;
            case "cancelled":
                await Failed(s.Fatal("the agent cancelled the turn"));
                return;
            default:
                await Failed(s.Fatal($"the turn stopped with '{reason}'"));
                return;
        }
    }

    // A sign-out where the protocol's code says one (`SignsOut`); anything else is read from the words.
    async Task<Failure> Reading(Exception e) => SignsOut(e) ? new Failure(EndKind.Access, null, null, s.Clean(e.Message)) : await ReadAsync(e);

    async Task<JsonNode?> Request(string method, JsonObject parameters, CancellationToken ct)
    {
        try { return await peer!.RequestAsync(method, parameters, ct); }
        catch (PeerError e) when (method is not ("session/new" or "authenticate"))
        {
            e.Code = null;   // the auth code means a sign-out only where the protocol says so, never mid-turn
            throw;
        }
    }

    void Send(JsonObject message) => peer!.Send(message);

    void Incoming(string method, JsonObject message)
    {
        var p = message["params"] as JsonObject;
        switch (method)
        {
            case "session/update" when (!replaying && p?["update"] is JsonObject update):
                Update(update);
                break;
            case "session/request_permission":
                _ = Task.Run(() => Answer(message["id"]!.DeepClone(), p));
                break;
            case "mcp/message" when message["id"] is { } call:
                _ = Task.Run(() => Serve(call.DeepClone(), p));
                break;
            default:
                if (message["id"] is { } id) Send(new JsonObject { ["id"] = id.DeepClone(), ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "not supported" } });
                break;
        }
    }

    /// <summary>One MCP request of the agent for the tools this run serves (recorded in docs/rebuild/11-actors.md): `ServedTools` answers it, and the outcome rides a successful ACP response.</summary>
    async Task Serve(JsonNode id, JsonObject? p)
    {
        var outcome = Str(p?["serverId"]) == ServedTools.Name ? await served.HandleAsync(Str(p?["method"]), p?["params"]) : new JsonObject { ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "method not found" } };
        try { Send(new JsonObject { ["id"] = id, ["result"] = outcome }); }
        catch (IOException) { }
    }

    void Update(JsonObject update)
    {
        var kind = Str(update["sessionUpdate"]);
        if (AcpShapes.ModeNow(update) is { } running)
        {
            Interlocked.Increment(ref modeHeard);
            var changed = opened && running != mode;   // the one it opened in is the run's; a later change is a fact, so the rail follows it
            mode = running;
            if (changed && Ran(running) is { } now) s.Core.Report(new ModeChanged(s.Core.Now, now));
        }
        string? text = null;
        var broke = false;
        var opener = AcpShapes.Opener(update);   // set where a helper the session started made the update: the helper is the session, so it is traced and nothing more
        RunFact? reported = null;
        Used? live = null;
        lock (turn)
        {
            if (kind is "tool_call" or "tool_call_update")
            {
                if (opener is null) { broke = lastMessage.Length > 0; lastMessage.Clear(); }   // a helper's call ends none of the session's own message
                if (AcpShapes.Call(update) is { } c)
                {
                    if (c.Server is { } server) named[c.Id] = (server, c.Tool);
                    var (by, tool) = named.TryGetValue(c.Id, out var n) ? n : default;
                    reported = new ToolCalled(s.Core.Now, c.Id, by, tool, c.State, opener);
                }
            }
            else if (kind == "agent_message_chunk" && opener is null && Str(update["content"]?["text"]) is { } chunk)   // a helper's words are not the session's, nor its last message
            {
                if (Dialect.Resets(update)) { broke = lastMessage.Length > 0; lastMessage.Clear(); }   // a retry dropped the words before it: they end, and are no part of the last message
                lastMessage.Append(chunk);
                text = chunk;
            }
            else if (AcpShapes.Context(update) is { } now)
            {
                if (context != now) reported = new ContextNow(s.Core.Now, now.Used, now.Size);
                context = now;
                if (AcpShapes.LiveWindows(update, s.Core.Now) is { Count: > 0 } read && (windows is null || !windows.SequenceEqual(read))) live = new Used(s.Core.Now, windows = read, UsageSource.Session);
            }
        }
        if (broke) s.Core.MessageEnded();
        if (text is not null) s.Core.Said(text);
        if (reported is not null) s.Core.Report(reported);
        if (live is not null) s.Core.Report(live, record: true);   // the account's own windows, as the agent reads them on each model call
    }

    async Task Answer(JsonNode id, JsonObject? p)
    {
        var call = p?["toolCall"] as JsonObject;
        var options = (p?["options"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
        if (Dialect.Lowered(call, s.Mode) is { } lowered)   // an agent that names no tool: its ask lowered by its driver, and answered by the run's mode where the mode decides it
        {
            Choose(id, options, await Ask(p, lowered.Ask, lowered.Answer));
            return;
        }
        var tool = Str(call?["_meta"]?["claudeCode"]?["toolName"]) ?? Str(call?["name"]) ?? "";   // a call with no name is judged as one: its title is a label anyone may write
        // A call of a tool this run serves is Daoris's own, governed by its handler: the transport allows it, and the judge never hears it, unless the run is in the ask mode, where
        // the agent asks about it as about any tool (Claude's does, recorded 2026-12-02) and the ask is the judge's (Codex's names none; see `ServedTools.Judged`).
        var (named, isServed) = served.Judged(tool, AcpShapes.Served(call, ServedTools.Name));
        Choose(id, options, await Ask(p, new PermissionAsk(named, call?["rawInput"]?.ToJsonString() ?? "", Str(call?["title"]) ?? "", AcpShapes.Opener(call)),
            isServed && Mode?.Asking != Asking.Asks ? PermissionReply.AllowOnce : null));
    }

    void Choose(JsonNode id, List<JsonObject> options, PermissionReply verdict)
    {
        // An allow-once never chooses an `allow_always` option (it would outlive the ask): where the agent offers only that, the ask is rejected.
        var wanted = verdict.Kind switch
        {
            ReplyKind.Deny => new[] { "reject_once", "reject_always" },
            _ => ["allow_once", "reject_once", "reject_always"],   // the agent offered only an always option: denied
        };
        var option = wanted.Select(kind => options.FirstOrDefault(o => Str(o["kind"]) == kind)).FirstOrDefault(o => o is not null);
        var outcome = option is null ? new JsonObject { ["outcome"] = "cancelled" }
            : new JsonObject { ["outcome"] = "selected", ["optionId"] = Str(option["optionId"]) };
        try { Send(new JsonObject { ["id"] = id, ["result"] = new JsonObject { ["outcome"] = outcome } }); }
        catch (IOException) { }
    }

    public override Task InterruptAsync()
    {
        if (process is null) return Task.CompletedTask;   // an agent that never started has nothing to cancel
        try { Send(new JsonObject { ["method"] = "session/cancel", ["params"] = new JsonObject { ["sessionId"] = conversation } }); }
        catch (IOException) { }
        return Task.CompletedTask;
    }

    /// <summary>The protocol's own code for a session refused until the owner signs in.</summary>
    const long AuthRequired = -32000;
}
