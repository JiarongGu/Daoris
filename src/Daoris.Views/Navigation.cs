using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>Positions belong to the session's record. Painting a room reading or changing a
/// preference can advance a row version without advancing what the person has read.</summary>
public sealed record SessionNavigation(long Position = 0, long Seen = 0, long? Completed = null, long? Marked = null,
    bool Pinned = false, bool Muted = false, string? Name = null, string? Group = null)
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

/// <summary>Keep each press independent. A rename made on an old picture must never undo a pin
/// or acknowledge a newer completion. Only an explicit visit can spend the manual mark it saw.</summary>
sealed record NavigationEdit(string Verb, string? Text, long Position, long? Mark)
{
    public static Message? From(PressRequest press, SessionNavigation? session)
    {
        var text = press.Field("text");
        long? mark = press.Value("mark") is { ValueKind: JsonValueKind.Number } m && m.TryGetInt64(out var n) ? n : null;
        var valid = press.Verb switch
        {
            "select" => session is not null || press.Row is "home" or "settings",
            "groupBy" => press.Row == "sessions" && text is "attention" or "repository" or "role" or "named",
            "rename" or "group" => session is not null && text is not null,
            "pin" or "unpin" or "mute" or "unmute" or "unread" => session is not null,
            "seen" => press.Version > 0 && press.Version <= session?.Position,
            _ => false,
        };
        if (!valid) return null;
        var edit = new NavigationEdit(press.Verb, string.IsNullOrWhiteSpace(text) ? null : text, press.Version, mark);
        return new(WindowAsks.Navigation, press.Row) { Body = JsonSerializer.Serialize(edit, Messages.Json), Key = press.OperationId };
    }
}
