using Daoris.Runtime;

namespace Daoris.Driver;

/// <summary>The doors of a running agent as the tools of one MCP server. A driver serves them over streams its program can reach or in the program's own
/// envelope (<see cref="McpServer"/>). Whether a door opens stays with the runtime, which gets each call as an act.</summary>
public static class DoorServer
{
    /// <summary>Its name to the program, which puts it before the name of each tool.</summary>
    public const string Name = "daoris";

    public static McpServer Of(IReadOnlyDictionary<string, RunDoor> doors) =>
        new(Name, "1", [.. WireNames.Of(doors.Keys).Select(name => new McpTool(name.Key, doors[name.Value].Description, doors[name.Value].InputSchema))]);

    /// <summary>What the runtime made of the act, as its caller hears it.</summary>
    public static McpResult Result(ActEnd end, string text) => new(text, end != ActEnd.Done);
}
