using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    /// <summary>A lost run has no driver to call and no consumer to release.</summary>
    internal static Step Recover(Session s, IReadOnlyDictionary<string, Session> sessions, long boot = 0)
    {
        var interrupted = s.Turning || s.NeedsContinuation;
        var lost = s.OwnsRun ? Settlement(s, null, new(s.LogicalRun, null)) : Nothing;
        s = lost.After(s);
        if (s.Ended) return lost;
        if (HandBack(s) is { } close) return HandedBack(s, null, [.. lost.Written], close);
        if (s.Parent is { } parent)
        {
            var owner = sessions[parent.Session];
            if (owner.Inactive) return Fail(s, null, ParentFailure(parent), before: [.. lost.Written]);
            if (!owner.Open.ContainsKey(parent.Act)) return Fail(s, null, "the parent act already ended", before: [.. lost.Written]);
        }
        if (s.State == Stopped) return lost;
        if (s.Leased && s.RequestedAt <= boot && !Waits(s, interrupted))
            return Fail(s, null, Protocol.RuntimeProtocol.LeaseEnded, before: [.. lost.Written]);
        if (s.TakenQuestion is { Work.Group: not null } offer && s.Waiting.Contains(offer.Entry.N))
            return Write(s, [.. lost.Written], WaitingOnPerson, []);
        if (s.State is Working or Acting && s.Runs.LastOrDefault()?.Summary is not null)
            return Write(s, [.. lost.Written], s.Waiting.IsEmpty ? WaitingOnPerson : Starting, []);
        return ContinueIfNeeded(s, interrupted, lost);
    }

    // Copies keeps the task's folder and Work keeps its holder. After a completed turn, that writer
    // can wait for the next message without a run. Work still replaces interrupted writers and readers.
    static bool Waits(Session s, bool interrupted) => !interrupted && !s.ReadOnly && s.Parent is null
        && s.EndReason == "yielded" && s.Listening && s.Idle && !s.HasChildren && s.Waiting.IsEmpty
        && s.TakenQuestion is null && s.Questions.IsEmpty && s.Limits.Wait is null
        // Losing the run can settle an outstanding steer as unconfirmed. Work has the person's words for the next writer.
        && !s.Offers.Values.Any(offer => offer.Outcome == OfferOutcome.Unconfirmed);
}
