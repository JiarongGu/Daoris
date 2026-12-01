using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

// What the page and the Views module exchange over Shenora's IPC (docs/rebuild/13-window.md): requests `OPEN` and `PRESS` with their answers, and the pushed
// event `CHANGE`. The page's types are generated from these records and the kernel's rows, so the two sides cannot drift.

/// <summary>Request `OPEN`: show a place; answered by its snapshot, which is also the answer to a gap in `Seq`. `Tail` is how many of a line's story entries its panel shows (the newest; the default where none).
/// The palette (`palette`, and `palette/side` for the sidebar's own search) is not a place the window shows: its snapshot holds the command rows `Query` finds, in the reader's `Lang`, and the place open stays open.</summary>
public sealed record OpenRequest(string Place, int? Tail = null, string? Query = null, string? Lang = null);

/// <summary>Request `SHUT`: the palette `Place` named is closed, so a press on one of the rows it listed is refused from here on.</summary>
public sealed record ShutRequest(string Place);

/// <summary>Request `PRESS`: a press on a row's act, with the version shown.</summary>
public sealed record PressRequest(string Row, string Verb, JsonElement? Payload, long? Version);

/// <summary>The answer to `PRESS`: the row as it now stands, or the words of the refusal.</summary>
public sealed record PressReply(Row? Row, Words? Refusal);

/// <summary>A place whole, flat by id, each row naming its children.</summary>
public sealed record SnapshotMsg(string Place, long Seq, IReadOnlyList<Row> Rows);

public sealed record Gone(string Id, long Version);

/// <summary>Event `CHANGE`: whole rows upserted, ids removed; `Seq` follows the one before it by one.</summary>
public sealed record ChangeMsg(long Seq, IReadOnlyList<Row> Upsert, IReadOnlyList<Gone> Remove);

/// <summary>Request `LOOK`: the window came in front (`Front`) or went behind, as the page's focus says. It is also the page's heartbeat: the host answers it at once.</summary>
public sealed record LookRequest(bool Front);

/// <summary>Event `ANNOUNCE`: the waits on the owner not yet shown, each with the sentence the page draws as a toast that stays while the wait is in the list. Told whenever the list changes.</summary>
public sealed record AnnounceMsg(IReadOnlyList<Wait> Waits);

/// <summary>Event `GOTO`: a click on a notice outside the window asks it to open `Place`.</summary>
public sealed record GotoMsg(string Place);

public static class Messages
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>What the page may send and what it may receive: the type generator's whole input, beside the kernel's rows.</summary>
    public static readonly IReadOnlyList<Type> ToHost = [typeof(OpenRequest), typeof(ShutRequest), typeof(PressRequest), typeof(LookRequest)];
    public static readonly IReadOnlyList<Type> FromHost = [typeof(SnapshotMsg), typeof(ChangeMsg), typeof(PressReply), typeof(AnnounceMsg), typeof(GotoMsg)];
    public static readonly IReadOnlyList<Type> Parts = [typeof(Words), typeof(Text), typeof(Act), typeof(Evidence), typeof(FormSpec), typeof(Row), typeof(Gone), typeof(Wait)];
    public static readonly IReadOnlyList<Type> Enums = [typeof(RowState), typeof(Shape)];
}
