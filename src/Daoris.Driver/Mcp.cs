using Daoris.Runtime;

namespace Daoris.Driver;

public static class Mcp
{
    public static object Initialize() => new
    {
        protocolVersion = "2025-11-25", capabilities = new { tools = new { } }, serverInfo = new { name = "daoris", version = "1" }
    };

    public static object List(IReadOnlyDictionary<string, RunDoor> doors) => new
    {
        tools = doors.Select(d => new { name = d.Key, description = d.Value.Description, inputSchema = d.Value.InputSchema })
    };

    public static object Result(ActEnd end, string text) =>
        new { content = new[] { new { type = "text", text } }, isError = end == ActEnd.Refused };
}
