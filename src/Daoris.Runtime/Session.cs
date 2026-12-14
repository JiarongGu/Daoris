using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>What the person reads of a session (note 41), as far as slice 2 goes: it is queued for a run, starting, working, acting on an act it proposed,
/// waiting on the person, done, failed with its reason, or stopped.</summary>
public enum SessionState { Queued, Starting, Working, Acting, WaitingOnPerson, Done, Failed, Stopped }

public sealed record OpenAct(long Seq, SessionFact.ActIntended Intent);

/// <summary>A session as the fold of the facts written about it: its attempt and the consumer configuration opened for it, its role, its place and the cast
/// its start asked, its state and why, whether a run of it is resident, each opening, its entries and those waiting as a turn's input,
/// oldest first, its run, its turn and whether that turn is running, the acts it proposed that have no outcome yet, and the result it handed back.</summary>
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
    public ImmutableList<SessionFact.RunOpened> Runs { get; init; } = [];
    public ImmutableList<Entry> Entries { get; init; } = [];
    public ImmutableList<int> Delivered { get; init; } = [];
    internal ImmutableList<int> Covered { get; init; } = [];
    ImmutableList<int>? BeforeGap { get; init; }
    ImmutableList<int>? BeforeDoor { get; init; }
    internal ImmutableList<int> Offered { get; init; } = [];
    public ImmutableList<int> Waiting { get; init; } = [];
    public int Run { get; init; }
    public int Turn { get; init; }
    public bool Turning { get; init; }
    internal string LastText { get; init; } = "";
    internal bool Idle => State == SessionState.WaitingOnPerson && !Turning && Open.IsEmpty && Offered.IsEmpty;
    internal Report.Ran? Ran { get; init; }
    internal Report.Fill? Live { get; init; }
    internal ImmutableList<string> Fragments { get; init; } = [];
    public ImmutableDictionary<ActId, OpenAct> Open { get; init; } = ImmutableDictionary<ActId, OpenAct>.Empty;
    public string? Result { get; init; }
    public string? Why { get; init; }
    internal string? PendingBrief { get; init; }
    internal string? PendingFailure { get; init; }
    internal long QueuedAt { get; init; }
    internal int Cuts { get; init; }

    /// <summary>A fact folded into the session it is about, the one before it (none before its start). An attempt's opening takes its attempt and its
    /// consumer onto the session already there, which keeps its entries, its runs and its turns, and no result an earlier attempt left pending. The brief,
    /// and a message not given to a running turn, wait as a turn's input. A continue takes up the cut turn ahead of them. A turn keeps what ran and its
    /// unfinished text until its end. An act is open from its intent until its outcome, whose result is an entry and which keeps a hand-back done as the session's result, which it
    /// closes with, or until it is cut off, its note an entry. The state is what `session.state` last told. No other fact moves it.</summary>
    public static Session Fold(Session? was, SessionFact fact, long seq = 0) => (was, fact) switch
    {
        (null, SessionFact.Requested r) => new Session(r.Session)
        {
            Role = r.Role, Place = r.Place, Asked = r.Asked, PendingBrief = r.Brief,
        },
        ({ } s, SessionFact.Opened o) => s with { Attempt = o.Attempt, Consumer = o.Consumer, Result = null, Cuts = 0 },
        ({ } s, SessionFact.Entered e) => s.Enter(e.Entry, e.Turn),
        ({ } s, SessionFact.Taken t) => s.Confirm(t.Entry),
        ({ } s, SessionFact.Deferred d) => s.Defer(d.Entry),
        ({ } s, SessionFact.RunOpened r) => s.Opened(r),
        ({ } s, SessionFact.TurnStarted t) => s with
        {
            Turn = t.Turn, Turning = true, LastText = "", Waiting = s.Waiting.Remove(t.Input), Delivered = s.Delivered.Add(t.Input),
        },
        ({ } s, SessionFact.TurnRan r) => s with { Ran = s.Refine(r.Ran) },
        ({ } s, SessionFact.Filled f) => s with { Live = f.Live },
        ({ } s, SessionFact.Compacted) => s with { Live = null },
        ({ } s, SessionFact.Used or SessionFact.Limited or SessionFact.Malformed) => s,
        ({ } s, SessionFact.Streamed p) => s with { Fragments = s.Fragments.Add(p.Text) },
        ({ } s, SessionFact.ActIntended i) => s with { Open = s.Open.SetItem(i.Act, new(seq, i)) },
        ({ } s, SessionFact.ActEnded o) => s.Settled(o.Act, o.Result, o.End),
        ({ } s, SessionFact.CutOff c) => s.Settled(c.Act, c.Note, null),
        ({ } s, SessionFact.TurnEnded t) => s.Finish(t),
        ({ } s, SessionFact.Closed c) => s with { Result = c.Result, PendingBrief = null, PendingFailure = null },
        ({ } s, SessionFact.RunClosed c) => s.ReturnOffers() with
        {
            Resident = false, Run = c.Run, PendingFailure = c.Failed ?? s.PendingFailure, Live = null,
            Cuts = c.Run > s.Run ? s.Cuts + 1 : s.Cuts,
        },
        ({ } s, SessionFact.Became b) => s with
        {
            State = b.State, Why = b.Why, QueuedAt = b.State == SessionState.Queued ? seq : 0,
            Waiting = b.State == SessionState.Stopped && s.Continuing ? s.Waiting.RemoveAt(0) : s.Waiting,
        },
        _ => throw new InvalidOperationException($"{fact.Kind} needs a session started before it"),
    };

    Session Opened(SessionFact.RunOpened opening)
    {
        var seed = opening.Window.SelectMany(span => span.Numbers()).ToImmutableList();
        return this with
        {
            Resident = true, Run = opening.Run, Runs = Runs.Add(opening), Live = null,
            Covered = opening.Seeded ? seed : opening.How == Opening.Warm ? Covered : [],
            BeforeGap = seed.Count < Delivered.Count ? seed : null,
        };
    }

    Session Confirm(int number)
    {
        var delivered = Delivered.Add(number);
        // A late confirmation can extend a finished turn's prefix, but cannot vouch for intervening entries.
        var contiguous = !Turning && Covered.SequenceEqual(Delivered);
        return this with
        {
            Offered = Offered.Remove(number),
            Delivered = delivered,
            Covered = contiguous ? delivered : Covered,
        };
    }

    Report.Ran Refine(Report.Ran evidence) => evidence with
    {
        Account = evidence.Account ?? Ran?.Account,
        Model = evidence.Model ?? Ran?.Model,
        Effort = evidence.Effort ?? Ran?.Effort,
    };

    Session Finish(SessionFact.TurnEnded end) => (end.Reason == "cut" ? ReturnOffers() : this) with
    {
        Covered = end.Ran is null ? Covered : (end.Reason == "cut" ? BeforeDoor : null) ?? BeforeGap ?? Delivered,
        BeforeDoor = null,
        Turning = false,
        Ran = null,
        Fragments = [],
        Cuts = end.Reason == "cut" ? Cuts + 1 : 0,
        PendingFailure = end.Failed,
    };

    Session ReturnOffers() => Offered.Aggregate(this, (session, number) => session.Defer(number));

    // Misses can arrive out of order, even after the turn ends.
    Session Defer(int number)
    {
        var before = Waiting.FindIndex(n => n > number && Entries[n - 1].Kind == Entry.Message);
        return this with
        {
            Offered = Offered.Remove(number),
            Waiting = before < 0 ? Waiting.Add(number) : Waiting.Insert(before, number),
        };
    }

    Session Enter(Entry entry, int? turn = null)
    {
        var next = this with { Entries = Entries.Add(entry) };
        return (entry.Kind, turn) switch
        {
            (Entry.Message, not null) => next with { Offered = Offered.Add(entry.N) },
            (Entry.Brief or Entry.Message or Entry.Reset or Entry.Question, null) => next with
            {
                Waiting = Waiting.Add(entry.N), PendingBrief = entry.Kind == Entry.Brief ? null : PendingBrief,
            },
            (Entry.Continue, _) => next with { Waiting = Waiting.Insert(0, entry.N) },
            _ => next with
            {
                Delivered = Delivered.Add(entry.N), Fragments = entry.Kind is Entry.Said or Entry.Partial ? [] : Fragments,
                LastText = entry.Kind == Entry.Said ? entry.Text : LastText,
            },
        };
    }

    internal bool Receives(ActId act) => State != SessionState.Stopped && Resident && Turning && act.Run == Run && act.Turn == Turn;

    Session Settled(ActId act, Entry entry, ActEnd? end)
    {
        var intent = Open[act].Intent;
        var call = new Call(intent.Class, intent.Door, intent.Input, end);
        var offered = intent.Door is not null && Receives(act);
        return Enter(entry with { Act = act, Call = call }) with
        {
            Open = Open.Remove(act),
            BeforeDoor = BeforeDoor ?? (offered ? BeforeGap ?? Delivered : null),
            BeforeGap = BeforeGap ?? (end is null || intent.Door is not null && !offered ? Delivered : null),
            Result = end == ActEnd.Done && intent.Door == HandBack ? intent.Input : Result,
        };
    }

    public Window Assemble(Seeding seeding = Seeding.Native) => Window.Assemble(Entries, Delivered, seeding);

    internal SessionFact.TurnEnded EndTurn(string reason, string? detail = null, string? failed = null) =>
        new(Id, Run, Turn, Ran, reason, failed) { Detail = detail };

    internal bool Continuing => !Waiting.IsEmpty && Entries[Waiting[0] - 1].Kind == Entry.Continue;
}
