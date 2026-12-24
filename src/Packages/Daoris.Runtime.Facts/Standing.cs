using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Runtime;

/// <summary>Where work stands (note 77). It goes on. It waits for a resource, the person or a colleague. Its executor owes a sign
/// of life and gives none. Nothing carries it any more. It is over. Those that need someone sooner come later.</summary>
[JsonConverter(typeof(Names))]
public enum Stand { Progressing, Resource, Person, Colleague, Unresponsive, Lost, Ended }

sealed class Names() : JsonStringEnumConverter<Stand>(JsonNamingPolicy.CamelCase);

/// <summary>The one judgement every reader of the record shares, for a session here and for a task in Work.
/// The reason names what it does or waits for, and `On` which one.</summary>
public sealed record Standing(Stand Is, string Reason)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? On { get; init; }
    /// <summary>When it came to stand here. For an executor that owes a sign of life, its last one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Since { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Until { get; init; }
    /// <summary>Whether a silent executor's programs were at work when last looked at. None where nothing could be read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Busy { get; init; }
    /// <summary>The session that has it in hand while it cannot go on by itself. Without one it falls to the person.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? With { get; init; }
    /// <summary>Where the thing it waits for stands itself.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Standing? Cause { get; init; }

    /// <summary>What has to move first, down every wait.</summary>
    [JsonIgnore]
    public Standing Root => Cause?.Root ?? this;

    /// <summary>Its executor gives no sign of life, or is gone.</summary>
    [JsonIgnore]
    public bool Stalled => Is is Stand.Unresponsive or Stand.Lost;
}
