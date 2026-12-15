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

public static class Messages
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };
}
