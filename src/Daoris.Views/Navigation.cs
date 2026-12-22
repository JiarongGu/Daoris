using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>Positions belong to the session's record. Painting a room reading or changing a
/// preference can advance a row version without advancing what the person has read.</summary>
public sealed record SessionNavigation(long Position = 0, long Seen = 0, long? Completed = null, long? Marked = null,
    bool Pinned = false, bool Muted = false, bool Archived = false, string? Name = null, string? Group = null)
{
    public bool Unread => Marked.HasValue || Completed > Seen;

    internal SessionNavigation Observe(Observation read)
    {
        var completion = read.Fact is SessionFact.TurnEnded or SessionFact.Closed or
            SessionFact.Became { State: SessionState.WaitingOnPerson or SessionState.Done or SessionState.Failed or SessionState.Stopped };
        // A later completion supplies its own unread position. Background activity alone
        // cannot replace a deliberate mark with an automatically readable one.
        return completion ? this with { Position = read.Pos, Completed = read.Pos, Marked = null } : this with { Position = read.Pos };
    }

    internal SessionNavigation Apply(NavigationEdit edit, long pos) => edit.Verb switch
    {
        "pin" or "unpin" => this with { Pinned = edit.Verb == "pin" },
        "archive" or "unarchive" => this with { Archived = edit.Verb == "archive" },
        "mute" or "unmute" => this with { Muted = edit.Verb == "mute" },
        "rename" => this with { Name = edit.Text },
        "group" => this with { Group = edit.Text },
        "unread" => this with { Marked = pos },
        "seen" => this with
        {
            Seen = Math.Max(Seen, edit.Position),
            Marked = edit.Mark == Marked ? null : Marked,
        },
        _ => this,
    };
}

/// <summary>Only Records interprets a cursor. Visiting an earlier page pops the
/// pages after it. A fresh read replaces the whole trail.</summary>
public sealed record HistoryBookmark(long Revision, [property: JsonIgnore] IReadOnlyList<string> Cursors, int? Limit)
{
    public string Start => Cursors[^1];
    public string? Previous => Cursors.Count > 1 ? Cursors[^2] : null;

    public static Message Visit(PressRequest press, BoardPage page)
    {
        var visit = new RecordVisit(page.Start, press.Field("cursor") is null, press.Value("limit")?.GetInt32());
        var edit = new NavigationEdit("record", null, press.Version, null, visit);
        return new(WindowAsks.Navigation, press.Row)
            { Key = $"history/{press.OperationId}", Body = JsonSerializer.Serialize(edit, Messages.Json) };
    }

    internal static HistoryBookmark Apply(HistoryBookmark? prior, long revision, RecordVisit visit)
    {
        var earlier = visit.First || prior is null ? [] : prior.Cursors.TakeWhile(c => c != visit.Start);
        return new(revision, [.. earlier, visit.Start], visit.Limit);
    }
}

sealed record RecordVisit(string Start, bool First, int? Limit);

/// <summary>Keep each press independent. A rename made on an old picture must never undo a pin
/// or acknowledge a newer completion. Only an explicit visit can spend the manual mark it saw.</summary>
sealed record NavigationEdit(string Verb, string? Text, long Position, long? Mark, RecordVisit? Visit = null)
{
    public static Message? From(PressRequest press, SessionNavigation? session, bool retry)
    {
        var text = press.Field("text");
        long? mark = press.Value("mark") is { ValueKind: JsonValueKind.Number } m && m.TryGetInt64(out var n) ? n : null;
        var valid = press.Verb switch
        {
            "select" => session is not null || press.Row is "home" or "settings",
            "groupBy" => press.Row == "sessions" && text is "attention" or "repository" or "role" or "named",
            "rename" or "group" => session is not null && text is not null,
            "pin" or "unpin" => session is not null && (retry || session.Pinned != (press.Verb == "pin")),
            "archive" or "unarchive" => session is not null && (retry || session.Archived != (press.Verb == "archive")),
            "mute" or "unmute" => session is not null && (retry || session.Muted != (press.Verb == "mute")),
            "unread" => session is not null && (retry || !session.Unread),
            "seen" => press.Version > 0 && press.Version <= session?.Position,
            _ => false,
        };
        if (!valid) return null;
        var edit = new NavigationEdit(press.Verb, string.IsNullOrWhiteSpace(text) ? null : text, press.Version, mark);
        return new(WindowAsks.Navigation, press.Row) { Body = JsonSerializer.Serialize(edit, Messages.Json), Key = press.OperationId };
    }
}
