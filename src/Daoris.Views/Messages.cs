using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

/// <summary>OPEN shows Home, Settings, task/&lt;id&gt; or session/&lt;id&gt;. The initial workspace open restores the recorded place.
/// Earlier asks for a longer tail of the same place. Machine asks for its readings while Home is open. Held names
/// the last step the page applied, so the reply can leave out what it already has.</summary>
public sealed record OpenRequest(string Place, int? Tail = null, IReadOnlyDictionary<string, int>? Pages = null, string? Anchor = null,
    bool? Machine = null, Step? Held = null);
public sealed record Step(long Stream, long Seq);

/// <summary>A place flat by id, each row naming its children. Whole without Since. Otherwise only the rows after
/// that step, and the ids gone since.</summary>
public sealed record SnapshotMsg(string Place, long Seq, IReadOnlyList<Row> Rows)
{
    public long? Since { get; init; }
    public IReadOnlyList<string>? Gone { get; init; }
}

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
    public Words Action => Words.Act(Kind);

    public Words? Prompt => Kind == RuntimeProtocol.HandBack && Choices.Count > 0 ? new("views.handBack") : null;
}

public sealed record Revocation(string Door, long Seq, DateTimeOffset At);
public sealed record RetainedGrant(string Door, string Session, string Reason);
public enum PermissionState { Pending, Allowed, Refused, Expired, Ended }

public sealed record PermissionReceipt(Permission Card, Words Outcome, string? Text, long? Late, Words? Choice, string? Word, Words? Grant = null)
{
    public PermissionState State { get; init; }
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

/// <summary>Event `CHANGE`: whole rows upserted, ids removed; `Seq` follows the one before it by one.</summary>
public sealed record ChangeMsg(long Seq, IReadOnlyList<Row> Upsert, IReadOnlyList<string> Remove);

/// <summary>PRESS carries the operation id across retries. An answer names its take and a steer
/// names the displayed subtree revision. The caller never specifies a principal.</summary>
public sealed record PressRequest(string Row, long Version, string Verb, JsonElement? Payload, string OperationId)
{
    public JsonElement? Value(string name) => Payload is { ValueKind: JsonValueKind.Object } data
        && data.TryGetProperty(name, out var field) ? field : null;

    public string? Field(string name) => Value(name) is { ValueKind: JsonValueKind.String } field ? field.GetString() : null;

    public int? Number(string name) => Value(name) is { ValueKind: JsonValueKind.Number } field && field.TryGetInt32(out var n) ? n : null;

    /// <summary>The window that made this press closed before it heard. Tell what became of it, by its operation id, and send nothing.</summary>
    public bool? Rejoin { get; init; }
}

/// <summary>The catalogue names the refusal. Keep any authored explanation separate.</summary>
public sealed record Refusal(Words Words, string? Text = null);

public sealed record PressReply(Refusal? Refusal = null, Words? Outcome = null, long? Sequence = null,
    string? Session = null, string? Folder = null, RolePreview? Preview = null, bool Retryable = false,
    SettingsView? Settings = null, bool? InForce = null, IReadOnlyList<Runtime.CastVerdict>? Casting = null,
    string? TaskId = null, InheritedChecks? Inherited = null, BoardPage? History = null, DraftImpact? Impact = null,
    PaneIndex? Index = null, Copies.CopyPage? Page = null, Words? Warning = null, DateTimeOffset? ReadAt = null,
    Copies.CopyUsage? Disk = null, ActDetail? Act = null, Found? Found = null, Recalled? Recalled = null,
    IReadOnlyList<PluginPackage>? Packages = null)
{
    /// <summary>The record holds nothing under the key of a rejoined press: it was never sent, and sending it now is a first time.</summary>
    public bool? Unsent { get; init; }
    /// <summary>Who of several did not get the words, where the others have them: a session of the chat, or a companion who was to join it.</summary>
    public IReadOnlyList<string>? Missed { get; init; }
    /// <summary>A file the page handed over, as Daoris keeps it from here on.</summary>
    public Runtime.KeptFile? Kept { get; init; }

    public static PressReply Denied(string key, string? text = null, bool retryable = false) =>
        new(Refusal: new(new(key), text), Retryable: retryable);
}

public sealed record InheritedChecks(string Head, IReadOnlyList<Delivery.Check> Checks);
