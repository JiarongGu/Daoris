using System.Text.Json;
using Daoris.Driver.Acp;
using Daoris.Runtime;

namespace Daoris.Driver.Grok;

/// <summary>What Grok Build says beside ACP: a tool's name and kind, and the turn's model and tokens, in its own `_meta`, when a tool server is ready in a
/// notice of its own, and what fills its session when asked. An MCP tool runs through its `use_tool`, named there as `server__tool`.</summary>
sealed class GrokDialect() : AcpDialect("grok")
{
    static JsonElement Meta(JsonElement call) => call.Field("_meta").Field("x.ai/tool");

    public override string? Kind(JsonElement call) => base.Kind(call) ?? Meta(call).Optional("kind");
    public override string? Tool(JsonElement call) => Meta(call).Said("name");
    public override string? Called(JsonElement call, string? kind, string? tool) => call.Field("rawInput").Said("tool_name");

    public override bool OwnReply(string id, JsonElement result) =>
        id == "skills-reload" && result.Field("result").ReadCount("reloaded") is >= 0;

    public override Report.LimitHit? Limit(JsonElement error) => string.Equals(error.Said("message"), "rate limited", StringComparison.OrdinalIgnoreCase) ? new() : null;

    public override TurnFacts Facts(JsonElement result)
    {
        var meta = result.Field("_meta");
        var usage = meta.Field("usage");
        return new(meta.Optional("modelId"), usage.ReadCount("inputTokens") - (usage.ReadCount("cachedReadTokens") ?? 0), usage.ReadCount("outputTokens"),
            meta.ReadCount("totalTokens") is > 0 and var tokens ? tokens : null);
    }

    public override string? AsksContext(string method, JsonElement given) =>
        method == "_x.ai/session_notification" && given.Field("update").Said("sessionUpdate") == "response_completed" ? "_x.ai/session/info" : null;

    // These three make up its request. Its `usageCategories` (skills, workflows, servers) are already inside the messages, and what it holds behind its
    // search tool it does not count. The parts are its estimates, so they need not come to the model's own count.
    static readonly (string Name, string Field)[] Parts =
        [("System prompt", "systemPromptTokens"), ("Tool definitions", "toolDefinitionsTokens"), ("Messages", "messageTokens")];

    public override ContextFacts? Context(JsonElement result)
    {
        var told = result.Field("result");
        var context = told.Field("context");
        return told.Said("model") is { } model && context.ReadCount("used") is > 0 and var used && context.ReadCount("total") is > 0 and <= int.MaxValue and var total
            ? new(model, used, (int)total, [.. Parts.Where(p => context.ReadCount(p.Field) is > 0)
                .Select(p => new Report.ContextCategory(p.Name, context.Count(p.Field)))]) : null;
    }

    // The window a session opens with, and the efforts of that very model. Grok sets an effort by the id of its row, which need not be the value it stands
    // for, and drops one for a model that does not say it takes any.
    public override Model? Listed(JsonElement row)
    {
        var model = base.Listed(row);
        if (model is null || row.Field("_meta") is not { ValueKind: JsonValueKind.Object } meta) return model;
        var sizes = meta.Field("contextWindows");
        model = model with
        {
            Window = meta.ReadCount("totalContextTokens") is > 0 and <= int.MaxValue and var tokens ? (int)tokens : null,
            MaxWindow = sizes.ValueKind == JsonValueKind.Array ? sizes.EnumerateArray()
                .Select(size => size.ValueKind == JsonValueKind.Number && size.TryGetInt32(out var n) && n > 0 ? (int?)n : null).Max() : null,
        };
        if (meta.Field("supportsReasoningEffort").ValueKind != JsonValueKind.True) return model with { Efforts = [] };
        // What the person set for Grok goes before what the model comes with.
        var set = meta.Said("reasoningEffort");
        List<string> efforts = [];
        string? usual = null;
        foreach (var effort in meta.Field("reasoningEfforts") is { ValueKind: JsonValueKind.Array } menu ? menu.EnumerateArray() : default)
        {
            var value = effort.ValueKind == JsonValueKind.String ? effort.GetString() : effort.Said("value");
            if ((effort.Said("id") ?? value) is not { Length: > 0 } id || efforts.Contains(id)) continue;
            efforts.Add(id);
            if (set is null ? effort.Field("default").ValueKind == JsonValueKind.True : value == set) usual ??= id;
        }
        return efforts.Count == 0 ? model with { DefaultEffort = set } : model with { Efforts = efforts, DefaultEffort = usual };
    }

    // The session names the model it runs, and its session report and its results name it again.
    public override bool Suggests => false;

    // Grok reads the list before its model can call from it, so only this notice says that a turn would find the tools.
    public override bool TellsServers => true;
    public override ServerState? Server(string method, JsonElement given) => method != "_x.ai/mcp/server_status" ? null : given.Name("status") switch
    {
        "ready" => new(given.Name("name"), Ready: true),
        "failed" or "error" => new(given.Name("name"), Failure: given.Said("reason") ?? given.GetRawText()),
        _ => new(given.Name("name")),
    };
}
