using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Daoris.Driver.Claude;

sealed class Scrub(string work, string home, Func<string, bool> privateName)
{
    static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true, NewLine = "\n", DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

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
        "state", "command_uuid", "totalTokens", "maxTokens", "isolation"
    };

    readonly SortedSet<string> dropped = new(StringComparer.Ordinal);

    public (CaptureSet Data, string Json) Clean(CaptureSet raw)
    {
        dropped.Clear();
        var runs = raw.Runs.Select(tape => tape with
        {
            Cli = Identifier(tape.Cli, "Cli"),
            Lines = [.. tape.Lines.Select(CleanLine)]
        }).ToArray();
        var clean = raw with
        {
            Runs = runs,
            Report = dropped.Count == 0 ? raw.Report : [.. raw.Report, "Dropped fields " + string.Join(", ", dropped)]
        };
        var json = JsonSerializer.Serialize(clean, Format) + "\n";
        Scan(JsonNode.Parse(json), "Capture");
        Check(json, "Capture JSON");
        return (clean, json);
    }

    Line CleanLine(Line line)
    {
        if (line.Side == Side.Exit) return line;
        if (line.Side == Side.Error) return line with { Wire = "[diagnostic]" };
        JsonNode? node;
        try { node = JsonNode.Parse(line.Wire); }
        catch (JsonException) { node = null; }
        if (node is not JsonObject frame)
        {
            NoteDropped(node);
            return line with { Wire = "[malformed]" };
        }
        if (line.Side == Side.Out || frame["response"]?["response"]?["updatedInput"] != null)
            Filter(frame, line.Source, "");
        Scan(frame, line.Source);
        return line with { Wire = frame.ToJsonString() };
    }

    void NoteDropped(JsonNode? node, string? key = null)
    {
        if (key != null)
            dropped.Add(Fields.Contains(key) || key is "account" or "displayName" or "email" or "user_name" or "account_id"
                or "accessToken" or "commands" or "capabilities" or "clientInfo" or "version" ? key : "[unknown]");
        if (node is JsonObject obj)
            foreach (var (name, value) in obj) NoteDropped(value, name);
        else if (node is JsonArray array)
            foreach (var item in array) NoteDropped(item);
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
                    || name is "totalTokens" or "maxTokens" && key != "response"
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

    static string Evidence(string text)
    {
        foreach (var word in new[] { Step.Reason, Step.Answer, "amber", "violet" })
            if (text.Contains(word, StringComparison.Ordinal)) return word;
        return "[redacted]";
    }

    string Place(string text)
    {
        var path = text.Replace('\\', '/');
        if (path.Equals(home, StringComparison.OrdinalIgnoreCase)) return "$home";
        if (path.Equals(work, StringComparison.OrdinalIgnoreCase)) return "$work";
        var name = path.Split('/').Last();
        if (name is "written.txt" or "denied.txt" or "ran.txt" or "blocked.txt")
        {
            if (name == path) return name;
            if (path == work + "/" + name) return "$work/" + name;
        }
        return "[path]";
    }

    public string Identifier(string text, string field)
    {
        if (!Regex.IsMatch(text, @"\A[a-zA-Z0-9_<>:.\[\]+-]*\z") || Regex.IsMatch(text, @"^(sk-|gh[pous]_|github_pat_|glpat-|eyJ)", RegexOptions.IgnoreCase))
            throw new InvalidDataException($"Unsafe identifier in {field}.");
        Check(text, field);
        return text;
    }

    void Scan(JsonNode? node, string field)
    {
        if (node is JsonObject obj)
            foreach (var (name, value) in obj) Scan(value, field + "." + name);
        else if (node is JsonArray array)
            foreach (var (i, item) in array.Index()) Scan(item, $"{field}[{i}]");
        else if (node != null) Check(node.ToString(), field);
    }

    void Check(string text, string field)
    {
        if (privateName(text)) throw new InvalidDataException($"Private name in {field}. No recording written.");
    }
}
