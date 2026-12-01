using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

// The messages the window and the host exchange, one JSON line each (docs/rebuild/13-window.md). Each carries its `Type`; the page's types are
// generated from these records and the kernel's rows, so the two sides cannot drift.

/// <summary>Page to host: show a place; sent again after a gap in `Seq`, it is answered by a fresh snapshot.</summary>
public sealed record OpenMsg(string Place)
{
    public const string Kind = "open";
    public string Type => Kind;
}

/// <summary>Page to host: a press on a row's act, with the version shown.</summary>
public sealed record PressMsg(int N, string Row, string Verb, JsonElement? Payload, long? Version)
{
    public const string Kind = "press";
    public string Type => Kind;
}

/// <summary>Page to host: a typed press, a verb and its words as the command line takes them (the composer's door; the owner's only).</summary>
public sealed record VerbMsg(int N, IReadOnlyList<string> Words)
{
    public const string Kind = "verb";
    public string Type => Kind;
}

/// <summary>Host to page: a place whole, flat by id, each row naming its children.</summary>
public sealed record SnapshotMsg(string Place, long Seq, IReadOnlyList<Row> Rows)
{
    public const string Kind = "snapshot";
    public string Type => Kind;
}

public sealed record Gone(string Id, long Version);

/// <summary>Host to page: whole rows upserted, ids removed; `Seq` follows the one before it by one.</summary>
public sealed record ChangeMsg(long Seq, IReadOnlyList<Row> Upsert, IReadOnlyList<Gone> Remove)
{
    public const string Kind = "change";
    public string Type => Kind;
}

public sealed record AnswerMsg(int N, Row Row)
{
    public const string Kind = "answer";
    public string Type => Kind;
}

public sealed record RefusalMsg(int N, Words Words)
{
    public const string Kind = "refusal";
    public string Type => Kind;
}

public sealed record ReplyMsg(int N, bool Ok, string Text)
{
    public const string Kind = "reply";
    public string Type => Kind;
}

public static class Messages
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>What the page may send and what it may receive: the type generator's whole input, beside the kernel's rows.</summary>
    public static readonly IReadOnlyList<Type> ToHost = [typeof(OpenMsg), typeof(PressMsg), typeof(VerbMsg)];
    public static readonly IReadOnlyList<Type> FromHost = [typeof(SnapshotMsg), typeof(ChangeMsg), typeof(AnswerMsg), typeof(RefusalMsg), typeof(ReplyMsg)];
    public static readonly IReadOnlyList<Type> Parts = [typeof(Words), typeof(Text), typeof(Act), typeof(Evidence), typeof(Row), typeof(Gone)];
    public static readonly IReadOnlyList<Type> Enums = [typeof(RowState)];
}
