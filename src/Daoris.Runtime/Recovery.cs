using Daoris.Kernel;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    internal static Message Recovered(Session s, Message verb) => s.State == Stopped && (verb.Kind == RuntimeService.Stop
        || verb.Kind == RuntimeService.ChangeLimit && s.Limits.Changed && s.Limits.OnLimit is { } recorded
            && RuntimeService.ReadSteps(verb) is { } requested && recorded.SequenceEqual(requested))
        ? new(RuntimeService.CarriedOut, s.Id) : RuntimeService.Refusal(verb, "the runtime stopped before completing it");

    /// <summary>A lost run has no driver to call and no consumer to release.</summary>
    internal static Step Recover(Session s, IReadOnlyDictionary<string, Session> sessions)
    {
        var interrupted = s.Turning || s.NeedsContinuation;
        var run = s.Launches.IsEmpty ? s.Run : s.Launches[^1].Fact.Run;
        var lost = Settlement(s, null, new(run, null));
        s = lost.After(s);
        if (s.State == Stopping) return Moved(s, Stopped);
        if (s.Ended) return lost;
        if (HandBack(s) is { } close) return HandedBack(s, null, [.. lost.Written], close);
        if (s.Parent is { } parent)
        {
            var owner = sessions[parent.Session];
            if (owner.Inactive) return Fail(s, null, ParentFailure(parent), before: [.. lost.Written]);
            if (!owner.Open.ContainsKey(parent.Act)) return Fail(s, null, "the parent act already ended", before: [.. lost.Written]);
        }
        if (s.State == Stopped) return lost;
        if (s.TakenQuestion is { Work.Group: not null } offer && s.Waiting.Contains(offer.Entry.N))
            return Write(s, [.. lost.Written], WaitingOnPerson, []);
        if (s.State is Working or Acting && s.Runs.LastOrDefault()?.Summary is not null)
            return Write(s, [.. lost.Written], s.Waiting.IsEmpty ? WaitingOnPerson : Starting, []);
        return interrupted && !s.Continuing ? new([.. lost.Written, Continue(s)], []) : lost;
    }
}
