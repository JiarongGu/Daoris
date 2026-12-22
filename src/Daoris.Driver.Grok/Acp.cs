using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Grok;

/// <summary>What one call or line of the conversation does: the lines to send, the reports to publish, and why the run is lost if it is.</summary>
public sealed record Step(ImmutableArray<string> Send, ImmutableArray<Report> Publish, string? Lost = null);

/// <summary>One Grok Build agent over ACP (Agent Client Protocol), its session and the turn in it. It opens one new session with the cast's model and effort,
/// each set only to a value the session offers and kept only once Grok's reply shows it. A turn is one session/prompt; its reply ends it. Grok reports its
/// own actions as they run. Some wait for a permission request. An MCP tool of the doors' server
/// is already decided through the runtime's door, so its echo here is passed over.</summary>
sealed class Acp(RunStart start, string tree, object[] servers)
{
    const string Provider = "grok", ModelOption = "model", EffortOption = "reasoning_effort";
    const string Doors = "daoris__"; // Grok names an MCP tool <server>__<tool> in use_tool's tool_name.

    enum Ask { Initialize, Session, Model, Effort, Prompt }

    sealed class Prompting(int number, long prompt)
    {
        public int Number { get; } = number;
        public long Prompt { get; } = prompt;
        public bool Ran, Interrupted;
        public readonly StringBuilder Said = new(), Thinking = new();
        public readonly Dictionary<string, JsonElement> Announced = [];
        public readonly Dictionary<ActId, (JsonElement Id, string Once, string? Reject)> Waiting = [];
        public readonly Dictionary<string, ActId> Tools = [];
        public readonly HashSet<string> Done = [], Doors = [];
    }

    readonly Dictionary<long, Ask> asked = [];
    readonly List<string> send = [];
    readonly List<Report> publish = [];
    string? lost, session, model, effort, seed = start.Plain;
    bool modelSet, effortSet, configured, opened;
    // The doors are offered once their servers say they are ready; Grok otherwise starts the turn without their tools.
    readonly HashSet<string> starting = [.. servers.Select(s => JsonSerializer.SerializeToElement(s).Name("name"))];
    JsonElement models;
    long next = 1;
    Prompting? turn;

    public Step Open()
    {
        Request(Ask.Initialize, "initialize", new
        {
            protocolVersion = 1, clientCapabilities = new { fs = new { readTextFile = false, writeTextFile = false }, terminal = false }
        });
        return Flush();
    }

    public Step Turn(int number, Entry input)
    {
        if (turn != null || session == null) throw new InvalidOperationException("a turn is already open");
        var text = seed is { Length: > 0 } plain ? plain + "\n\n" + input.Text : input.Text;
        seed = null;
        turn = new(number, next);
        Request(Ask.Prompt, "session/prompt", new { sessionId = session, prompt = new[] { new { type = "text", text } } });
        return Flush();
    }

    /// <summary>ACP's cancel is a notification; the prompt's reply still ends the turn, `cancelled`.</summary>
    public Step Interrupt(int? number)
    {
        if (turn is { Interrupted: false } open && (number == null || number == open.Number))
        {
            open.Interrupted = true;
            send.Add(JsonSerializer.Serialize(new { jsonrpc = "2.0", method = "session/cancel", @params = new { sessionId = session } }));
            CancelRequests(open);
        }
        return Flush();
    }

    void CancelRequests(Prompting open)
    {
        foreach (var (act, request) in open.Waiting)
        {
            open.Done.Add(act.Id);
            Reply(request.Id, null);
        }
        open.Waiting.Clear();
    }

    public bool Running(ActId act) => act.Run == start.Run && turn is { Interrupted: false } && act.Turn == turn.Number;

    public Step Door(ActId act, string name, string input)
    {
        Evidence();
        publish.Add(new ActProposed(act, ActClass.Door, name, input));
        return Flush();
    }

    public Step Read(string line)
    {
        JsonElement frame;
        try { frame = JsonElement.Parse(line); }
        catch (JsonException)
        {
            publish.Add(new Malformed(line));
            return Flush();
        }
        try
        {
            if (frame.Optional("method") is { } method)
            {
                if (frame.Has("id")) Asked(frame.GetProperty("id"), method, frame.Field("params"));
                else if (method == "session/update") Update(frame.GetProperty("params"));
                else if (method == "_x.ai/mcp/server_status") Serving(frame.GetProperty("params"));
            }
            else Replied(frame);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            if (model == null) lost ??= $"grok's opening was not understood: {e.Message}";
            else if (turn != null && !asked.ContainsKey(turn.Prompt)) lost ??= $"invalid grok prompt reply: {e.Message}";
            else publish.Add(new Malformed(line));
        }
        return Flush();
    }

    void Replied(JsonElement frame)
    {
        if (!asked.Remove(frame.GetProperty("id").GetInt64(), out var ask)) throw new JsonException("a reply to nothing asked");
        if (frame.Has("error"))
        {
            var why = frame.GetProperty("error").Field("message").GetString() ?? frame.GetProperty("error").GetRawText();
            if (ask == Ask.Prompt && why.Equals("rate limited", StringComparison.OrdinalIgnoreCase))
            {
                publish.Add(new LimitHit());
                End(new TurnEnded(turn!.Number, "limited"), default);
            }
            else if (ask == Ask.Prompt) End(TurnEnded.ProviderFailure(turn!.Number, why), default);
            else lost = $"grok refused {ask}: {why}";
            return;
        }
        var result = frame.GetProperty("result");
        switch (ask)
        {
            case Ask.Initialize:
                if (result.GetProperty("protocolVersion").GetInt32() != 1) lost = "grok speaks another ACP version";
                else Request(Ask.Session, "session/new", new { cwd = start.Folder, mcpServers = servers });
                break;
            case Ask.Session:
                session = result.Name("sessionId");
                models = result.Field("models").Field("availableModels");
                Configure(result.GetProperty("configOptions"));
                break;
            case Ask.Model or Ask.Effort: Configure(result.GetProperty("configOptions")); break;
            case Ask.Prompt: End(null, result); break;
        }
    }

    // The model first, since the efforts a session offers are its model's, then the effort; each reply shows what the session now runs.
    void Configure(JsonElement options)
    {
        var wanted = start.Cast.Model ?? throw new InvalidOperationException("the cast needs a model");
        var models = Option(options, ModelOption) ?? throw new JsonException("grok offers no model option");
        var current = models.Name("currentValue");
        if (current != wanted)
        {
            if (modelSet) lost = $"grok kept {current} for {wanted}";
            else if (!Offers(models, wanted)) lost = $"grok does not offer the model {wanted}";
            else Set(Ask.Model, ModelOption, wanted, ref modelSet);
            return;
        }
        var efforts = Option(options, EffortOption);
        var running = efforts?.Optional("currentValue");
        if (start.Cast.Effort is { } asked && asked != running)
        {
            if (effortSet) lost = $"grok kept effort {running} for {asked}";
            else if (efforts is not { } offered || !Offers(offered, asked)) lost = $"grok does not offer the effort {asked} for {wanted}";
            else Set(Ask.Effort, EffortOption, asked, ref effortSet);
            return;
        }
        (model, effort) = (current, running);
        configured = true;
        Opened();
    }

    void Serving(JsonElement p)
    {
        var name = p.Name("name");
        if (!starting.Contains(name)) return;
        switch (p.Name("status"))
        {
            case "ready":
                starting.Remove(name);
                Opened();
                break;
            case "failed" or "error":
                lost = $"grok could not start the {name} server: {p.Field("reason").GetString() ?? p.GetRawText()}";
                break;
        }
    }

    void Opened()
    {
        if (!configured || opened || starting.Count > 0 || lost != null) return;
        opened = true;
        publish.Add(new Ready(null, tree));
    }

    void Set(Ask ask, string option, string value, ref bool set)
    {
        set = true;
        Request(ask, "session/set_config_option", new { sessionId = session, configId = option, value });
    }

    static JsonElement? Option(JsonElement options, string id) =>
        options.EnumerateArray().Where(o => o.Optional("id") == id).Select(o => (JsonElement?)o).FirstOrDefault();

    // A select's options are values or groups of them.
    static bool Offers(JsonElement option, string value) => option.GetProperty("options").EnumerateArray()
        .SelectMany(o => o.Has("options") ? o.GetProperty("options").EnumerateArray().ToArray() : [o]).Any(o => o.Optional("value") == value);

    void Asked(JsonElement id, string method, JsonElement p)
    {
        if (method != "session/request_permission")
        {
            send.Add(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code = -32601, message = $"{method} is not offered" } }));
            return;
        }
        if (turn is not { Interrupted: false } || p.Optional("sessionId") != session)
        {
            Reply(id, null);
            return;
        }
        var call = p.GetProperty("toolCall");
        var tool = call.Name("toolCallId");
        var options = p.GetProperty("options").EnumerateArray().ToArray();
        string? Kind(string kind) => options.FirstOrDefault(o => o.Optional("kind") == kind) is { ValueKind: JsonValueKind.Object } o ? o.Name("optionId") : null;
        var reject = Kind("reject_once");
        if (Kind("allow_once") is not { } once)
        {
            Reply(id, reject);
            return;
        }
        if (Known(call, tool))
        {
            Reply(id, once);
            return;
        }
        if (turn.Tools.ContainsKey(tool)) { Reply(id, reject); return; }
        Propose(tool, call, true);
        turn.Waiting.Add(turn.Tools[tool], (id, once, reject));
    }

    public Step Decide(ActId act, bool allow)
    {
        if (turn != null && turn.Waiting.Remove(act, out var request))
        {
            if (!allow) turn.Done.Add(act.Id);
            Reply(request.Id, allow ? request.Once : request.Reject);
        }
        return Flush();
    }

    void Reply(JsonElement id, string? choice)
    {
        object outcome = choice is null ? new { outcome = "cancelled" } : new { outcome = "selected", optionId = choice };
        send.Add(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result = new { outcome } }));
    }

    void Update(JsonElement p)
    {
        if (turn == null || p.Optional("sessionId") != session) return;
        var update = p.GetProperty("update");
        switch (update.Name("sessionUpdate"))
        {
            case "agent_message_chunk" when update.GetProperty("content").Name("type") == "text":
                var part = update.GetProperty("content").Text("text");
                Think();
                Evidence();
                turn.Said.Append(part);
                publish.Add(new Partial(turn.Number, part));
                break;
            case "agent_thought_chunk" when update.GetProperty("content").Name("type") == "text":
                var thought = update.GetProperty("content").Text("text");
                Say();
                Evidence();
                turn.Thinking.Append(thought);
                break;
            case "tool_call" or "tool_call_update":
                var tool = update.Name("toolCallId");
                if (Known(update, tool)) break;
                Say();
                Think();
                if (update.Optional("status") is "completed" or "failed")
                {
                    if (!turn.Done.Add(tool)) break;
                    if (!turn.Tools.ContainsKey(tool)) Propose(tool, turn.Announced.GetValueOrDefault(tool, update), false);
                    publish.Add(new ActDone(turn.Tools[tool], Output(update)));
                }
                else if (!turn.Tools.ContainsKey(tool)) turn.Announced.TryAdd(tool, update);
                break;
            case "plan":
                Evidence();
                publish.Add(new Progress(turn.Number, [.. update.GetProperty("entries").EnumerateArray()
                    .Select(e => new PlanStep(e.Text("content"), e.Optional("status")))]));
                break;
        }
    }

    // Only an offered door is decided through MCP. Later updates may omit its name.
    bool Known(JsonElement call, string tool)
    {
        if (turn!.Doors.Contains(tool)) return true;
        if (call.Field("rawInput").Field("tool_name") is { ValueKind: JsonValueKind.String } name
            && name.GetString() is { } full && full.StartsWith(Doors, StringComparison.Ordinal) && start.Doors.ContainsKey(full[Doors.Length..]))
            return turn.Doors.Add(tool);
        return false;
    }

    void Propose(string tool, JsonElement call, bool waiting)
    {
        turn!.Announced.Remove(tool, out var prior);
        static string? Kind(JsonElement item) => item.Optional("kind") ?? item.Field("_meta").Field("x.ai/tool").Optional("kind");
        var kind = Kind(call) ?? Kind(prior);
        var of = kind switch
        {
            "read" or "search" => ActClass.Read,
            "edit" or "delete" or "move" => ActClass.Write,
            "execute" => ActClass.Run,
            "fetch" => ActClass.Fetch,
            _ => ActClass.Other,
        };
        var raw = (call.Has("rawInput") ? call : prior).Field("rawInput");
        var input = of == ActClass.Run && raw.Field("command") is { ValueKind: JsonValueKind.String } command ? command.GetString()!
            : raw.ValueKind == JsonValueKind.Object ? raw.GetRawText() : call.Optional("title") ?? prior.Optional("title") ?? "";
        var act = new ActId(start.Run, turn.Number, tool);
        turn.Tools.Add(tool, act);
        Evidence();
        publish.Add(new ActProposed(act, of, null, input)
        {
            NeedsDecision = waiting,
            Files = [.. (call.Has("locations") ? call : prior).Field("locations") is { ValueKind: JsonValueKind.Array } at ? at.EnumerateArray().Select(l => new FileLocation(l.Name("path"),
                l.Field("line") is { ValueKind: JsonValueKind.Number } n ? n.GetInt32() : null)) : []],
        });
    }

    static string Output(JsonElement update)
    {
        var parts = update.Field("content") is { ValueKind: JsonValueKind.Array } content
            ? content.EnumerateArray().Where(c => c.Optional("type") == "content" && c.GetProperty("content").Optional("type") == "text")
                .Select(c => c.GetProperty("content").Text("text")).ToArray() : [];
        return parts.Length > 0 ? string.Join('\n', parts) : update.Field("rawOutput") is { ValueKind: not JsonValueKind.Undefined } raw ? raw.GetRawText() : "";
    }

    void End(TurnEnded? failure, JsonElement result)
    {
        var n = turn!.Number;
        Say();
        Think();
        if (failure == null)
        {
            var meta = result.Field("_meta");
            var ran = meta.Optional("modelId") ?? model;
            if (!turn.Ran || ran != model) publish.Add(new Ran(n, Provider, null, ran, effort));
            turn.Ran = true;
            if (meta.Field("usage") is { ValueKind: JsonValueKind.Object } usage)
                publish.Add(new Usage(n, usage.ReadCount("inputTokens") - (usage.ReadCount("cachedReadTokens") ?? 0), usage.ReadCount("outputTokens")));
            if (meta.ReadCount("totalTokens") is { } fill && ran != null && Window(ran) is { } window) publish.Add(new Fill(n, fill, window, ran));
            failure = result.Name("stopReason") switch
            {
                "end_turn" => new TurnEnded(n, "yielded"),
                "cancelled" when turn.Interrupted => new TurnEnded(n, "interrupted"),
                var other => TurnEnded.ProviderFailure(n, other),
            };
        }
        CancelRequests(turn);
        turn = null;
        publish.Add(failure);
    }

    int? Window(string name) => models.ValueKind == JsonValueKind.Array
        && models.EnumerateArray().FirstOrDefault(m => m.Optional("modelId") == name).Field("_meta").ReadCount("totalContextTokens") is { } tokens
        && tokens <= int.MaxValue ? (int)tokens : null;

    void Evidence()
    {
        if (turn is not { Ran: false } open) return;
        open.Ran = true;
        publish.Add(new Ran(open.Number, Provider, null, model, effort));
    }

    void Say()
    {
        if (turn!.Said.Length == 0) return;
        publish.Add(new Text(turn.Number, turn.Said.ToString()));
        turn.Said.Clear();
    }

    void Think()
    {
        if (turn!.Thinking.Length == 0) return;
        publish.Add(new Thought(turn.Number, turn.Thinking.ToString()));
        turn.Thinking.Clear();
    }

    void Request(Ask ask, string method, object @params)
    {
        var id = next++;
        asked.Add(id, ask);
        send.Add(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params }));
    }

    Step Flush()
    {
        var step = new Step([.. send], [.. publish], lost);
        send.Clear();
        publish.Clear();
        return step;
    }
}
