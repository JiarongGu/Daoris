using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    /// <summary>A lost run has no driver to call and no consumer to release.</summary>
    internal static Step Recover(Session s, IReadOnlyDictionary<string, Session> sessions, long boot = 0)
    {
        // The person can say again what a cut left unconfirmed in a conversation. On a task nobody may be there to do it.
        var unheard = s.Leased && !s.ReadOnly ? s.OpenOffers.Select(s.EntryAt).Where(e => e.KeepsOpen != false).ToArray() : [];
        var interrupted = s.Turning || s.NeedsContinuation || unheard.Length > 0;
        var lost = s.OwnsRun ? Settlement(s, null, new(s.LogicalRun, null)) : Nothing;
        s = lost.After(s);
        if (s.Ended) return lost;
        if (unheard.Length > 0 && s.Result is not null && !s.Continuing)
        {
            lost = ContinueIfNeeded(s, true, lost, unheard);
            s = Session.Fold(s, lost.Written[^1]);
        }
        if (HandBack(s) is { } close) return HandedBack(s, null, [.. lost.Written], close);
        if (s.Parent is { } parent)
        {
            var owner = sessions[parent.Session];
            if (owner.Inactive) return Fail(s, null, ParentFailure(parent), before: [.. lost.Written]);
            if (!owner.Open.ContainsKey(parent.Act)) return Fail(s, null, "the parent act already ended", before: [.. lost.Written]);
        }
        if (s.State == Stopped) return lost;
        // An interrupted reading proves nothing, so Work asks for another. A writer goes on like any conversation: Copies keeps its folder
        // and Work its claim, and nobody else could take either while Daoris was closed.
        if (s.Leased && s.ReadOnly && s.RequestedAt <= boot)
            return Fail(s, null, Protocol.RuntimeProtocol.LeaseEnded, before: [.. lost.Written]);
        if (s.QuestionQueued && s.TakenQuestion?.Work?.Group is not null)
            return Write(s, [.. lost.Written], WaitingOnPerson, []);
        if (s.State is Working or Acting && s.Runs.LastOrDefault()?.Summary is not null)
            return Write(s, [.. lost.Written], s.Waiting.IsEmpty && !s.MakesRoom ? WaitingOnPerson : Starting, []);
        return ContinueIfNeeded(s, interrupted, lost, unheard);
    }
}
