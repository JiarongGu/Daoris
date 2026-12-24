using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>The sessions held for the person's permission, folded from the cards and their endings.
/// The session's own facts cannot tell it: a held act looks like one still at work (note 77).</summary>
public sealed class OpenCards
{
    public static readonly string[] Watched = [ConfigurationService.Ask, Kinds.RequestClosed];

    readonly Dictionary<long, (string Session, DateTimeOffset At, string? Act)> open = [];
    readonly Dictionary<string, DateTimeOffset> closed = [];
    readonly HashSet<(string Session, string? Act)> waiting = [];

    /// <summary>The session whose cards changed, if one did.</summary>
    public string? Fold(Stored row)
    {
        if (row.Message.Kind == ConfigurationService.Ask)
        {
            if (WindowCard.Read(row.Message) is not { Session: { } asking } asked) return null;
            open[row.Seq] = (asking, row.At, asked.Act);
            waiting.Add((asking, asked.Act));
            return asking;
        }
        if (row.Message.Kind != Kinds.RequestClosed || row.Message.Re is not { } card || !open.Remove(card, out var held)) return null;
        closed[held.Session] = row.At;
        // An ending without an answer carries the kernel's word in its body.
        if (row.Message.Body.Length == 0) waiting.Remove((held.Session, held.Act));
        return held.Session;
    }

    /// <summary>Since when the person has been asked about an act of the session, while one is still held.</summary>
    public DateTimeOffset? AskedAt(string session)
    {
        DateTimeOffset? first = null;
        foreach (var (holder, at, _) in open.Values)
            if (holder == session && !(at >= first)) first = at;
        return first;
    }

    /// <summary>Whether an act of the session was put to the person and has had no answer. Its card may have ended since, with the run or at a
    /// restart, and then it was never let begin.</summary>
    public bool Waits(string session, string act) => waiting.Contains((session, act));

    /// <summary>When the session's last card ended. An allowed act starts from there.</summary>
    public DateTimeOffset? ClosedAt(string session) => closed.TryGetValue(session, out var at) ? at : null;
}
