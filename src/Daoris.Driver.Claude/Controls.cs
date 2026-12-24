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
        var message = request.GetProperty("message");
        var rpc = McpRequest.Read(message);
        incoming = new(id, RequestKind.UnsupportedMcp, rpc);
        var server = request.Name("server_name");
        if (server != DoorServer.Name)
        {
            if (state.ReadOnly && rpc.Calls) throw NotForReading($"{server}/{rpc.Parameters.Said("name")}");
            incoming = incoming with { UnknownServer = server };
            throw new JsonException();
        }
        if (!rpc.Known) throw new JsonException();
        incoming = incoming with { Kind = rpc.Calls ? RequestKind.CallTool : RequestKind.Mcp };
        // A notice has no number, and everything else has one.
        if (message.Name("jsonrpc") != "2.0" || (rpc.Notice ? message.TryGetProperty("id", out _) : rpc.Id is null)) throw new JsonException();
        if (!rpc.Calls) return;
        var call = rpc.Parameters;
        var tool = call.GetProperty("_meta").Name("claudecode/toolUseId");
        var why = Door(tool, call.Name("name"), RunDoor.Arguments(call));
        incoming = incoming with { ToolUseId = tool, MustRefuse = why != null, ArgumentError = why };
    }

    void Release(string? tool = null)
    {
        var ids = state.Pending.Values.Where(r => r.ToolUseId != null && (tool == null || r.ToolUseId == tool)).Select(r => r.Id);
        state = state with { Pending = state.Pending.RemoveRange(ids) };
    }

    /// <summary>The model and effort the program says it would run, none where it does not say.</summary>
    internal static Tier? InForce(JsonElement settings) =>
        settings.Field("applied") is var now && now.Said("model") is { } model ? new(model, now.Said("effort")) : null;

    void Response(JsonElement response)
    {
        var id = response.Name("request_id");
        var control = state.Awaiting[id];
        switch (response.Name("subtype"))
        {
            case "error":
                // An earlier program does not know this question. Its turns still say what ran.
                if (control is Control.Settings) applied = new(null);
                else if (control is Control.Effort) levelled = new(response.Text("error"));
                else if (control is Control.Servers) served = new(null);
                else if (control is not Control.Context) controlError = response.Text("error");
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
                if (control is Control.Settings)
                {
                    applied = new(InForce(body));
                    state = state with { InForce = applied.Tier };
                }
                if (control is Control.Effort) levelled = new(null);
                if (control is Control.Servers) served = new(body.Has("mcpServers") ? body : null);
                if (control is Control.Context asked) Itemize(asked, body);
                if (control is Control.Interrupt stop && body.ValueKind == JsonValueKind.Object && body.TryGetProperty("still_queued", out var queued)
                    && queued.EnumerateArray().Any(item => item.Identifier() != stop.InputUuid))
                    throw new BrokenLaunch();
                break;
            default: throw new JsonException();
        }
        state = state with { Awaiting = state.Awaiting.Remove(id) };
    }
}
