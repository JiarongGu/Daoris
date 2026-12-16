using System.Text.Json.Nodes;

namespace Daoris.Captures.Codex;

// Keep protocol joins across both launches without preserving account, thread or rollout identifiers.
sealed class CodexScrub(string work, string home, Func<string, bool> scan) : Scrub(work, home, scan)
{
    static readonly HashSet<string> Fields =
    [
        "id", "method", "params", "result", "error", "code", "message", "thread", "turn", "turns", "threadId", "turnId",
        "clientId", "clientUserMessageId", "expectedTurnId", "item", "items", "itemId", "requestId", "approvalId", "callId", "model", "toModel", "reasoningEffort",
        "cliVersion", "platformOs", "platformFamily", "codexHome", "cwd", "includeLayers", "config", "layers", "windows", "sandbox",
        "threadSettings", "sandboxPolicy", "activePermissionProfile", "extends", "approvalsReviewer", "approvalPolicy", "granular",
        "sandbox_approval", "rules", "request_permissions", "mcp_elicitations", "skill_approval", "networkAccess", "instructionSources",
        "data", "nextCursor", "dynamicTools", "tool", "arguments", "name", "input", "content", "contentItems", "type", "text", "delta",
        "success", "status", "changes", "path", "kind", "diff", "command", "exitCode", "aggregatedOutput", "decision", "tokenUsage",
        "last", "total", "inputTokens", "outputTokens", "cachedInputTokens", "reasoningOutputTokens", "totalTokens", "modelContextWindow"
    ];
    static readonly HashSet<string> Methods =
    [
        "initialize", "initialized", "config/read", "thread/start", "thread/started", "thread/resume", "thread/settings/updated",
        "mcpServerStatus/list", "account/rateLimits/read", "account/rateLimits/updated", "thread/tokenUsage/updated", "turn/start",
        "turn/started", "turn/completed", "turn/interrupt", "turn/steer", "item/started", "item/completed", "item/agentMessage/delta",
        "item/commandExecution/requestApproval", "item/fileChange/requestApproval", "item/fileChange/patchUpdated",
        "item/commandExecution/outputDelta", "item/fileChange/outputDelta", "item/tool/call", "serverRequest/resolved", "warning", "model/rerouted", "error"
    ];
    readonly Dictionary<string, string> ids = [];

    // Restore only the shape the codec needs on its replay copy. The tape remains the evidence.
    public static bool Restore(JsonNode frame, IReadOnlyDictionary<string, string> ids)
    {
        var method = frame["method"]?.ToString();
        if (method == "[redacted]" && frame["id"] == null) return false;
        if (method == null) frame["id"] = ids[frame["id"]!.ToString()];
        if (frame["id"]?.ToString() == "config/read")
            foreach (var layer in frame["result"]!["layers"]!.AsArray())
                if (layer!["name"]!["type"]!.ToString() == "[redacted]") layer["name"]!["type"] = "sessionFlags";
        if (frame["id"]?.ToString() == "account/rateLimits/read") frame["result"]!["rateLimits"] ??= new JsonObject();
        if (method == "account/rateLimits/updated") frame["params"]!["rateLimits"] ??= new JsonObject();
        return true;
    }

    protected override bool Known(string key) => Fields.Contains(key) || key is "account" or "capabilities" or "clientInfo" or "version";
    protected override bool Target(string name) => Step.Files.Contains(name);
    string Alias(string id) => ids.TryGetValue(id, out var value) ? value : ids[id] = $"ref{ids.Count + 1}";

    protected override RecordedEffect CleanEffect(RecordedEffect effect)
    {
        var id = effect.Act.Id;
        var prefix = id.StartsWith("item:", StringComparison.Ordinal) ? "item:" : id.StartsWith("door:", StringComparison.Ordinal) ? "door:" : "";
        return effect with { Act = effect.Act with { Id = prefix + Alias(id[prefix.Length..]) } };
    }

    protected override void Redact(JsonObject frame, Line line)
    {
        var method = frame["method"]?.ToString();
        var approval = line.Side == Side.Out && method is "item/commandExecution/requestApproval" or "item/fileChange/requestApproval"
            ? frame["params"] as JsonObject : null;
        // Preserve the codec's non-null test. Explicit null distinguishes no request from a missing marker.
        if (approval != null)
            foreach (var name in Step.ScopeFields)
                approval[name] = approval[name] == null ? null : true;

        void Filter(JsonNode node, string key, string parent)
        {
            if (node is JsonObject obj)
            {
                foreach (var (name, child) in obj.ToArray())
                {
                    if (obj == approval && Step.ScopeFields.Contains(name)) continue;
                    if (!Fields.Contains(name))
                    {
                        NoteDropped(child, name);
                        obj.Remove(name);
                    }
                    else if (child != null) Filter(child, name, key);
                }
            }
            else if (node is JsonArray array)
            {
                foreach (var item in array.ToArray()) if (item != null) Filter(item, key, parent);
            }
            else if (node is JsonValue value && value.TryGetValue<string>(out var text))
                node.ReplaceWith(Clean(text, key, parent, line.Side, method));
        }
        Filter(frame, "", "");
    }

    string Clean(string text, string key, string parent, Side side, string? method) => key switch
    {
        "method" when Methods.Contains(text) => text,
        "id" when parent == "activePermissionProfile" && text == ":read-only" => text,
        "id" or "threadId" or "turnId" or "expectedTurnId" or "itemId" or "approvalId" or "requestId" or "callId" or "clientUserMessageId" or "clientId" => Alias(text),
        "cwd" or "codexHome" or "path" => Place(text),
        "model" when parent == "params" && side == Side.In || parent is "result" or "threadSettings" => Identifier(text, key),
        "toModel" when parent == "params" && side == Side.Out && method == "model/rerouted" => Identifier(text, key),
        "cliVersion" when parent == "thread" => Identifier(text, key),
        "name" or "tool" when text == "hand_back" => text,
        "type" when text is "text" or "inputText" or "userMessage" or "agentMessage" or "commandExecution" or "fileChange"
            or "dynamicToolCall" or "function" or "reasoning" or "add" or "readOnly" => text,
        "status" when text is "inProgress" or "completed" or "failed" or "declined" or "interrupted" => text,
        "platformOs" or "platformFamily" when text == "windows" => text,
        "sandbox" when text is "disabled" or "unelevated" or "elevated" or "mxc" or "read-only" => text,
        "approvalsReviewer" when text == "user" => text,
        "decision" when text is "accept" or "decline" => text,
        "kind" when method == "item/commandExecution/requestApproval" && text is "command" or "writeStdin" or "humanCommand" => text,
        "command" when Step.Cold.FirstOrDefault(s => s.Number >= 3 && s.Command(text)) is { } step => "echo amber > " + step.Target,
        "diff" when text.Trim() == "amber" => text,
        "text" when side == Side.In && Step.Cold.Concat(Step.Warm).Any(s => text == s.Prompt || text == s.Steer?.Text || text == Step.Seed + "\n\n" + s.Prompt) => text,
        "aggregatedOutput" when Step.Denial(text, Work) is { } denial => denial,
        "text" or "result" or "content" => Evidence(text),
        _ => "[redacted]"
    };
}
