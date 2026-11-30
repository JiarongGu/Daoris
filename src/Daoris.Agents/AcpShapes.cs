using System.Text.Json.Nodes;
using static Daoris.Agents.Json;

namespace Daoris.Agents;

/// <summary>Where the Agent Client Protocol's answers keep what the door reads, as recorded from the two adapters (claude-agent-acp 0.109.1 and 0.113.0,
/// codex-acp 2.9.0 and 2.12.1; docs/rebuild/02-agents-harvest.md): the sign-in, the config ids and the model that ran.</summary>
internal static class AcpShapes
{
    public const string ModelCategory = "model", EffortCategory = "thought_level";

    /// <summary>The id of the first auth method that is not an API key (its `_meta` holds an `api-key`: a pay-per-use sign-in, which no session
    /// bills), or null where the agent offers none (Claude's adapter lists no method: its login is Claude's own).</summary>
    public static string? OwnerMethod(JsonNode? initialized) =>
        (initialized?["authMethods"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(m => m["_meta"]?["api-key"] is null) is { } method ? Str(method["id"]) : null;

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

    /// <summary>The model a prompt's answer says ran: of `_meta.quota.model_usage[]` the one that used the most tokens (a side call to a small
    /// model may come beside it), or null where the answer holds none.</summary>
    public static string? ModelThatRan(JsonNode? prompted)
    {
        var usage = (prompted?["_meta"]?["quota"]?["model_usage"] as JsonArray)?.OfType<JsonObject>();
        return usage?.Where(u => Str(u["model"]) is not null)
            .MaxBy(u => Number(u["token_count"]?["totalTokens"]) ?? 0) is { } main ? Str(main["model"]) : null;
    }
}
