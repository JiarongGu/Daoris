using System.Text.Json;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    void Request(string id, JsonElement request)
    {
        if (state.Pending.ContainsKey(id)) throw new JsonException();
        string? tool;
        switch (request.Name("subtype"))
        {
            case "can_use_tool":
                tool = request.Name("tool_use_id");
                Hold(id, tool, request.Name("tool_name"), request.GetProperty("input"));
                break;
            case "mcp_message" when request.Name("server_name") == "daoris":
                tool = Mcp(id, request.GetProperty("message"));
                break;
            default: throw new JsonException();
        }
        state = state with { Pending = state.Pending.Add(id, new(request, tool)) };
    }

    string? Mcp(string id, JsonElement message)
    {
        if (message.Name("jsonrpc") != "2.0") throw new JsonException();
        var method = message.Name("method");
        if (method == "notifications/initialized") return null;
        if (message.GetProperty("id").ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) throw new JsonException();
        if (method is "initialize" or "tools/list" or "ping") return null;
        if (method != "tools/call") throw new JsonException();
        var call = message.GetProperty("params");
        var tool = call.GetProperty("_meta").Name("claudecode/toolUseId");
        Hold(id, tool, DoorPrefix + call.Name("name"), call.GetProperty("arguments"));
        return tool;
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
