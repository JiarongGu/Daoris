using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>The tool offered by both drivers and the reader for the same argument shape.</summary>
public sealed record RunDoor
{
    readonly Door declaration;
    readonly string? field;
    readonly Action<JsonElement>? check;
    public string Kind => declaration.Kind;
    public string Description { get; private init; }
    public JsonElement InputSchema => declaration.Input!.Value;

    public RunDoor(string kind, string description, string field) : this(Strings(kind, [field]), description) => this.field = field;

    RunDoor(Door declaration, string description, Action<JsonElement>? check = null) =>
        (this.declaration, Description, this.check) = (declaration, declaration.Description ?? description, check);

    /// <summary>An omitted argument object is empty. An explicit null still goes through validation.</summary>
    public static JsonElement Arguments(JsonElement call) =>
        call.TryGetProperty("arguments", out var args) ? args : JsonElement.Parse("{}");

    /// <summary>Return the act body or throw a JsonException for the driver to answer as a refusal.</summary>
    public string ReadInput(JsonElement arguments)
    {
        declaration.ValidateInput(arguments);
        check?.Invoke(arguments);
        return field is null ? arguments.GetRawText() : arguments.GetProperty(field).GetString()!;
    }

    internal static ImmutableSortedDictionary<string, RunDoor> Offered(Given given) => given.OfferedDoors()
        .ToImmutableSortedDictionary(pair => pair.Key, pair => Of(pair.Key, pair.Value), StringComparer.Ordinal);

    internal static readonly RunDoor Ask = new(Strings(RuntimeProtocol.Ask, ["text", "deadline"], "role", "session"),
        "Ask either a role or a session by an absolute deadline with offset. Returns the question id immediately.", Question.Check);
    internal static readonly RunDoor HelperStart = new(Strings(RuntimeProtocol.HelperStart, ["brief"], "provider", "model", "effort", "account"),
        "Start a helper with a brief. Model, effort and account require a provider. Returns its session id now and its result as later input.", Helper.Check);
    internal static readonly RunDoor HandOver = new(Strings(RuntimeProtocol.HandOver, ["text"]),
        "Hand this unfinished work to another agent of your role, who goes on with this conversation. Say in text what you did and what is left. "
        + "It takes effect when your turn ends: end it then. Offered only while such an agent is left.", HandOffs.Check);

    public static RunDoor Of(string name, Door door) => name switch
    {
        Session.HandBack => new(door.Kind, door.Description ?? "End the session and hand back the result.", "result"),
        Session.Ask => Ask with { Description = door.Description ?? Ask.Description },
        Session.HelperStart => HelperStart with { Description = door.Description ?? HelperStart.Description },
        Session.HandOver => HandOver with { Description = door.Description ?? HandOver.Description },
        _ when door.Input is not null => new(door, $"Call {name}."),
        _ => new(door.Kind, door.Description ?? $"Send a text request to {name}.", "input"),
    };

    static Door Strings(string kind, string[] required, params string[] optional) => new(kind, DoorIs.Tool, Cell.Allow)
    {
        Input = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = required.Concat(optional).ToDictionary(name => name, _ => new { type = "string" }),
            required,
            additionalProperties = false,
        }),
    };
}
