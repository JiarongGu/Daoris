using System.Collections.Immutable;

namespace Daoris.Runtime;

/// <summary>What the person reads of a session (note 41), as far as slice 1 goes: it is starting, working, acting on an act it proposed, waiting on the
/// person after a turn that yielded with nothing handed back, or done.</summary>
public enum SessionState { Starting, Working, Acting, WaitingOnPerson, Done }

/// <summary>A session as the fold of the facts written about it: its attempt and the consumer configuration opened for it, its state, whether a run of it is
/// resident, its entries, its run and its turn, the acts it proposed that have no outcome yet, and the result it handed back.</summary>
public sealed record Session(string Id, int Attempt, long Consumer, SessionState State, bool Resident, ImmutableList<Entry> Entries, int Run, int Turn,
    ImmutableDictionary<string, SessionFact.ActIntended> Open, string? Result)
{
    /// <summary>The door by which a session ends, handing back its result.</summary>
    public const string HandBack = "hand_back";

    public static Session Fold(Session? was, SessionFact fact) => throw new NotImplementedException();
}
