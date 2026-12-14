using System.Text.Json;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    void Request(JsonElement frame)
    {
        var id = frame.Name("request_id");
        incoming = new(id);
        var request = frame.GetProperty("request");
        switch (request.Name("subtype"))
        {
            case "can_use_tool":
                incoming = new(id, RequestKind.Permission);
                var tool = request.Name("tool_use_id");
                Permission(id, tool, request.Name("tool_name"), request.GetProperty("input"), request.Optional("agent_id"));
                incoming = incoming with { ToolUseId = tool };
                break;
            case "mcp_message":
                Mcp(id, request);
                break;
            default: throw new JsonException();
        }
        if (state.Pending.ContainsKey(id)) throw new JsonException();
        if (incoming.ToolUseId != null) incoming = incoming with { Turn = turn.Number };
        state = state with { Pending = state.Pending.Add(id, incoming) };
    }

    void Mcp(string id, JsonElement request)
    {
        incoming = new(id, RequestKind.UnsupportedMcp);
        var message = request.GetProperty("message");
        if (message.TryGetProperty("id", out var rpc) && rpc.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            incoming = incoming with { RpcId = rpc };
        var kind = message.Name("method") switch
        {
            "initialize" => RequestKind.Initialize,
            "notifications/initialized" => RequestKind.Initialized,
            "ping" => RequestKind.Ping,
            "tools/list" => RequestKind.ListTools,
            "tools/call" => RequestKind.CallTool,
            _ => throw new JsonException()
        };
        incoming = incoming with { Kind = kind };
        if (request.Name("server_name") != "daoris" || message.Name("jsonrpc") != "2.0") throw new JsonException();
        if (kind == RequestKind.Initialized && rpc.ValueKind == JsonValueKind.Undefined) return;
        if (incoming.RpcId is null || kind == RequestKind.Initialized) throw new JsonException();
        if (kind != RequestKind.CallTool) return;
        var call = message.GetProperty("params");
        var tool = call.GetProperty("_meta").Name("claudecode/toolUseId");
        Door(id, tool, call.Name("name"), call.GetProperty("arguments"));
        incoming = incoming with { ToolUseId = tool };
    }

    void Cancel(string id)
    {
        if (!state.Pending.TryGetValue(id, out var request)) return;
        state = state with { Pending = state.Pending.Remove(id) };
        var owner = request.Turn is null ? state.Injected : state.Turn;
        if (request.ToolUseId is not { } tool || owner == null || !owner.Open.TryGetValue(tool, out var use)) return;
        if (use.PermissionId == id) use = use with { PermissionId = null };
        if (use.CallId == id) use = use with { CallId = null };
        var updated = owner with { Open = owner.Open.SetItem(tool, use) };
        if (owner.Number == turn.Number) turn = updated;
        else if (owner.Number is null) state = state with { Injected = updated };
        else state = state with { Turn = updated };
    }

    void Release(TurnState owner, string? id, string tool)
    {
        if (id != null && state.Pending.TryGetValue(id, out var request) && request.ToolUseId == tool && request.Turn == owner.Number)
            state = state with { Pending = state.Pending.Remove(id) };
    }

    void Response(JsonElement response)
    {
        var id = response.Name("request_id");
        var control = state.Awaiting[id];
        switch (response.Name("subtype"))
        {
            case "error":
                reply = new(id, response, response.Text("error"));
                break;
            case "success":
                response.TryGetProperty("response", out var body);
                if (body.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined)) throw new JsonException();
                if (control == Control.ContextUsage) FillWindow(body, "totalTokens", "maxTokens");
                if (control == Control.Interrupt && body.ValueKind == JsonValueKind.Object && body.TryGetProperty("cancelled", out var cancelled))
                    foreach (var uuid in cancelled.EnumerateArray()) Delivery(uuid.Identifier(), false);
                reply = new(id, response, null);
                break;
            default: throw new JsonException();
        }
        state = state with { Awaiting = state.Awaiting.Remove(id) };
    }
}
