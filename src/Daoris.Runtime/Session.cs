using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>What the person reads of a session (note 41), as far as slice 2 goes: it is queued for a run, starting, working, acting on an act it proposed,
/// waiting on the person, done, failed with its reason, or stopped.</summary>
public enum SessionState { Queued, Starting, Working, Acting, WaitingOnPerson, Done, Failed, Stopped }

/// <summary>A session as the fold of the facts written about it: its attempt and the consumer configuration opened for it, its role, its place and the cast
/// its start asked, its state, whether a run of it is resident and the mark its run was opened with, its entries, its run and its turn, the acts it proposed
/// that have no outcome yet, the result it handed back, and why it failed.</summary>
public sealed record Session(string Id)
{
    /// <summary>The door by which a session ends, handing back its result.</summary>
    public const string HandBack = "hand_back";

    public int Attempt { get; init; }
    public long Consumer { get; init; }
    public string Role { get; init; } = "";
    public Place Place { get; init; } = new();
    public Cast? Asked { get; init; }
    public SessionState State { get; init; }
    public bool Resident { get; init; }
    public string? Mark { get; init; }
    public ImmutableList<Entry> Entries { get; init; } = [];
    public ImmutableList<int> Waiting { get; init; } = [];
    public int Run { get; init; }
    public int Turn { get; init; }
    public ImmutableDictionary<string, SessionFact.ActIntended> Open { get; init; } = ImmutableDictionary<string, SessionFact.ActIntended>.Empty;
    public string? Result { get; init; }
    public string? Why { get; init; }

    /// <summary>A fact folded into the session it is about, the one before it (none before it opened). A later attempt's opening takes its attempt and its
    /// consumer onto the session already there, which keeps its entries, its runs and its turns. An act's outcome keeps a hand-back done as the session's
    /// result, which it closes with at its turn's end; a turn that ends with nothing handed back waits on the person. A session that fails is closed with
    /// its reason, one that never opened (its prepare refused) among them.</summary>
    public static Session Fold(Session? was, SessionFact fact) => (was, fact) switch
    {
        (_, SessionFact.Opened o) => (was ?? new(o.Session)) with
        {
            Attempt = o.Attempt, Consumer = o.Consumer, Role = o.Role, Place = o.Place, Asked = o.Asked, State = SessionState.Starting,
        },
        ({ } s, SessionFact.Entered e) => s with { Entries = s.Entries.Add(e.Entry) },
        ({ } s, SessionFact.RunOpened r) => s with { Resident = true, Run = r.Run, Mark = r.Mark },
        ({ } s, SessionFact.TurnStarted t) => s with { State = SessionState.Working, Turn = t.Turn },
        ({ } s, SessionFact.ActIntended i) => s with { State = SessionState.Acting, Open = s.Open.SetItem(i.Act, i) },
        ({ } s, SessionFact.ActEnded o) => s with
        {
            State = SessionState.Working, Open = s.Open.Remove(o.Act),
            Result = o.End == ActEnd.Done && s.Open[o.Act] is { Door: HandBack } act ? act.Input : s.Result,
        },
        ({ } s, SessionFact.TurnEnded) => s.Result is null ? s with { State = SessionState.WaitingOnPerson } : s,
        (_, SessionFact.Closed c) => (was ?? new(c.Session)) with
        {
            State = c.Failed is null ? SessionState.Done : SessionState.Failed, Result = c.Result, Why = c.Failed,
        },
        ({ } s, SessionFact.RunClosed) => s with { Resident = false },
        _ => throw new InvalidOperationException($"{fact.Kind} is folded only into a session opened before it"),
    };
}
