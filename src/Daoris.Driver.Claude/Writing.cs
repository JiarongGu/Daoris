using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    public static string Initialize(string id) => ControlRequest(id, new { subtype = "initialize", hooks = (object?)null });

    public static string Interrupt(string id) => ControlRequest(id, new { subtype = "interrupt" });

    static string ControlRequest(string id, object request) => JsonSerializer.Serialize(new { type = "control_request", request_id = id, request });

    public static string User(string session, string uuid, string text) => JsonSerializer.Serialize(new
    {
        type = "user", session_id = session, uuid, client_composed = true, parent_tool_use_id = (string?)null,
        message = new { role = "user", content = text }
    });

    public static string Permission(Request request, ToolUse use, bool allow, string? reason) =>
        Success(request, allow ? new { behavior = "allow", updatedInput = use.Input }
            : new { behavior = "deny", message = string.IsNullOrWhiteSpace(reason) ? $"Permission to use {use.Name} has been denied." : reason });

    public static string Result(Request request, ActEnd end, string text) =>
        McpResult(request, new { content = new[] { new { type = "text", text } }, isError = end == ActEnd.Refused });

    public static string Answer(Request request, IReadOnlyDictionary<string, RunDoor> doors)
    {
        if (request.MustRefuse)
        {
            if (request.ArgumentError is { } why) return Result(request, ActEnd.Refused, why);
            if (request.RpcId is null && request.UnknownServer is null)
                return JsonSerializer.Serialize(new
                {
                    type = "control_response",
                    response = new { subtype = "error", request_id = request.Id, error = "invalid control request" }
                });
            var error = request.Kind == RequestKind.UnsupportedMcp
                ? new { code = -32601, message = request.UnknownServer is { } server ? $"Server '{server}' not found" : "unsupported method" }
                : new { code = -32602, message = "invalid parameters" };
            return Success(request, new { mcp_response = new { jsonrpc = "2.0", id = request.RpcId, error } });
        }
        return request.Kind switch
        {
            RequestKind.Initialize => McpResult(request, new
            {
                protocolVersion = "2025-11-25", capabilities = new { tools = new { } }, serverInfo = new { name = "daoris", version = "1" }
            }),
            RequestKind.Notification => Success(request, new { mcp_response = new { jsonrpc = "2.0", result = new { } } }),
            RequestKind.Ping => McpResult(request, new { }),
            RequestKind.ListTools => McpResult(request, new
            {
                tools = doors.Select(d => new { name = d.Key, description = d.Value.Description, inputSchema = d.Value.InputSchema })
            }),
            _ => throw new ArgumentException("the tool still needs an answer", nameof(request))
        };
    }

    static string McpResult(Request request, object result) =>
        Success(request, new { mcp_response = new { jsonrpc = "2.0", id = request.RpcId, result } });

    static string Success(Request request, object response) => JsonSerializer.Serialize(new
    {
        type = "control_response",
        response = new { subtype = "success", request_id = request.Id, response }
    });
}
