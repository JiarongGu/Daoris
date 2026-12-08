using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

// What the page and the Views module exchange over Shenora's IPC (docs/rebuild/13-window.md): requests `OPEN` and `PRESS` with their answers, and the pushed
// event `CHANGE`. The page's types are generated from these records and the kernel's rows, so the two sides cannot drift.

/// <summary>Request `OPEN`: show a place; answered by its snapshot, which is also the answer to a gap in `Seq`. `Tail` is how many of a session's story entries its panel shows (the newest; the default where none).
/// The palette (`palette`, and `palette/side` for the sidebar's own search) is not a place the window shows: its snapshot holds the command rows `Query` finds, in the reader's `Lang`, and the place open stays open.</summary>
public sealed record OpenRequest(string Place, int? Tail = null, string? Query = null, string? Lang = null);

/// <summary>Request `SHUT`: the palette `Place` named is closed, so a press on one of the rows it listed is refused from here on.</summary>
public sealed record ShutRequest(string Place);

/// <summary>Request `PRESS`: a press on a row's act, with the version shown.</summary>
public sealed record PressRequest(string Row, string Verb, JsonElement? Payload, long? Version);

/// <summary>The answer to `PRESS`: the row as it now stands, or the refusal's words. `Made` names the row the window brings into view. `Notice` says what the press did.</summary>
public sealed record PressReply(Row? Row, Words? Refusal, string? Made = null, PressNotice? Notice = null);

/// <summary>A place whole, flat by id, each row naming its children.</summary>
public sealed record SnapshotMsg(string Place, long Seq, IReadOnlyList<Row> Rows);

public sealed record Gone(string Id, long Version);

/// <summary>Event `CHANGE`: whole rows upserted, ids removed; `Seq` follows the one before it by one.</summary>
public sealed record ChangeMsg(long Seq, IReadOnlyList<Row> Upsert, IReadOnlyList<Gone> Remove);

/// <summary>Request `FAULT`: the page stopped (a render fault its boundary caught); the host writes the message and the component stack to its log.</summary>
public sealed record FaultRequest(string Message, string Stack);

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
    public static readonly IReadOnlyList<Type> ToHost = [typeof(OpenRequest), typeof(ShutRequest), typeof(PressRequest), typeof(FaultRequest)];
    public static readonly IReadOnlyList<Type> FromHost = [typeof(SnapshotMsg), typeof(ChangeMsg), typeof(PressReply), typeof(GotoMsg)];
    public static readonly IReadOnlyList<Type> Parts = [typeof(Words), typeof(Text), typeof(RowAction), typeof(Evidence), typeof(FormSpec), typeof(FormField), typeof(PressNotice), typeof(Row), typeof(Gone)];
    public static readonly IReadOnlyList<Type> Enums = [typeof(RowState), typeof(Shape)];
}
