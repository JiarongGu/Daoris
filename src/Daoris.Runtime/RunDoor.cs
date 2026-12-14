using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>Configuration declares the kind and rule. The runtime supplies the description and argument shape.</summary>
public sealed record RunDoor(string Kind, DoorIs Is, Cell Cell, string Description, string? InputField)
{
    bool StartsHelper { get; init; }
    public JsonElement InputSchema => InputField is not null ? Text(InputField) : StartsHelper ? Helper.Schema : Question.Schema;

    /// <summary>The driver puts this text in ActProposed.Input. The same text is the request body.</summary>
    public string ReadInput(JsonElement arguments)
    {
        if (InputField is null)
        {
            if (StartsHelper) Helper.Read(arguments);
            else Question.Read(arguments);
            return arguments.GetRawText();
        }
        if (arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(InputField, out var field)
            && field.ValueKind == JsonValueKind.String)
            return field.GetString()!;
        throw new JsonException($"the call to {Kind} needs a string in {InputField}");
    }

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
            return new(door.Kind, door.Is, door.Cell, "End the session and hand back the result.", "result");
        if (name == Session.Ask)
            return new(door.Kind, door.Is, door.Cell, "Ask a role or one session by a take-by deadline. Returns the question id immediately.", null);
        if (name == Session.HelperStart)
            return new(door.Kind, door.Is, door.Cell, "Start a helper with its own brief. Returns its session id now and its result as later input.", null)
                { StartsHelper = true };

        return new(door.Kind, door.Is, door.Cell, $"Send a text request to {name}.", "input");
    }

    static JsonElement Text(string field) => JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new Dictionary<string, object> { [field] = new { type = "string" } },
        required = new[] { field },
        additionalProperties = false,
    });
}
