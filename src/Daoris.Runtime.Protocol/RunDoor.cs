using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>The tool offered by each driver and the reader for the same argument shape. The runtime makes them (<c>RunDoor.Of</c>).</summary>
public sealed record RunDoor
{
    readonly string? field;
    readonly Action<JsonElement> check;
    public string Kind { get; }
    public string Description { get; internal init; }
    public JsonElement InputSchema { get; }

    /// <param name="check">Throws a JsonException for arguments that do not fit.</param>
    /// <param name="field">The one argument that is the act's body. Without it the body is all of them.</param>
    public RunDoor(string kind, string description, JsonElement input, Action<JsonElement> check, string? field = null) =>
        (Kind, Description, InputSchema, this.check, this.field) = (kind, description, input, check, field);

    /// <summary>A door that takes one text.</summary>
    public RunDoor(string kind, string description, string field) : this(kind, description, Text(field), field) { }

    RunDoor(string kind, string description, DoorSchema schema, string field) : this(kind, description, schema.Source, schema.Validate, field) { }

    static DoorSchema Text(string field) => new(JsonSerializer.SerializeToElement(new
    {
        type = "object", properties = new Dictionary<string, object> { [field] = new { type = "string" } }, required = new[] { field }, additionalProperties = false,
    }), check: true);

    /// <summary>All a run is told of this door, for the hash of an offer: alike for two schemas that differ only in the order of their keys.</summary>
    public object Offer() => new { Kind, Description, Input = DoorSchema.Ordered(InputSchema) };

    /// <summary>An omitted argument object is empty. An explicit null still goes through validation.</summary>
    public static JsonElement Arguments(JsonElement call) =>
        call.TryGetProperty("arguments", out var args) ? args : JsonElement.Parse("{}");

    /// <summary>Return the act body or throw a JsonException for the driver to answer as a refusal.</summary>
    public string ReadInput(JsonElement arguments)
    {
        check(arguments);
        return field is null ? arguments.GetRawText() : arguments.GetProperty(field).GetString()!;
    }

    /// <summary>All drivers report the same validated door call, including the files the agent explicitly named.</summary>
    public Report.ActProposed Propose(ActId act, string name, JsonElement arguments) =>
        new(act, ActClass.Door, name, ReadInput(arguments))
        {
            Files = name == RuntimeProtocol.HandBackDoor && arguments.TryGetProperty("files", out var files) && files.GetArrayLength() > 0
                ? [.. files.EnumerateArray().Select(item => new FileLocation(item.GetString()!)).Distinct()] : null,
        };
}
