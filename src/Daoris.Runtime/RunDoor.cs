using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>Configuration declares the kind and rule. The runtime supplies the description and argument shape.</summary>
public sealed record RunDoor(string Kind, string Description, string? InputField)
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

    internal static ImmutableSortedDictionary<string, RunDoor> Offered(Given given) => given.Doors
        .Where(pair => pair.Value.Cell != Cell.Refused)
        .ToImmutableSortedDictionary(pair => pair.Key, pair => Of(pair.Key, pair.Value), StringComparer.Ordinal);

    public static RunDoor Of(string name, Door door) => name switch
    {
        Session.HandBack => new(door.Kind, "End the session and hand back the result.", "result"),
        Session.Ask => new(door.Kind, "Ask a role or one session by a take-by deadline. Returns the question id immediately.", null),
        Session.HelperStart => new(door.Kind, "Start a helper with its own brief. Returns its session id now and its result as later input.", null)
            { StartsHelper = true },
        _ => new(door.Kind, $"Send a text request to {name}.", "input"),
    };

    static JsonElement Text(string field) => JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new Dictionary<string, object> { [field] = new { type = "string" } },
        required = new[] { field },
        additionalProperties = false,
    });
}
