using System.Collections.Immutable;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

/// <summary>What the person asks of a session (note 41): a message said to it, its running turn interrupted, the session stopped, or a stopped one resumed.
/// </summary>
public abstract record Verb
{
    public sealed record Say(string Text) : Verb;
    public sealed record Interrupt : Verb;
    public sealed record Stop : Verb;
    public sealed record Resume : Verb;
}

/// <summary>The sessions' state machine (note 41): what a verb or a report does to a session in its state. A report comes as the fact the runtime makes of it:
/// a run opened, an entry, an act's intent or outcome, a turn's end, a run closed. The step is the facts written, in their order, with the session's next
/// state last where it changes, as `session.state`, the one fact the fold reads the state from; or, for a verb the state does not allow, the sentence it is
/// refused with.</summary>
public static class Machine
{
    public sealed record Step(ImmutableArray<SessionFact> Written, string? Refused = null);

    /// <summary>The step a verb or a fact comes to. A message said is an entry: given to the running turn where <paramref name="midTurn"/>, its run's card,
    /// says it takes one, otherwise waiting as a turn's input, and starting one where the session waits on the person. An interrupt asks the running turn to
    /// end, and writes nothing until it has; a stop is decided at once, the session stopped while its run closes; a resume is carried out by preparing the next
    /// attempt.</summary>
    public static Step On(Session? s, object happened, bool midTurn = false) => (s, happened) switch
    {
        (null, _) => new([], "it names no session of the runtime's"),
        ({ State: Done }, Verb) => new([], "it is done"),
        ({ State: Failed }, Verb) => new([], "it failed"),
        ({ State: Stopped }, Verb.Resume) => new([]),
        (_, Verb.Resume) => new([], "it is not stopped"),
        ({ State: Stopped }, Verb) => new([], "it is stopped"),
        (_, Verb.Say say) => Then(s, new SessionFact.Entered(s.Id, new Entry(s.Entries.Count + 1, Entry.Message, say.Text), midTurn && Turning(s) ? s.Turn : null)),
        (_, Verb.Interrupt) => Turning(s) ? new([]) : new([], "no turn of it is running"),
        (_, Verb.Stop) => new([new SessionFact.Became(s.Id, Stopped)]),
        (_, SessionFact fact) => Then(s, fact),
        _ => throw new ArgumentException($"{happened} is neither a verb nor a fact", nameof(happened)),
    };

    /// <summary>A fact, then what follows from it: a turn that ends with a result handed back closes the session; a session between turns, its run opened or
    /// its turn ended or a message said while it waits, starts its next turn from its oldest input waiting, or waits on the person; a stopped one starts
    /// nothing.</summary>
    static Step Then(Session s, SessionFact fact)
    {
        var after = Session.Fold(s, fact);
        (SessionState Next, SessionFact? Follows) then = (s.State, fact) switch
        {
            (Stopped, _) => (Stopped, null),
            (_, SessionFact.ActIntended) => (Acting, null),
            (_, SessionFact.ActEnded) => (Working, null),
            (_, SessionFact.TurnEnded) when after.Result is { } result => (Done, new SessionFact.Closed(s.Id, result)),
            (_, SessionFact.RunOpened or SessionFact.TurnEnded) or (WaitingOnPerson, SessionFact.Entered) => after.Waiting.IsEmpty ? (WaitingOnPerson, null)
                : (Working, new SessionFact.TurnStarted(s.Id, after.Run, after.Turn + 1, after.Waiting[0])),
            _ => (s.State, null),
        };
        return new([.. new[] { fact, then.Follows, then.Next == s.State ? null : new SessionFact.Became(s.Id, then.Next) }.OfType<SessionFact>()]);
    }

    static bool Turning(Session s) => s.State is Working or Acting;
}
