using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>What the person did with one entry of the list, a request or a direct conversation. Positions belong to the
/// entry's record. Painting a room reading or changing a preference can advance a row version without advancing what the
/// person has read.</summary>
public sealed record EntryNavigation(long Position = 0, long Seen = 0, long? Completed = null, long? Marked = null,
    bool Pinned = false, bool Muted = false, bool Archived = false, string? Name = null, string? Group = null)
{
    public bool Unread => Marked.HasValue || Completed > Seen;

    static bool Rests(SessionState state) => state is SessionState.WaitingOnPerson or SessionState.Done or SessionState.Failed or SessionState.Stopped;

    internal static bool News(SessionFact fact) => fact is SessionFact.TurnEnded or SessionFact.Closed || fact is SessionFact.Became { State: var state } && Rests(state);

    /// <summary>Whether the time beside a conversation, now in this state, goes by the fact. At work every fact is a sign of it. At rest its program still ends
    /// and its readings still arrive, which is nothing to the person: only news, and words that come or change, count there.</summary>
    internal static bool Dates(SessionFact fact, SessionState now) =>
        !Rests(now) || News(fact) || fact is SessionFact.Entered or SessionFact.Answered or SessionFact.Revised or SessionFact.ActEnded { Result.Kind: Entry.Answer };

    // News supplies its own unread position. Background activity alone cannot replace a deliberate mark with an
    // automatically readable one.
    internal EntryNavigation Observe(long pos, bool news) => news ? this with { Position = pos, Completed = pos, Marked = null }
        : this with { Position = pos };

    internal EntryNavigation Apply(NavigationEdit edit, long pos) => edit.Verb switch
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
    /// <summary>A place can be opened again. Only an entry of the list carries what the person marks on it.</summary>
    public static Message? From(PressRequest press, bool place, EntryNavigation? entry, bool retry)
    {
        var text = press.Field("text");
        long? mark = press.Value("mark") is { ValueKind: JsonValueKind.Number } m && m.TryGetInt64(out var n) ? n : null;
        var valid = press.Verb switch
        {
            "select" => place || press.Row is "home" or "settings",
            "groupBy" => press.Row == "sessions" && text is "attention" or "repository" or "role" or "named",
            "rename" or "group" => entry is not null && text is not null,
            "pin" or "unpin" => entry is not null && (retry || entry.Pinned != (press.Verb == "pin")),
            "archive" or "unarchive" => entry is not null && (retry || entry.Archived != (press.Verb == "archive")),
            "mute" or "unmute" => entry is not null && (retry || entry.Muted != (press.Verb == "mute")),
            "unread" => entry is not null && (retry || !entry.Unread),
            "seen" => press.Version > 0 && press.Version <= entry?.Position,
            _ => false,
        };
        if (!valid) return null;
        var edit = new NavigationEdit(press.Verb, string.IsNullOrWhiteSpace(text) ? null : text, press.Version, mark);
        return new(WindowAsks.Navigation, press.Row) { Body = JsonSerializer.Serialize(edit, Messages.Json), Key = press.OperationId };
    }
}
