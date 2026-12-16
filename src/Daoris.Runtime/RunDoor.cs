using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>The tool offered by both drivers and the reader for the same argument shape.</summary>
public sealed record RunDoor
{
    public string Kind { get; }
    public string Description { get; }
    public JsonElement InputSchema { get; }
    readonly Func<JsonElement, string> read;

    public RunDoor(string kind, string description, string field)
    {
        (Kind, Description, InputSchema) = (kind, description, Text(field));
        read = args => args.ValueKind == JsonValueKind.Object && args.GetPropertyCount() == 1
            && args.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()! : throw new JsonException($"the call to {kind} needs just one string field, {field}");
    }

    RunDoor(string kind, string description, JsonElement schema, Action<JsonElement> validate)
    {
        (Kind, Description, InputSchema) = (kind, description, schema);
        read = args =>
        {
            validate(args);
            return args.GetRawText();
        };
    }

    /// <summary>Return the act body or throw a JsonException for the driver to answer as a refusal.</summary>
    public string ReadInput(JsonElement arguments) => read(arguments);

    internal static ImmutableSortedDictionary<string, RunDoor> Offered(Given given) => given.OfferedDoors()
        .ToImmutableSortedDictionary(pair => pair.Key, pair => Of(pair.Key, pair.Value), StringComparer.Ordinal);

    public static RunDoor Of(string name, Door door) => name switch
    {
        Session.HandBack => new(door.Kind, door.Description ?? "End the session and hand back the result.", "result"),
        Session.Ask => new(door.Kind, door.Description ?? "Ask a role or one session by a take-by deadline. Returns the question id immediately.",
            Question.Schema, args => Question.Read(args)),
        Session.HelperStart => new(door.Kind, door.Description ?? "Start a helper with its own brief. Returns its session id now and its result as later input.",
            Helper.Schema, args => Helper.Read(args)),
        _ when door.Input is { } schema => new(door.Kind, door.Description ?? $"Call {name}.", schema, door.ValidateInput),
        _ => new(door.Kind, door.Description ?? $"Send a text request to {name}.", "input"),
    };

    static JsonElement Text(string field) => JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new Dictionary<string, object> { [field] = new { type = "string" } },
        required = new[] { field },
        additionalProperties = false,
    });
}
