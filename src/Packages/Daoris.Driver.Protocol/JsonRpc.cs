using System.Text.Json;

namespace Daoris.Driver;

/// <summary>The messages of JSON-RPC 2.0, which MCP and ACP both speak. Each is an object, to write as a line or to put inside a maker's own envelope.</summary>
public static class JsonRpc
{
    public const int UnknownMethod = -32601, InvalidParameters = -32602;

    public static object Request(long id, string method, object parameters) => new { jsonrpc = "2.0", id, method, @params = parameters };

    /// <summary>A message that wants no answer.</summary>
    public static object Notice(string method, object? parameters = null) =>
        parameters is null ? new { jsonrpc = "2.0", method } : new { jsonrpc = "2.0", method, @params = parameters };

    /// <param name="id">The number of the request as it was sent, a text or a number.</param>
    public static object Result(JsonElement? id, object result) => new { jsonrpc = "2.0", id, result };

    public static object Error(JsonElement? id, int code, string message) => new { jsonrpc = "2.0", id, error = new { code, message } };
}
