using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    void Request(JsonElement frame)
    {
        var id = frame.Name("request_id");
        // Only a fresh id can own an answer, including an error for malformed input.
        if (state.Pending.ContainsKey(id)) throw new JsonException();
        incoming = new(id);
        var request = frame.GetProperty("request");
        switch (request.Name("subtype"))
        {
            case "can_use_tool":
                incoming = new(id, RequestKind.Permission);
                var tool = request.Name("tool_use_id");
                Permission(tool, request.Name("tool_name"), request.GetProperty("input"), request.Optional("agent_id"));
                incoming = incoming with { ToolUseId = tool };
                break;
            case "mcp_message":
                Mcp(id, request);
                break;
            default: throw new JsonException();
        }
        state = state with { Pending = state.Pending.Add(id, incoming) };
    }

    void Mcp(string id, JsonElement request)
    {
        incoming = new(id, RequestKind.UnsupportedMcp);
        var message = request.GetProperty("message");
        if (message.TryGetProperty("id", out var rpc) && rpc.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            incoming = incoming with { RpcId = rpc };
        var server = request.Name("server_name");
        if (server != "daoris")
        {
            if (state.ReadOnly && message.Name("method") == "tools/call") throw new BrokenLaunch();
            incoming = incoming with { UnknownServer = server };
            throw new JsonException();
        }
        var kind = message.Name("method") switch
        {
            "initialize" => RequestKind.Initialize,
            "notifications/initialized" or "notifications/cancelled" => RequestKind.Notification,
            "ping" => RequestKind.Ping,
            "tools/list" => RequestKind.ListTools,
            "tools/call" => RequestKind.CallTool,
            _ => throw new JsonException()
        };
        incoming = incoming with { Kind = kind };
        if (message.Name("jsonrpc") != "2.0") throw new JsonException();
        if (kind == RequestKind.Notification && rpc.ValueKind == JsonValueKind.Undefined) return;
        if (incoming.RpcId is null || kind == RequestKind.Notification) throw new JsonException();
        if (kind != RequestKind.CallTool) return;
        var call = message.GetProperty("params");
        var tool = call.GetProperty("_meta").Name("claudecode/toolUseId");
        var why = Door(tool, call.Name("name"), RunDoor.Arguments(call));
        incoming = incoming with { ToolUseId = tool, MustRefuse = why != null, ArgumentError = why };
    }

    void Release(string? tool = null)
    {
        var ids = state.Pending.Values.Where(r => r.ToolUseId != null && (tool == null || r.ToolUseId == tool)).Select(r => r.Id);
        state = state with { Pending = state.Pending.RemoveRange(ids) };
    }

    void Response(JsonElement response)
    {
        var id = response.Name("request_id");
        var control = state.Awaiting[id];
        switch (response.Name("subtype"))
        {
            case "error":
                controlError = response.Text("error");
                break;
            case "success":
                response.TryGetProperty("response", out var body);
                if (body.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined)) throw new JsonException();
                if (control is Control.Initialize)
                {
                    if (body.ValueKind != JsonValueKind.Object) throw new JsonException();
                    if (body.TryGetProperty("resumes_deferred_tool", out var resumes) && resumes.GetBoolean()) throw new BrokenLaunch();
                    initialized = state.SessionId;
                }
                if (control is Control.Interrupt stop && body.ValueKind == JsonValueKind.Object && body.TryGetProperty("still_queued", out var queued)
                    && queued.EnumerateArray().Any(item => item.Identifier() != stop.InputUuid))
                    throw new BrokenLaunch();
                break;
            default: throw new JsonException();
        }
        state = state with { Awaiting = state.Awaiting.Remove(id) };
    }
}
