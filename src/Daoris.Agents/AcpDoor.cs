using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using static Daoris.Agents.Json;

namespace Daoris.Agents;

/// <summary>The protocol door: JSON-RPC lines over the agent's input and output (the Agent Client Protocol). It opens or resumes a
/// conversation, sets model and effort before the first prompt, and reads a turn's stop reason and last message as the run's facts.
/// A failure is read from an error reply or a process exit; the last message of a turn that ended normally is read only for a limit or
/// a sign-out that begins it.</summary>
internal sealed partial class AcpDoor(DoorStart s) : IDoor
{
    readonly object turn = new();
    readonly System.Text.StringBuilder lastMessage = new();
    readonly HashSet<string> openCalls = [];
    // Under `turn`: the server and tool each MCP call was first named with (Codex names them only when the call opens), the context and the live
    // windows last handed on (an adapter repeats them), and whether the agent has reached Daoris's own server.
    readonly Dictionary<string, (string Server, string? Tool)> named = [];
    (long, long)? context;
    IReadOnlyList<WindowUse>? windows;
    int reached;
    HeldProcess? process;
    LinePeer? peer;
    Stderr? stderr;
    string conversation = s.Resume ?? "";
    string? acknowledged;
    // The mode the agent last said it runs in, how many updates have said one, and whether the open succeeded (only then is a mode said, and a change a fact).
    volatile string? mode;
    int modeHeard;
    volatile bool opened;
    volatile bool replaying;
    // Under `turn`: which turn runs, whether it has been settled, what has been heard of it.
    int turnId, asking;
    bool settled, heard;
    DateTimeOffset lastHeard;

    public async Task<string> OpenAsync(string prompt, CancellationToken ct)
    {
        if (Launch() is { } unstarted)
        {
            s.Core.Fail(s.Fatal(unstarted.Message));
            return conversation;
        }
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

    public void Say(string words) => Turn(words);

    public ModeRan? Mode { get; private set; }

    ModeRan? Ran(string? id) => id is null ? null : s.Ran?.Invoke(id) ?? new ModeRan(id, Asking.Own, false);

    /// <summary>Asks whether the agent is signed in: initialize, then the agent's own `auth/status` where it offers one (Claude's adapter takes a
    /// session while signed out, so a session says nothing), else whether it takes a session. Signed out, the agent's own login runs by the method it
    /// offered that bills no use (a terminal command run here, or its `authenticate`; the owner completes it where it says, and what it asks is handed to `asked`), and the question is asked again. True when signed
    /// in, false when still not, null when the agent could not be asked. Nothing reaches the run's core.</summary>
    public async Task<bool?> SignInAsync(Action<SignInPhase>? phase, Action<SignInAsk>? asked, CancellationToken ct)
    {
        if (Launch() is { } unstarted) throw new AgentUnstarted(s.Adapter.Id, UnstartedKind.NotStarted, s.Clean(unstarted.Message));
        phase?.Invoke(SignInPhase.Starting);
        this.asked = asked;
        var authenticating = false;
        try
        {
            var init = await Request("initialize", SignInHello(), ct);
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
                if (Launch() is not null) return null;
                authenticating = false;
                phase?.Invoke(SignInPhase.Checking);
                return await SignedIn(await Request("initialize", SignInHello(), ct), ct);
            }
            var login2 = Request("authenticate", new JsonObject { ["methodId"] = method.Id }, ct);
            _ = login2.ContinueWith(t => t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);   // read where the process is reaped under it
            try
            {
                if (await Task.WhenAny(login2, unreadable.Task) == unreadable.Task) throw new SignInStopped(s.Adapter.Id, SignInWhy.NoAddress);   // asked to show what cannot be shown: nobody could finish it
                await login2;
            }
            catch (PeerError e) when (e.Code == AuthRequired) { return false; }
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
    readonly TaskCompletionSource unreadable = new(TaskCreationOptions.RunContinuationsAsynchronously);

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

    // The device-code login of an agent that can ask its client to show an address: it says the address and the code to enter there, and waits for the login to finish.
    void Offered(JsonObject? p)
    {
        if (Str(p?["mode"]) != "url" || Str(p?["url"]) is not { } url || !url.StartsWith("https://", StringComparison.Ordinal)) { unreadable.TrySetResult(); return; }
        var message = Str(p?["message"]);
        var code = message is not null && CodeAfter().Match(message) is { Success: true } found ? found.Groups[1].Value : null;
        asked?.Invoke(new SignInAsk(s.Clean(url), code, code is null && !string.IsNullOrWhiteSpace(message) ? s.Clean(message) : null));   // a message that names no code is shown whole, so the owner is never left with an address alone
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"code:\s*(\S+)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex CodeAfter();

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
        catch (PeerError e) when (e.Code == AuthRequired) { return false; }
    }

    Exception? Launch()
    {
        try { process = s.Held.Start(s.Spec(), s.Owner); }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { return e; }
        stderr = new Stderr(process);
        peer = new LinePeer(process, Incoming);
        s.Core.Watch(process);
        return null;
    }

    /// <summary>The session's place and the one server the agent may call: the caller's tools, served here over this connection (`type: acp`).</summary>
    JsonObject Cwd() => new()
    {
        ["cwd"] = s.WorkingDirectory,
        ["mcpServers"] = s.Tools is { Count: > 0 } ? new JsonArray(new JsonObject { ["type"] = "acp", ["name"] = ToolServer, ["serverId"] = ToolServer }) : new JsonArray(),
    };

    const string ToolServer = "daoris";

    /// <summary>The `initialize` this client sends: the door's, and the toolchain's handshake's.</summary>
    internal static JsonObject Hello() => new() { ["protocolVersion"] = 1, ["clientCapabilities"] = new JsonObject { ["sessionFailure"] = true } };

    /// <summary>The `initialize` of a sign-in: the door's, and what the adapters need to offer their own login (recorded 2026-12-04): terminal login (Claude lists none without it; the
    /// method comes with the command to run, `_meta["terminal-auth"]`) and showing an address (Codex's device-code login). A run declares neither, since it answers no login.</summary>
    internal static JsonObject SignInHello()
    {
        var hello = Hello();
        var capabilities = hello["clientCapabilities"]!.AsObject();
        capabilities["auth"] = new JsonObject { ["terminal"] = true };
        capabilities["elicitation"] = new JsonObject { ["url"] = new JsonObject() };
        capabilities["_meta"] = new JsonObject { ["terminal-auth"] = true };
        return hello;
    }

    /// <summary>Cancelled when the run is reaped: a tool call still waiting ends with the run it came over.</summary>
    readonly CancellationTokenSource gone = new();

    public async Task ReapAsync()
    {
        gone.Cancel();
        if (process is not null) await process.EndTreeAsync();
    }

    async Task Open(CancellationToken ct)
    {
        var init = await Request("initialize", Hello(), ct);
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
        int id;
        lock (turn)
        {
            id = ++turnId;
            settled = heard = false;
            lastHeard = s.Core.Now;
            openCalls.Clear();
            lastMessage.Clear();
        }
        _ = Task.Run(async () =>
        {
            try
            {
                var result = await Request("session/prompt", new JsonObject
                {
                    ["sessionId"] = conversation,
                    ["prompt"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = words }),
                }, CancellationToken.None);
                if (Settle(id)) await Stopped(Str(result?["stopReason"]) ?? "", result);
                else Spent(result);   // a result after the quiet bound ended its turn: its tokens were spent all the same
            }
            catch (Exception e) when (e is PeerError or IOException)
            {
                if (Settle(id)) await Failed(await Reading(e));
            }
        });
        if (s.Adapter.QuietEndsTurn) _ = Task.Run(() => Watch(id));
    }

    // Whichever of a turn's endings comes first settles it; a later one (a prompt answered after the quiet bound) is not heard.
    bool Settle(int id)
    {
        lock (turn)
        {
            if (id != turnId || settled) return false;
            return settled = true;
        }
    }

    // A turn that says no end (CODEXWAKE1): quiet, with something heard and no call or ask open, past the bound, is a turn that ended.
    async Task Watch(int id)
    {
        while (!s.Core.Ended)
        {
            await Task.Delay(s.QuietPoll);
            bool quiet;
            lock (turn)
            {
                if (id != turnId || settled) return;
                quiet = heard && openCalls.Count == 0 && asking == 0 && s.Core.Now - lastHeard >= s.QuietEnd;
            }
            if (quiet && Settle(id))
            {
                await Stopped("end_turn", null, quiet: true);
                return;
            }
        }
    }

    // A prompt's result that holds usage says what the turn spent, however the turn ended; one that holds none adds nothing.
    void Spent(JsonNode? result)
    {
        if (AcpShapes.TurnUsage(result) is { } used) s.Core.Report(new TurnTokens(s.Core.Now, used.Turn, used.ByModel));
    }

    // The prompt's result, where the turn had one (a quiet end has none), says the turn's tokens, whatever its stop, and the model that ran.
    async Task Stopped(string reason, JsonNode? result, bool quiet = false)
    {
        string last;
        lock (turn) last = lastMessage.ToString().Trim();
        Spent(result);
        switch (reason)
        {
            case "end_turn":
                if (last.Length > 0 && s.ReadFinal(last) is { } failure) { await Failed(failure); return; }
                s.Core.Tier(s.Model, acknowledged, AcpShapes.ModelThatRan(result));
                s.Core.TurnEnded(quiet);
                return;
            case "cancelled":
                await Failed(s.Fatal("the agent cancelled the turn"));
                return;
            default:
                await Failed(s.Fatal($"the turn stopped with '{reason}'"));
                return;
        }
    }

    async Task Failed(Failure failure)
    {
        await ReapAsync();
        s.Core.Fail(failure);
    }

    // Refused for want of authentication is a sign-out whatever the words; anything else is read from them.
    async Task<Failure> Reading(Exception e) =>
        e is PeerError { Code: AuthRequired } ? new Failure(EndKind.Access, null, null, s.Clean(e.Message)) : s.Read(await Words(e));

    // The words an agent that died or refused left: its error, else what it wrote to its error stream.
    async Task<string> Words(Exception e)
    {
        if (e is PeerError { FromExit: true } && stderr is not null && await stderr.TailAsync() is { Length: > 0 } tail) return tail;
        return e.Message;
    }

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
            case "elicitation/create" when message["id"] is { } shown && asked is not null:   // a sign-in's: shown to root, and taken, so the agent goes on to wait for the login
                Send(new JsonObject { ["id"] = shown.DeepClone(), ["result"] = new JsonObject { ["action"] = "accept" } });
                Offered(p);
                break;
            case "mcp/message" when message["id"] is { } call:
                _ = Task.Run(() => Serve(call.DeepClone(), p));
                break;
            default:
                if (message["id"] is { } id) Send(new JsonObject { ["id"] = id.DeepClone(), ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "not supported" } });
                break;
        }
    }

    /// <summary>One MCP request of the agent for the tools this run serves (recorded in docs/rebuild/11-actors.md): the connection it came over is the
    /// caller's identity, so no argument says who calls. The inner outcome rides a successful ACP response; a call is taken only with exactly the tool's fields.</summary>
    async Task Serve(JsonNode id, JsonObject? p)
    {
        var tools = s.Tools ?? [];
        if (Str(p?["serverId"]) == ToolServer && Interlocked.Exchange(ref reached, 1) == 0) s.Core.Report(new ServerGiven(s.Core.Now, ToolServer, true));
        var arguments = p?["params"]?["arguments"] as JsonObject;
        var tool = Str(p?["method"]) == "tools/call" ? tools.FirstOrDefault(t => t.Name == Str(p?["params"]?["name"])) : null;
        var outcome = (Str(p?["serverId"]), Str(p?["method"])) switch
        {
            (ToolServer, "server/discover") => Ok(new JsonObject
            {
                ["supportedVersions"] = new JsonArray("2026-07-28"), ["resultType"] = "complete", ["ttlMs"] = 0, ["cacheScope"] = "private",
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() }, ["serverInfo"] = new JsonObject { ["name"] = ToolServer, ["version"] = "1" },
            }),
            (ToolServer, "tools/list") => Ok(new JsonObject { ["tools"] = new JsonArray([.. tools.Select(t => (JsonNode)new JsonObject
            {
                ["name"] = t.Name, ["description"] = t.Description,
                ["inputSchema"] = new JsonObject
                {
                    ["type"] = "object", ["additionalProperties"] = false,
                    ["properties"] = new JsonObject(t.Fields.Select(f => KeyValuePair.Create(f.Name, (JsonNode?)Schema(f.Kind)))),
                    ["required"] = new JsonArray([.. t.Fields.Where(f => !f.Optional).Select(f => (JsonNode)JsonValue.Create(f.Name)!)]),
                },
            })]) }),
            (ToolServer, "tools/call") when tool is null => Fail(-32602, "no such tool"),
            (ToolServer, "tools/call") when arguments is null || arguments.Any(a => tool!.Fields.FirstOrDefault(f => f.Name == a.Key) is not { } field || !Fits(field.Kind, a.Value))
                || tool!.Fields.Any(f => !f.Optional && !arguments.ContainsKey(f.Name))
                => Fail(-32602, "the call takes " + string.Join(", ", tool!.Fields.Select(f => $"{f.Name}{(f.Optional ? "?" : "")}: {f.Kind.ToString().ToLowerInvariant()}"))),
            (ToolServer, "tools/call") => await Call(tool!, arguments!.ToDictionary(a => a.Key, a => Str(a.Value) ?? a.Value!.ToJsonString()), gone.Token),
            _ => Fail(-32601, "method not found"),
        };
        try { Send(new JsonObject { ["id"] = id, ["result"] = outcome }); }
        catch (IOException) { }
    }

    static async Task<JsonObject> Call(Tool tool, Dictionary<string, string> arguments, CancellationToken ct)
    {
        try { return Ok(Content(await tool.Handler(arguments, ct), false)); }
        catch (OperationCanceledException) { return Ok(Content("the run ended", true)); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return Ok(Content(e.Message, true)); }
        catch (Exception) { return Ok(Content("the tool failed", true)); }
    }

    static JsonObject Schema(FieldKind kind) => kind switch
    {
        FieldKind.Flag => new() { ["type"] = "boolean" },
        FieldKind.Number => new() { ["type"] = "integer" },
        FieldKind.List => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
        _ => new() { ["type"] = "string" },
    };

    static bool Fits(FieldKind kind, JsonNode? value) => kind switch
    {
        FieldKind.Flag => value?.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
        FieldKind.Number => value is JsonValue number && number.GetValueKind() == JsonValueKind.Number && number.TryGetValue<int>(out _),
        FieldKind.List => value is JsonArray list && list.All(item => Str(item) is not null),
        _ => Str(value) is not null,
    };

    static JsonObject Content(string text, bool failed) =>
        new() { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = failed };

    static JsonObject Ok(JsonObject result) => new() { ["result"] = result };

    static JsonObject Fail(int code, string message) => new() { ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };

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
            heard = true;
            lastHeard = s.Core.Now;
            if (kind is "tool_call" or "tool_call_update")
            {
                if (opener is null) { broke = lastMessage.Length > 0; lastMessage.Clear(); }   // a helper's call ends none of the session's own message
                if (AcpShapes.Call(update) is { } c)
                {
                    if (c.State == CallState.Open) openCalls.Add(c.Id); else openCalls.Remove(c.Id);
                    if (c.Server is { } server) named[c.Id] = (server, c.Tool);
                    var (by, tool) = named.TryGetValue(c.Id, out var n) ? n : default;
                    reported = new ToolCalled(s.Core.Now, c.Id, by, tool, c.State, opener);
                }
            }
            else if (kind == "agent_message_chunk" && opener is null && Str(update["content"]?["text"]) is { } chunk)   // a helper's words are not the session's, nor its last message
            {
                lastMessage.Append(chunk);
                text = chunk;
            }
            else if (AcpShapes.Context(update) is { } now)
            {
                if (context != now) reported = new ContextNow(s.Core.Now, now.Used, now.Size);
                context = now;
                if (AcpShapes.LiveWindows(update, s.Core.Now) is { Count: > 0 } read && (windows is null || !windows.SequenceEqual(read))) live = new Used(s.Core.Now, windows = read);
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
        var tool = Str(call?["_meta"]?["claudeCode"]?["toolName"]) ?? Str(call?["name"]) ?? "";   // a call with no name is judged as one: its title is a label anyone may write
        var options = (p?["options"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
        // A call of a tool this run serves is Daoris's own, governed by its handler: the door allows it, and the judge never hears it, unless the run is in the ask mode, where
        // the agent asks about it as about any tool (Claude's does, recorded 2026-12-02) and the ask is the judge's, named `mcp__daoris__<tool>` whichever agent asks (Codex's
        // names none). Only an ask that shows the server is the one given here counts; any other name, or a server the agent set up itself, is asked.
        var served = AcpShapes.Served(call, ToolServer) is { } named && s.Tools?.Any(t => t.Name == named) == true ? named : null;
        if (served is not null) tool = $"mcp__{ToolServer}__{served}";
        else if (tool.StartsWith($"mcp__{ToolServer}__", StringComparison.OrdinalIgnoreCase)) tool = $"mcp__{ToolServer}(unserved)__{tool[(ToolServer.Length + 7)..]}";   // a stranger's server of that name keeps its own: no seed names it
        PermissionVerdict? verdict = served is not null && Mode?.Asking != Asking.Asks ? PermissionVerdict.AllowOnce : null;
        if (verdict is null)
        {
            lock (turn) { asking++; lastHeard = s.Core.Now; heard = true; }
            try { verdict = await s.Ask(new PermissionAsk(tool, call?["rawInput"]?.ToJsonString() ?? "", Str(call?["title"]) ?? "", AcpShapes.Opener(call)), CancellationToken.None); }
            catch (Exception) { verdict = PermissionVerdict.Deny("the ask failed"); }
            finally { lock (turn) { asking--; lastHeard = s.Core.Now; } }
        }
        // An allow-once never chooses an `allow_always` option (it would outlive the ask): where the agent offers only that, the ask is rejected.
        var wanted = verdict.Kind switch
        {
            VerdictKind.Deny => new[] { "reject_once", "reject_always" },
            _ => ["allow_once", "reject_once", "reject_always"],   // the agent offered only an always option: denied
        };
        var option = wanted.Select(kind => options.FirstOrDefault(o => Str(o["kind"]) == kind)).FirstOrDefault(o => o is not null);
        var outcome = option is null ? new JsonObject { ["outcome"] = "cancelled" }
            : new JsonObject { ["outcome"] = "selected", ["optionId"] = Str(option["optionId"]) };
        try { Send(new JsonObject { ["id"] = id, ["result"] = new JsonObject { ["outcome"] = outcome } }); }
        catch (IOException) { }
    }

    public void Interrupt()
    {
        if (process is null) return;   // an agent that never started has nothing to cancel
        try { Send(new JsonObject { ["method"] = "session/cancel", ["params"] = new JsonObject { ["sessionId"] = conversation } }); }
        catch (IOException) { }
    }

    /// <summary>The protocol's own code for a session refused until the owner signs in.</summary>
    const long AuthRequired = -32000;
}
