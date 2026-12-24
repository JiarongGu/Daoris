using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    public static string Initialize(string id) => ControlRequest(id, new { subtype = "initialize", hooks = (object?)null });

    /// <summary>Which model and effort the program has in force, asked before any turn.</summary>
    public static string Settings(string id) => ControlRequest(id, new { subtype = "get_settings" });
    /// <summary>Goes into the settings the launch gave, over them. None takes the level away again.</summary>
    public static string Effort(string id, string? level) => ControlRequest(id, new { subtype = "apply_flag_settings", settings = new { effortLevel = level } });
    public static string Servers(string id) => ControlRequest(id, new { subtype = "mcp_status" });

    /// <summary>What fills the window. A summary comes from the last reply's usage and the program's own estimates. In full it would have the service
    /// count every part.</summary>
    public static string Context(string id) => ControlRequest(id, new { subtype = "get_context_usage", detail = "summary" });

    public static string Interrupt(string id) => ControlRequest(id, new { subtype = "interrupt" });

    static string ControlRequest(string id, object request) => JsonSerializer.Serialize(new { type = "control_request", request_id = id, request });

    // The API takes these types, at most 5 MB each once written as base64.
    const int LargestImage = 5 * 1024 * 1024 / 4 * 3;

    static bool Takes(Image image) => image.Type is "image/png" or "image/jpeg" or "image/gif" or "image/webp" && image.Bytes.Length is > 0 and <= LargestImage;

    /// <summary>Words alone go as they are. With pictures the message is a list of blocks, the pictures ahead of the words about them. One the API would
    /// not take stays a path in the words, which the agent's own Read tool opens.</summary>
    public static string User(string session, string uuid, string text, IReadOnlyList<Image>? images = null)
    {
        object content = text;
        if (images?.Where(Takes).ToArray() is { Length: > 0 } seen)
            content = seen.Select(object (Image image) => new
            {
                type = "image", source = new { type = "base64", media_type = image.Type, data = Convert.ToBase64String(image.Bytes.Span) }
            }).Append(new { type = "text", text }).ToArray();
        return JsonSerializer.Serialize(new
        {
            type = "user", session_id = session, uuid, client_composed = true, parent_tool_use_id = (string?)null,
            message = new { role = "user", content }
        });
    }

    public static string Permission(Request request, ToolUse use, bool allow, string? reason) =>
        Success(request, allow ? new { behavior = "allow", updatedInput = use.Input }
            : new { behavior = "deny", message = string.IsNullOrWhiteSpace(reason) ? $"Permission to use {use.Name} has been denied." : reason });

    public static string Result(Request request, ActEnd end, string text) =>
        Reply(request, McpServer.Result(request.Rpc?.Id, DoorServer.Result(end, text)));

    public static string Answer(Request request, IReadOnlyDictionary<string, RunDoor> doors)
    {
        if (request.MustRefuse)
        {
            if (request.ArgumentError is { } why) return Result(request, ActEnd.Refused, why);
            if (request.Rpc?.Id is null && request.UnknownServer is null)
                return JsonSerializer.Serialize(new
                {
                    type = "control_response",
                    response = new { subtype = "error", request_id = request.Id, error = "invalid control request" }
                });
            return Reply(request, request.Kind != RequestKind.UnsupportedMcp ? JsonRpc.Error(request.Rpc?.Id, JsonRpc.InvalidParameters, "invalid parameters")
                : JsonRpc.Error(request.Rpc?.Id, JsonRpc.UnknownMethod, request.UnknownServer is { } server ? $"Server '{server}' not found" : "unsupported method"));
        }
        if (request is not { Kind: RequestKind.Mcp, Rpc: { } asked }) throw new ArgumentException("the tool still needs an answer", nameof(request));
        // Every control request gets a response, and so does the notice inside one.
        return Reply(request, DoorServer.Of(doors).Answer(asked) ?? new { jsonrpc = "2.0", result = new { } });
    }

    static string Reply(Request request, object answer) => Success(request, new { mcp_response = answer });

    static string Success(Request request, object response) => JsonSerializer.Serialize(new
    {
        type = "control_response",
        response = new { subtype = "success", request_id = request.Id, response }
    });
}
