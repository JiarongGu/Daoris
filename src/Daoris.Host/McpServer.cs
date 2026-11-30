using System.Text.Json.Nodes;

namespace Daoris.Host;

/// <summary>The connector a builder is handed: a stdio MCP server (one JSON-RPC message a line) with two tools, `ask` (a question to a role,
/// the answer returned) and `say` (a word to the line's supervisor). Each call goes to the host's agents' door for this line; no other tool
/// exists, so nothing here lets an agent answer, approve, close or land.</summary>
static class McpServer
{
    public const string Name = "daoris";

    static readonly JsonArray Tools = new(
        Tool("ask", "Ask the holder of a role a question about your work and wait for its YES or NO and its words.",
            ("role", "the role to ask, such as reviewer"), ("words", "the question")),
        Tool("say", "Tell your line's supervisor something it should know; nothing is returned but that it was told.", ("words", "what to say")));

    static JsonNode Tool(string name, string about, params (string Name, string About)[] fields) => new JsonObject
    {
        ["name"] = name,
        ["description"] = about,
        ["inputSchema"] = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject(fields.Select(f => KeyValuePair.Create(f.Name, (JsonNode?)new JsonObject { ["type"] = "string", ["description"] = f.About }))),
            ["required"] = new JsonArray([.. fields.Select(f => (JsonNode)JsonValue.Create(f.Name)!)]),
        },
    };

    /// <summary>Serves the line until the input ends. <paramref name="send"/> carries a call to the agents' door.</summary>
    public static async Task RunAsync(string line, TextReader input, TextWriter output, Func<string, string[], CancellationToken, Task<Reply>> send, CancellationToken ct)
    {
        while (await input.ReadLineAsync(ct) is { } text)
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            var answer = await HandleAsync(line, text, send, ct);
            if (answer is null) continue;
            await output.WriteLineAsync(answer.ToJsonString());
            await output.FlushAsync(ct);
        }
    }

    internal static async Task<JsonObject?> HandleAsync(string line, string text, Func<string, string[], CancellationToken, Task<Reply>> send, CancellationToken ct)
    {
        JsonObject message;
        try { message = JsonNode.Parse(text)?.AsObject() ?? throw new FormatException(); }
        catch (Exception e) when (e is System.Text.Json.JsonException or FormatException or InvalidOperationException) { return Error(null, -32700, "not JSON"); }
        var id = message["id"]?.DeepClone();
        if (id is null) return null;   // a notification wants no answer
        var parameters = message["params"] as JsonObject;
        switch (message["method"]?.GetValue<string>())
        {
            case "initialize":
                return Result(id, new JsonObject
                {
                    ["protocolVersion"] = parameters?["protocolVersion"]?.GetValue<string>() ?? "2024-11-05",
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = Name, ["version"] = "1" },
                });
            case "ping": return Result(id, new JsonObject());
            case "tools/list": return Result(id, new JsonObject { ["tools"] = Tools.DeepClone() });
            case "tools/call":
                var args = parameters?["arguments"] as JsonObject;
                string? Arg(string name) => args?[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
                var reply = parameters?["name"]?.GetValue<string>() switch
                {
                    "ask" when Arg("role") is { Length: > 0 } role && Arg("words") is { Length: > 0 } words => await send("ask", [line, role, words], ct),
                    "say" when Arg("words") is { Length: > 0 } words => await send("say", [line, words], ct),
                    "ask" or "say" => new Reply(false, "the call needs " + (parameters?["name"]?.GetValue<string>() == "ask" ? "a role and words" : "words")),
                    _ => null,
                };
                if (reply is null) return Error(id, -32602, "no such tool");
                return Result(id, new JsonObject
                {
                    ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = reply.Text }),
                    ["isError"] = !reply.Ok,
                });
            default: return Error(id, -32601, "no such method");
        }
    }

    static JsonObject Result(JsonNode id, JsonNode result) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    static JsonObject Error(JsonNode? id, int code, string message) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}
