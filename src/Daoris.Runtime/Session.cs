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

    /// <summary>A fact folded into the session it is about, the one before it (none before it opened). An act's outcome keeps a hand-back done as the
    /// session's result, which it closes with at its turn's end; a turn that ends with nothing handed back waits on the person.</summary>
    public static Session Fold(Session? was, SessionFact fact) => (was, fact) switch
    {
        (_, SessionFact.Opened o) => new(o.Session, o.Attempt, o.Consumer, SessionState.Starting, false, [], 0, 0, ImmutableDictionary<string, SessionFact.ActIntended>.Empty, null),
        ({ } s, SessionFact.Entered e) => s with { Entries = s.Entries.Add(e.Entry) },
        ({ } s, SessionFact.RunOpened r) => s with { Resident = true, Run = r.Run },
        ({ } s, SessionFact.TurnStarted t) => s with { State = SessionState.Working, Turn = t.Turn },
        ({ } s, SessionFact.ActIntended i) => s with { State = SessionState.Acting, Open = s.Open.SetItem(i.Act, i) },
        ({ } s, SessionFact.ActEnded o) => s with
        {
            State = SessionState.Working, Open = s.Open.Remove(o.Act),
            Result = o.End == ActEnd.Done && s.Open[o.Act] is { Door: HandBack } act ? act.Input : s.Result,
        },
        ({ } s, SessionFact.TurnEnded) => s.Result is null ? s with { State = SessionState.WaitingOnPerson } : s,
        ({ } s, SessionFact.Closed c) => s with { State = SessionState.Done, Result = c.Result },
        ({ } s, SessionFact.RunClosed) => s with { Resident = false },
        _ => throw new InvalidOperationException($"{fact.Kind} is folded only into a session opened before it"),
    };
}
