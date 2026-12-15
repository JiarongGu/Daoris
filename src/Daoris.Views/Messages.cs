using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Views;

/// <summary>OPEN shows Home or session/&lt;id&gt;. Earlier asks for a longer tail of the same place.</summary>
public sealed record OpenRequest(string Place, int? Tail = null);

/// <summary>A place whole, flat by id, each row naming its children.</summary>
public sealed record SnapshotMsg(string Place, long Seq, IReadOnlyList<Row> Rows);

public sealed record Gone(string Id, long Version);

/// <summary>Event `CHANGE`: whole rows upserted, ids removed; `Seq` follows the one before it by one.</summary>
public sealed record ChangeMsg(long Seq, IReadOnlyList<Row> Upsert, IReadOnlyList<Gone> Remove);

/// <summary>PRESS carries the operation id across retries. Only a permission answer
/// spends the displayed version. The caller never specifies a principal.</summary>
public sealed record PressRequest(string Row, long Version, string Verb, JsonElement? Payload, string OperationId);

/// <summary>The catalogue names the refusal. Keep any authored explanation separate.</summary>
public sealed record Refusal(Words Words, string? Text = null);

public sealed record PressReply(Row? Row = null, Refusal? Refusal = null);

public static class Messages
{
    /// <summary>The page and its type generator use this same wire format.</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    static Messages() => Json.MakeReadOnly(populateMissingResolver: true);
}
