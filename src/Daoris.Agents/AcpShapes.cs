using System.Text.Json.Nodes;
using static Daoris.Agents.Json;

namespace Daoris.Agents;

/// <summary>One way the agent offers to sign in: its id, and for a terminal method the command the client runs (null where the agent gave none).</summary>
internal sealed record LoginMethod(string Id, Command? Command, bool Terminal);

/// <summary>Where the Agent Client Protocol's answers keep what the door reads, as recorded from the two adapters (claude-agent-acp 0.109.1, 0.113.0 and, for
/// its ask mode and a served tool's ask, 0.114.0; codex-acp 2.9.0 and 2.12.1; docs/rebuild/02-agents-harvest.md): the sign-in, the config ids, the mode a session
/// runs in, the served tool an ask is about, the model that ran, and what a turn reports as it runs (its context, its tool calls, Claude's live windows and the
/// result's tokens).</summary>
internal static class AcpShapes
{
    public const string ModelCategory = "model", EffortCategory = "thought_level";

    /// <summary>The auth method to sign in by: one that is not an API key (its `_meta` holds an `api-key`: a pay-per-use sign-in, which no session bills) nor another login that bills
    /// by use, preferring one Daoris can show the owner (a terminal command whose words are read, a device code). Null where the agent offers none (Claude's lists none to a client that
    /// declares no terminal login).</summary>
    public static LoginMethod? OwnerMethod(JsonNode? initialized)
    {
        var owners = (initialized?["authMethods"] as JsonArray)?.OfType<JsonObject>()
            .Where(m => m["_meta"]?["api-key"] is null && Str(m["id"]) is { } id && !PayPerUse.Contains(id))
            .Select(m => new LoginMethod(Str(m["id"])!, TerminalCommand(m), Str(m["type"]) == "terminal")).ToList() ?? [];
        // A terminal method the agent gave no command for cannot be run by anyone; of the rest, the one that runs a login Daoris shows (a command whose words are read, a device
        // code asked of the client) is preferred to one that opens a browser unseen.
        return owners.Where(m => !m.Terminal || m.Command is not null).OrderBy(m => m.Command is not null ? 0 : m.Id == "chat-gpt-device-code" ? 1 : 2).FirstOrDefault();
    }

    // Kinds of login that bill by use (an API console, a model gateway): never the owner's own sign-in, whichever order the agent lists them in.
    static readonly string[] PayPerUse = ["console-login", "gateway", "gateway-bedrock"];

    // `_meta["terminal-auth"]`: the command the client runs in a terminal for this method (the adapter's own program and its login arguments).
    static Command? TerminalCommand(JsonObject method) =>
        method["_meta"]?["terminal-auth"] is JsonObject auth && Str(auth["command"]) is { Length: > 0 } command
            ? new Command(command, (auth["args"] as JsonArray)?.Select(a => Str(a) ?? "").ToList() ?? []) : null;

    /// <summary>True when the agent says it can report its own sign-in (`agentCapabilities.auth.status`).</summary>
    public static bool OffersAuthStatus(JsonNode? initialized) => initialized?["agentCapabilities"]?["auth"]?["status"] is not null;

    /// <summary>`auth/status` answers `{state: "authenticated" | "unauthenticated" | "unknown", accounts?}`: true or false for the first two, null for
    /// anything else. Codex 2.12.1 says "unknown" for the first moments after `initialize` and then the account's own state.</summary>
    public static bool? Authenticated(JsonNode? status) => Str(status?["state"]) switch { "authenticated" => true, "unauthenticated" => false, _ => null };

    /// <summary>The config id of the option a session offered for a category (`model`, `thought_level`), or null where it offered none.</summary>
    public static string? ConfigId(JsonNode? opened, string category) =>
        (opened?["configOptions"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(o => Str(o["category"]) == category) is { } option ? Str(option["id"]) : null;

    /// <summary>What a `session/set_config_option` answer says the option is now (`configOptions[]` with the id and its `currentValue`).</summary>
    public static string? CurrentValue(JsonNode? answered, string id) =>
        (answered?["configOptions"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(o => Str(o["id"]) == id) is { } option ? Str(option["currentValue"]) : null;

    /// <summary>The mode a session open names: `modes.currentModeId`, else its `mode` config option's value; null where it names none.</summary>
    public static string? Mode(JsonNode? opened) => Str(opened?["modes"]?["currentModeId"]) ?? ModeOption(opened?["configOptions"]);

    /// <summary>The mode an update says the session runs in now: `current_mode_update` (the protocol's), or a `config_option_update` whose `mode` option
    /// is there (Claude 0.114.0 sends this alone for `session/set_mode`, before its answer); null for any other update.</summary>
    public static string? ModeNow(JsonObject update) => Str(update["sessionUpdate"]) switch
    {
        "current_mode_update" => Str(update["currentModeId"]),
        "config_option_update" => ModeOption(update["configOptions"]),
        _ => null,
    };

    static string? ModeOption(JsonNode? options) =>
        (options as JsonArray)?.OfType<JsonObject>().FirstOrDefault(o => Str(o["category"]) == "mode") is { } mode ? Str(mode["currentValue"]) : null;

    /// <summary>The tool of the server a session was given that a permission ask is about: Claude's `mcp__&lt;server&gt;__&lt;tool&gt;` only where its
    /// `_meta.claudeCode.mcpServer` names that server as given in the session (`source: "dynamic"`, 0.114.0; one the agent configured itself has another source),
    /// else Codex's `rawInput {server, tool}` (as its MCP calls name them, 2.12.1); null for any other ask.</summary>
    public static string? Served(JsonObject? call, string server)
    {
        if (call?["_meta"]?["claudeCode"] is not JsonObject claude) return Str(call?["rawInput"]?["server"]) == server ? Str(call?["rawInput"]?["tool"]) : null;
        var prefix = $"mcp__{server}__";
        return claude["mcpServer"] is { } given && Str(given["name"]) == server && Str(given["source"]) == "dynamic"
            && (Str(claude["toolName"]) ?? Str(call["name"])) is { } name && name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : null;
    }

    /// <summary>True where a settings file holds allow rules (`permissions.allow`, Claude's); a file that is not there or not read holds none.</summary>
    public static bool Allows(string settings)
    {
        try { return File.Exists(settings) && JsonNode.Parse(File.ReadAllText(settings))?["permissions"]?["allow"] is JsonArray { Count: > 0 }; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return false; }
    }

    /// <summary>A `usage_update`'s context now (`used` of `size`, both adapters), or null for any other update.</summary>
    public static (long Used, long Size)? Context(JsonObject update) =>
        Str(update["sessionUpdate"]) == "usage_update" && Number(update["used"]) is { } used && Number(update["size"]) is { } size ? ((long)used, (long)size) : null;

    /// <summary>The account's windows Claude's `usage_update` carries after a model call, read by the probe's rule (<see cref="UsageReads.Live"/>), or null
    /// where it carries none (Codex never does).</summary>
    public static IReadOnlyList<WindowUse>? LiveWindows(JsonObject update, DateTimeOffset now) => UsageReads.Live(update["_meta"]?["_claude/rateLimit"], now);

    /// <summary>A turn's tokens from its prompt result: `usage` for the turn (Claude's leaves its side calls out) and `_meta.quota.model_usage` by model,
    /// whose cache-write key differs (Claude `cachedWriteTokens`, Codex `cacheWriteInputTokens`); null where the result holds no usage.</summary>
    public static (Tokens Turn, IReadOnlyDictionary<string, Tokens> ByModel)? TurnUsage(JsonNode? prompted)
    {
        if (prompted?["usage"] is not JsonObject usage) return null;
        static long N(JsonNode? node) => (long)(Number(node) ?? 0);
        var byModel = (prompted["_meta"]?["quota"]?["model_usage"] as JsonArray)?.OfType<JsonObject>().Where(m => Str(m["model"]) is not null)
            .GroupBy(m => Str(m["model"])!).ToDictionary(g => g.Key, g => g.Select(m => m["token_count"]).Aggregate(new Tokens(0, 0, 0), (sum, c) =>
                sum.Plus(new Tokens(N(c?["inputTokens"]) + N(c?["cachedWriteTokens"] ?? c?["cacheWriteInputTokens"]), N(c?["cachedInputTokens"]), N(c?["outputTokens"])))));
        return (new Tokens(N(usage["inputTokens"]) + N(usage["cachedWriteTokens"]), N(usage["cachedReadTokens"]), N(usage["outputTokens"])), byModel ?? []);
    }

    /// <summary>The tool call that started the helper an update or a permission's tool call belongs to: Claude's adapter stamps `_meta.claudeCode.parentToolUseId` on every update of a
    /// sub-agent it reports in the session (a client that declares no `subagents` capability gets them so) and on its permission asks; null for the session's own.</summary>
    public static string? Opener(JsonNode? node) => Str(node?["_meta"]?["claudeCode"]?["parentToolUseId"]);

    /// <summary>The one reading of a tool call as it moves: a `tool_call` (pending where it names no status, as the protocol says) or a `tool_call_update`
    /// with a status, as its id, state, and for a call through an MCP server its server and tool (Claude names it `mcp__&lt;server&gt;__&lt;tool&gt;`, Codex in
    /// `rawInput {server, tool}` with `_meta.is_mcp_tool_call`). An update with no status (Claude's `_meta`-only one) changes nothing and is null.</summary>
    public static (string Id, CallState State, string? Server, string? Tool)? Call(JsonObject update)
    {
        if (Str(update["sessionUpdate"]) is not ({ } kind and ("tool_call" or "tool_call_update")) || Str(update["toolCallId"]) is not { } id) return null;
        var state = Str(update["status"]) switch
        {
            "pending" or "in_progress" => CallState.Open, "completed" => CallState.Done, "failed" => CallState.Failed, null when kind == "tool_call" => CallState.Open, _ => (CallState?)null,
        };
        if (state is null) return null;
        var name = Str(update["name"]) ?? Str(update["_meta"]?["claudeCode"]?["toolName"]);
        if (name is { } n && n.StartsWith("mcp__", StringComparison.Ordinal) && n[5..].IndexOf("__", StringComparison.Ordinal) is var cut and > 0)
            return (id, state.Value, n[5..(5 + cut)], n[(7 + cut)..]);
        if (update["_meta"]?["is_mcp_tool_call"] is JsonValue flag && flag.TryGetValue<bool>(out var mcp) && mcp && Str(update["rawInput"]?["server"]) is { } server)
            return (id, state.Value, server, Str(update["rawInput"]?["tool"]));
        return (id, state.Value, null, null);
    }

    /// <summary>The model a prompt's answer says ran: of `_meta.quota.model_usage[]` the one that used the most tokens (a side call to a small
    /// model may come beside it), or null where the answer holds none.</summary>
    public static string? ModelThatRan(JsonNode? prompted)
    {
        var usage = (prompted?["_meta"]?["quota"]?["model_usage"] as JsonArray)?.OfType<JsonObject>();
        return usage?.Where(u => Str(u["model"]) is not null)
            .MaxBy(u => Number(u["token_count"]?["totalTokens"]) ?? 0) is { } main ? Str(main["model"]) : null;
    }
}
