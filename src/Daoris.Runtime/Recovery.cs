using System.Collections.Immutable;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    internal static Input? RecoverParent(Session s, IReadOnlyDictionary<string, Session> sessions)
    {
        if (s.Parent is not { } parent) return null;
        var owner = sessions[parent.Session];
        if (owner.State is Stopped or Done or Failed) return new Input.ParentEnded();
        return owner.Open.ContainsKey(parent.Act) ? null : new Input.Failed("the parent act already ended");
    }

    /// <summary>A lost run has no driver to call and no consumer to release.</summary>
    internal static Step Recover(Session s)
    {
        var written = ImmutableArray.CreateBuilder<SessionFact>();
        void Add(SessionFact fact)
        {
            written.Add(fact);
            s = Session.Fold(s, fact);
        }

        if (s.State is Working or Acting && (s.Summarising || !s.Turning && s.Cuts == 0 && HandBack(s) is null))
            Add(new SessionFact.Became(s.Id, s.Close is { } end ? end.Fact.Failed is null ? Done : Failed : s.Waiting.IsEmpty ? WaitingOnPerson : Starting));
        foreach (var fact in Closed(s, new SessionFact.RunClosed(s.Id, s.Run, "lost"), doors: true)) Add(fact);
        if (HandBack(s) is { } close)
        {
            Add(close);
            Add(new SessionFact.Became(s.Id, close.Failed is null ? Done : Failed, close.Failed));
        }
        else if (s.TakenQuestion.HasValue && s.State is not (Stopped or Done or Failed))
            Add(new SessionFact.Became(s.Id, WaitingOnPerson));

        if (s.State is Stopped or Done or Failed || s.Listening && !s.NeedsConsumer && !s.Busy)
            return new(written.ToImmutable(), []);
        if ((s.State is Working or Acting || s.Cuts > 0) && !s.Continuing) Add(Continue(s));
        return new(written.ToImmutable(), [Prepare(s)]);
    }
}
