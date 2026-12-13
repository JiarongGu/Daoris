using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>Configuration declares the kind and rule. The service supplies what the agent sees and what the request takes.</summary>
public sealed record RunDoor(string Kind, DoorIs Is, Cell Cell, string Description, JsonElement InputSchema)
{
    static readonly JsonElement Result = Text("result");
    static readonly JsonElement Input = Text("input");

    internal static ImmutableSortedDictionary<string, RunDoor> Offered(Given given)
    {
        var doors = ImmutableSortedDictionary.CreateBuilder<string, RunDoor>(StringComparer.Ordinal);
        foreach (var (name, door) in given.Doors)
        {
            if (door.Cell == Cell.Refused) continue;
            doors.Add(name, Of(name, door));
        }
        return doors.ToImmutable();
    }

    public static RunDoor Of(string name, Door door)
    {
        if (name == Session.HandBack)
            return new(door.Kind, door.Is, door.Cell, "End the session and hand back the result.", Result);

        return new(door.Kind, door.Is, door.Cell, $"Send a text request to {name}.", Input);
    }

    static JsonElement Text(string field) => JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new Dictionary<string, object> { [field] = new { type = "string" } },
        required = new[] { field },
        additionalProperties = false,
    });
}
