using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

/// <summary>OPEN shows Home, Settings or session/&lt;id&gt;. The initial workspace open restores the recorded place.
/// Earlier asks for a longer tail of the same place.</summary>
public sealed record OpenRequest(string Place, int? Tail = null, IReadOnlyDictionary<string, int>? Pages = null, string? Anchor = null);

/// <summary>A place whole, flat by id, each row naming its children.</summary>
public sealed record SnapshotMsg(string Place, long Seq, IReadOnlyList<Row> Rows);

// A live take has no watch position. Its lifetime and version are independent of the
// transcript. A status replaces all cards, including on reconnect after page load.
public sealed record Permission(long Seq, long Version, string Kind, string Subject, IReadOnlyList<string> Doors,
    IReadOnlyList<Words> Choices, DateTimeOffset? Deadline, string? Session = null, long? Gate = null, long? Held = null,
    string? Input = null, bool DeliversRefusalReason = false, IReadOnlyDictionary<string, Declaration>? Declarations = null,
    IReadOnlyDictionary<string, Declaration>? Earlier = null, string? Role = null, DateTimeOffset? AskedAt = null)
{
    public static Permission Live(WindowAsk take) => From(take.Message, take.Version);

    internal static Permission From(Kernel.Stored row, long version = 0)
    {
        var card = WindowCard.Read(row.Message);
        return new(row.Seq, version, card.Kind, card.Subject, card.Doors,
            version == 0 ? [] : [.. card.Offered().Select(o => Scope(o.Answer, o.Scope))],
            row.Message.Deadline, card.Session ?? card.Subject, row.Message.Re, card.Held, card.Input,
            card.DeliversRefusalReason, card.Declarations, card.Earlier, card.Role, row.At);
    }

    internal static Words Scope(string key, string? scope) =>
        new(key, scope is null ? null : new Dictionary<string, string> { ["scope"] = scope });

    // Several asking rules can cover one act. Its name survives resolution,
    // even when a rule has a different name or the card has no more choices.
    public Words Action => Kind == RuntimeProtocol.HandBack ? new("door.handBack")
        : Kind == RuntimeProtocol.Ask ? new("door.ask")
        : Kind == RuntimeProtocol.HelperStart ? new("door.helper")
        : Kind == Runtime.RuntimeService.Own(Runtime.ActClass.Run) ? new("door.run")
        : new("views.action", new Dictionary<string, string>
        {
            ["name"] = Kind.StartsWith("act.", StringComparison.Ordinal) && Kind.EndsWith("@1", StringComparison.Ordinal) ? Kind[4..^2] : Kind,
        });

    public Words? Prompt => Kind == RuntimeProtocol.HandBack && Choices.Count > 0 ? new("views.handBack") : null;
}

public sealed record Revocation(string Door, long Seq, DateTimeOffset At);
public sealed record RetainedGrant(string Door, string Session, string Reason);
public sealed record PermissionReceipt(Permission Card, Words Outcome, string? Text, long? Late, Words? Choice, string? Word, Words? Grant = null)
{
    public Words? Author { get; init; }
    public DateTimeOffset? AnsweredAt { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public DateTimeOffset? GrantedAt { get; init; }
    public IReadOnlyList<Revocation> Revocations { get; init; } = [];
    public IReadOnlyList<RetainedGrant> Retained { get; init; } = [];
}

public sealed record RestartNotice(long Revision, string Text, IReadOnlyList<RestartNotice>? Previous = null);
public sealed record WindowStatus(long Stream, long Revision, bool Ready, IReadOnlyList<Permission> Asks, RestartNotice? Restart);
public sealed record OpenReply(WindowStatus Status, SnapshotMsg? Snapshot, Refusal? Refusal);
public sealed record WindowChange(long Stream, ChangeMsg Change);

/// <summary>The visible part of session.context. The transcript and the model window
/// can contain different entries after a trim.</summary>
public sealed record ContextRequest(string Session);
public sealed record ContextEntry(int N, string Source, string Text, long Size, int? Reference)
{
    public string? Author { get; init; }
    public string? Seat { get; init; }
    public Words Words => Words.Author(Source, Author, Seat);
    public Words? State { get; init; }
}
public sealed record ContextReply(IReadOnlyList<ContextEntry> Entries, IReadOnlyList<ContextEntry> Waiting,
    long Fill, int? Limit, Refusal? Refusal = null)
{
    public static ContextReply Read(string body)
    {
        var context = JsonSerializer.Deserialize<ContextReply>(body, Messages.Json)!;
        return context with { Waiting = [.. context.Waiting.Select(item => item with { State = Words.Queued })] };
    }
}

public sealed record Gone(string Id, long Version);

/// <summary>Event `CHANGE`: whole rows upserted, ids removed; `Seq` follows the one before it by one.</summary>
public sealed record ChangeMsg(long Seq, IReadOnlyList<Row> Upsert, IReadOnlyList<Gone> Remove);

/// <summary>PRESS carries the operation id across retries. An answer names its take and a steer
/// names the displayed subtree revision. The caller never specifies a principal.</summary>
public sealed record PressRequest(string Row, long Version, string Verb, JsonElement? Payload, string OperationId)
{
    public JsonElement? Value(string name) => Payload is { ValueKind: JsonValueKind.Object } data
        && data.TryGetProperty(name, out var field) ? field : null;

    public string? Field(string name) => Value(name) is { ValueKind: JsonValueKind.String } field ? field.GetString() : null;
}

/// <summary>The catalogue names the refusal. Keep any authored explanation separate.</summary>
public sealed record Refusal(Words Words, string? Text = null);

public sealed record PressReply(Refusal? Refusal = null, Words? Outcome = null, long? Sequence = null,
    string? Session = null, string? Folder = null, RolePreview? Preview = null, bool Retryable = false,
    SettingsView? Settings = null, bool? InForce = null, IReadOnlyList<Runtime.CastVerdict>? Casting = null,
    string? TaskId = null, InheritedChecks? Inherited = null, BoardPage? History = null, DraftImpact? Impact = null,
    PaneIndex? Index = null, Copies.CopyPage? Page = null, Words? Warning = null, DateTimeOffset? ReadAt = null,
    MachineView? Load = null, Copies.CopyUsage? Disk = null)
{
    public static PressReply Denied(string key, string? text = null, bool retryable = false) =>
        new(Refusal: new(new(key), text), Retryable: retryable);
}

public sealed record InheritedChecks(string Head, IReadOnlyList<Delivery.Check> Checks);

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
