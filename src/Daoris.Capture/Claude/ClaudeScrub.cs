using System.Text.Json.Nodes;

namespace Daoris.Captures.Claude;

sealed class ClaudeScrub(string work, string home, Func<string, bool> scan) : Scrub(work, home, scan)
{
    static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "type", "subtype", "uuid", "session_id", "request_id", "id", "user_message_uuid", "user_message_uuids",
        "parent_tool_use_id", "tool_use_id", "agent_id", "request", "response", "hooks", "server_name", "tool_name",
        "input", "message", "content", "role", "text", "thinking", "model", "client_composed", "tools", "name",
        "cwd", "config_dir", "file_path", "command", "description", "run_in_background", "behavior", "updatedInput",
        "jsonrpc", "method", "params", "arguments", "_meta", "claudecode/toolUseId", "result", "mcp_response",
        "protocolVersion", "error", "code", "isError", "is_error", "terminal_reason", "usage", "input_tokens",
        "output_tokens", "total_tokens", "raw_max_tokens", "context_usage", "aborted", "origin", "kind", "resume_reason",
        "queued_turn_count", "still_queued", "resumes_deferred_tool", "event", "delta", "index", "partial_json",
        "claude_code_version", "rate_limit_info", "status", "overageStatus", "resetsAt", "api_error_status",
        "setting_sources", "settingSources", "settings_sources", "settingsSources", "memory_files", "errors",
        "state", "command_uuid", "isolation"
    };

    protected override bool Known(string key) => Fields.Contains(key) || key is "account" or "displayName" or "email"
        or "user_name" or "account_id" or "accessToken" or "commands";
    protected override bool Target(string name) => Step.Files.Contains(name);

    protected override void Redact(JsonObject frame, Line line)
    {
        if (line.Side == Side.Out || frame["response"]?["response"]?["updatedInput"] != null)
            Filter(frame, line.Source, "");
    }

    void Filter(JsonNode node, string field, string key, bool input = false)
    {
        if (node is JsonObject obj)
        {
            var type = obj["type"]?.ToString();
            var tool = type is "tool_use" or "server_tool_use";
            var control = obj.Parent == null ? type is "control_request" or "control_cancel_request"
                : key == "response" && obj.Parent is JsonObject { Parent: null } frame && frame["type"]?.ToString() == "control_response";
            foreach (var (name, child) in obj.ToArray())
            {
                if (!Fields.Contains(name)
                    || name == "request_id" && !control
                    || name is "state" or "command_uuid" && type != "command_lifecycle"
                    || name == "isolation" && key is not ("input" or "updatedInput")
                    || name == "name" && !tool && key != "params"
                    || name == "id" && !tool && key != "message" && !obj.ContainsKey("jsonrpc"))
                {
                    NoteDropped(child, name);
                    obj.Remove(name);
                }
                else if (child != null) Filter(child, field + "." + name, name, key is "input" or "updatedInput" or "arguments");
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array.ToArray()) if (item != null) Filter(item, field, key);
        }
        else if (node is JsonValue value && value.TryGetValue<string>(out var text))
        {
            node.ReplaceWith(key switch
            {
                "cwd" or "config_dir" or "file_path" => Place(text),
                "method" when text is "tools/list" or "tools/call" or "notifications/initialized" or "notifications/cancelled" => text,
                "command" => text is "echo amber > ran.txt" or "echo amber > blocked.txt" ? text : "[redacted]",
                "content" when input => text.Trim() == "amber" ? text : "[redacted]",
                "result" when input => text == "violet" ? text : "[redacted]",
                "error" when text == "rate_limit" => text,
                "error" or "description" or "message" or "text" or "result" or "content" or "thinking" or "partial_json"
                    or "errors" or "setting_sources" or "settingSources" or "settings_sources" or "settingsSources" or "memory_files"
                    => Evidence(text),
                _ => Identifier(text, field)
            });
        }
    }


}
