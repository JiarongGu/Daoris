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

    /// <summary>The last fact is already folded. Finish only what it left unwritten. A lost run has no driver to call and no consumer to release.</summary>
    static Step Recover(Session s, SessionFact last)
    {
        var written = ImmutableArray.CreateBuilder<SessionFact>();
        void Add(SessionFact fact)
        {
            written.Add(fact);
            s = Session.Fold(s, fact);
        }

        if (s.Attempt > 0)
            foreach (var entry in FirstEntries(s)) Add(entry);
        var state = last switch
        {
            _ when s.Close is { } recorded => recorded.Fact.Failed is null ? Done : Failed,
            _ when s.Summarising && s.State is not (Stopped or Done or Failed) => s.Waiting.IsEmpty ? WaitingOnPerson : Starting,
            SessionFact.Opened => PreparedState(s),
            SessionFact.Entered { Entry.Kind: Entry.Instructions or Entry.Brief } => Starting,
            SessionFact.TurnStarted => Working,
            SessionFact.ActIntended or SessionFact.ActEnded => Acted(s),
            SessionFact.RunOpened or SessionFact.TurnEnded or SessionFact.CutOff or SessionFact.RunClosed or SessionFact.Trimmed
                when !s.Turning && s.Cuts == 0 && s.PendingFailure is null && HandBack(s) is null && s.State is not (Stopped or Done or Failed)
                    && (s.Resident || s.State is Working or Acting)
                => s.Waiting.IsEmpty ? WaitingOnPerson : Starting,
            _ => s.State,
        };
        if (state != s.State) Add(new SessionFact.Became(s.Id, state, s.Close?.Fact.Failed));
        foreach (var fact in Closed(s, new SessionFact.RunClosed(s.Id, s.Run, "lost"), doors: true)) Add(fact);
        var settlement = s.PendingFailure is { } why ? new SessionFact.Closed(s.Id, Failed: why) : HandBack(s);
        if (!s.Ended && settlement is { } close)
        {
            Add(close);
            Add(new SessionFact.Became(s.Id, close.Failed is null ? Done : Failed, close.Failed));
        }
        else if (s.TakenQuestion.HasValue && s.State is not (Stopped or Done or Failed))
            Add(new SessionFact.Became(s.Id, WaitingOnPerson));

        if (s.State is Stopped or Done or Failed || s.Listening && !s.NeedsConsumer)
            return new(written.ToImmutable(), []);
        if ((s.State is Working or Acting || s.Cuts > 0) && !s.Continuing) Add(Continue(s));
        return new(written.ToImmutable(), [Prepare(s)]);
    }
}
