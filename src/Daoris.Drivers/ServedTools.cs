using System.Text.Json;
using System.Text.Json.Nodes;
using static Daoris.Drivers.Json;

namespace Daoris.Drivers;

/// <summary>The tools a run serves its agent as one MCP server named `daoris`, whatever transport carries the request (ACP's `mcp/message`, a stream-json `mcp_message`, a loopback
/// endpoint): the connection a request came over is the caller's identity, so no argument says who calls. A transport hands each request's method and params to
/// <see cref="HandleAsync"/> and wraps the outcome in its own envelope, and names an ask for a tool through <see cref="Judged"/>.</summary>
internal sealed class ServedTools(IReadOnlyList<Tool>? tools, Action reached)
{
    /// <summary>The server's name, and the prefix of a served tool's ask.</summary>
    public const string Name = "daoris";

    int touched;
    readonly CancellationTokenSource ending = new();

    /// <summary>The run is reaped: a call still waiting ends with it.</summary>
    public void End() => ending.Cancel();

    public bool Any => tools is { Count: > 0 };

    /// <summary>One MCP request, answered as `{result}` or `{error}`; `reached` runs once, at the first request. A call is taken only with exactly the tool's fields, and ends with `End`.</summary>
    public async Task<JsonObject> HandleAsync(string? method, JsonNode? p)
    {
        var list = tools ?? [];
        if (Interlocked.Exchange(ref touched, 1) == 0) reached();
        var arguments = p?["arguments"] as JsonObject;
        var tool = method == "tools/call" ? list.FirstOrDefault(t => t.Name == Str(p?["name"])) : null;
        return method switch
        {
            "server/discover" => Ok(new JsonObject
            {
                ["supportedVersions"] = new JsonArray("2026-07-28"), ["resultType"] = "complete", ["ttlMs"] = 0, ["cacheScope"] = "private",
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() }, ["serverInfo"] = new JsonObject { ["name"] = Name, ["version"] = "1" },
            }),
            "tools/list" => Ok(new JsonObject { ["tools"] = Listed() }),
            "tools/call" when tool is null => Fail(-32602, "no such tool"),
            "tools/call" when arguments is null || arguments.Any(a => tool!.Fields.FirstOrDefault(f => f.Name == a.Key) is not { } field || !Fits(field.Kind, a.Value))
                || tool!.Fields.Any(f => !f.Optional && !arguments.ContainsKey(f.Name))
                => Fail(-32602, "the call takes " + string.Join(", ", tool!.Fields.Select(f => $"{f.Name}{(f.Optional ? "?" : "")}: {f.Kind.ToString().ToLowerInvariant()}"))),
            "tools/call" => await Call(tool!, arguments!.ToDictionary(a => a.Key, a => Str(a.Value) ?? a.Value!.ToJsonString()), ending.Token),
            _ => Fail(-32601, "method not found"),
        };
    }

    /// <summary>One typed call of a tool (a transport that is handed the call whole, as Codex's is, takes no MCP envelope): the text it answered, or the error's, and whether it succeeded.</summary>
    public async Task<(string Text, bool Ok)> CallAsync(string? name, JsonNode? arguments)
    {
        var outcome = await HandleAsync("tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments?.DeepClone() });
        var result = outcome["result"];
        return (Str(result?["content"]?[0]?["text"]) ?? Str(outcome["error"]?["message"]) ?? "", result is not null && result["isError"]?.GetValue<bool>() != true);
    }

    /// <summary>The tools as MCP lists them (`name`, `description`, `inputSchema`): what a transport that declares tools up front (Codex's `dynamicTools`) hands over; it is no request, so it marks nothing reached.</summary>
    public JsonArray Listed() => new([.. (tools ?? []).Select(t => (JsonNode)new JsonObject
    {
        ["name"] = t.Name, ["description"] = t.Description,
        ["inputSchema"] = new JsonObject
        {
            ["type"] = "object", ["additionalProperties"] = false,
            ["properties"] = new JsonObject(t.Fields.Select(f => KeyValuePair.Create(f.Name, (JsonNode?)Schema(f.Kind)))),
            ["required"] = new JsonArray([.. t.Fields.Where(f => !f.Optional).Select(f => (JsonNode)JsonValue.Create(f.Name)!)]),
        },
    })]);

    /// <summary>The name an ask for a tool goes by, and whether the tool is one this run serves. `shown` is the tool the agent's ask showed as served by Daoris's server (null where
    /// it showed none): only that is Daoris's own, named `mcp__daoris__&lt;tool&gt;` whichever agent asks; any other name that claims the server is a stranger's and keeps its own.</summary>
    public (string Tool, bool Served) Judged(string tool, string? shown)
    {
        if (shown is not null && tools?.Any(t => t.Name == shown) == true) return ($"mcp__{Name}__{shown}", true);
        if (tool.StartsWith($"mcp__{Name}__", StringComparison.OrdinalIgnoreCase)) return ($"mcp__{Name}(unserved)__{tool[(Name.Length + 7)..]}", false);
        return (tool, false);
    }

    static async Task<JsonObject> Call(Tool tool, Dictionary<string, string> arguments, CancellationToken ct)
    {
        try { return Ok(Content(await tool.Handler(arguments, ct), false)); }
        catch (OperationCanceledException) { return Ok(Content("the run ended", true)); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return Ok(Content(e.Message, true)); }
        catch (Exception) { return Ok(Content("the tool failed", true)); }
    }

    static JsonObject Schema(FieldKind kind) => kind switch
    {
        FieldKind.Flag => new() { ["type"] = "boolean" },
        FieldKind.Number => new() { ["type"] = "integer" },
        FieldKind.List => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
        _ => new() { ["type"] = "string" },
    };

    static bool Fits(FieldKind kind, JsonNode? value) => kind switch
    {
        FieldKind.Flag => value?.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
        FieldKind.Number => value is JsonValue number && number.GetValueKind() == JsonValueKind.Number && number.TryGetValue<int>(out _),
        FieldKind.List => value is JsonArray list && list.All(item => Str(item) is not null),
        _ => Str(value) is not null,
    };

    static JsonObject Content(string text, bool failed) =>
        new() { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = failed };

    static JsonObject Ok(JsonObject result) => new() { ["result"] = result };

    static JsonObject Fail(int code, string message) => new() { ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}
