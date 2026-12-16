using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

public sealed record AccountUsage
{
    public sealed record Reset(DateTimeOffset? Until, DateTimeOffset Next, Limit Last)
    {
        internal SessionFact.Waiting Waiting(string id, SessionFact.Moved? move = null) =>
            new(id, Last.Account, Until, Until is null, Last.Attempts, Next) { OnReset = move };
    }
    public Reset? Limit { get; init; }
    public DateTimeOffset? LimitedUntil => Limit?.Until ?? Limit?.Next;
    // Sessions can resume out of commit order, even when a clear arrives before the limit.
    internal long Sequence { get; init; }
    // An unrelated turn can commit before every waiter has consumed the probe's answer.
    internal sealed record Answer(long Sequence, Reset? Limit);
    internal Answer? Probe { get; init; }
}

/// <summary>The whole immutable fold of the session record. A helper's start also changes its parent,
/// and a limit belongs to an account across sessions. Feed the facts in watch order, keeping the
/// original record sequence for references and for account readings.</summary>
public sealed record SessionTable
{
    // A root can stop before its last descendant settles. Count the tree until then.
    internal readonly record struct Writer(string Root, int Members);
    internal ImmutableDictionary<string, Writer> Writers { get; init; }

    public SessionTable(StringComparer folders) => Writers = ImmutableDictionary.Create<string, Writer>(folders);

    public ImmutableDictionary<string, Session> Sessions { get; private init; } = ImmutableDictionary<string, Session>.Empty;
    // An opening can precede a resume or just settle a stopped session's outstanding door.
    // Only active work counts. A reservation replaces that session's count until commit.
    ImmutableDictionary<string, Cast> Work { get; init; } = ImmutableDictionary<string, Cast>.Empty;
    ImmutableDictionary<string, Cast> Reserved { get; init; } = ImmutableDictionary<string, Cast>.Empty;
    internal ImmutableDictionary<string, Cast> Assignments =>
        Work.RemoveRange(Work.Keys.Where(id => Sessions[id].Inactive)).SetItems(Reserved);

    internal SessionTable Reserve(string id, Cast cast, bool resume) => Sessions[id].Inactive && !resume
        ? this : this with { Reserved = Reserved.SetItem(id, cast) };
    internal SessionTable Release(string id) => Reserved.ContainsKey(id) ? this with { Reserved = Reserved.Remove(id) } : this;

    internal ImmutableDictionary<string, (string Provider, string? Account)> Probes { get; init; }
        = ImmutableDictionary<string, (string, string?)>.Empty;
    public ImmutableDictionary<(string Provider, string? Account), AccountUsage> Accounts { get; private init; }
        = ImmutableDictionary<(string, string?), AccountUsage>.Empty;

    internal AccountUsage.Answer? ProbeAnswer(Session s) => Accounts.GetValueOrDefault(s.Limits.WaitingOn)?.Probe is { } answer
        && answer.Sequence > s.Limits.WaitSequence ? answer : null;

    public SessionTable Fold(SessionFact fact, long seq)
    {
        var sessions = Sessions;
        if (fact is SessionFact.Requested { Parent: { } parent })
            sessions = sessions.SetItem(parent.Session, Session.Fold(sessions[parent.Session], fact, seq));
        var before = sessions.GetValueOrDefault(fact.Session);
        if (fact is SessionFact.TurnEnded { Reason: "limited" }) before = BeforeEnd(before!);
        var session = Session.Fold(before, fact, seq);
        return this with
        {
            Sessions = sessions.SetItem(fact.Session, session),
            Reserved = fact is SessionFact.Opened or SessionFact.Moved or SessionFact.Closed ? Reserved.Remove(session.Id) : Reserved,
            Work = fact switch
            {
                SessionFact.Closed => Work.Remove(session.Id),
                SessionFact.Became when session.Inactive => Work.Remove(session.Id),
                SessionFact.Opened { Resolved: { } cast } when !session.Ended => Work.SetItem(session.Id, cast),
                SessionFact.Moved move => Work.SetItem(session.Id, move.To),
                _ => Work,
            },
            Writers = Writing(before, session),
            Probes = fact switch
            {
                // A shared wake links to the answering turn. Only the original reset owns the probe.
                SessionFact.Entered { Entry.Kind: Entry.Reset, Re: null } => Probes.SetItem(session.Id,
                    session.Limits.Moving is { } move ? (move.To.Provider!, move.To.Account) : session.Limits.WaitingOn),
                SessionFact.TurnEnded when !session.Summarising => Probes.Remove(session.Id),
                SessionFact.Closed or SessionFact.Became { State: SessionState.Stopped } => Probes.Remove(session.Id),
                _ => Probes,
            },
            Accounts = fact is SessionFact.TurnEnded end ? Measure(session, end, seq) : Accounts,
        };
    }

    ImmutableDictionary<string, Writer> Writing(Session? before, Session after)
    {
        static bool Writes(Session? s) => s is { Ended: false } && (s.Parent is not null || s.State != SessionState.Stopped);
        if (Writes(before) == Writes(after)) return Writers;
        var folder = after.Folder;
        var writer = Writers.GetValueOrDefault(folder, new Writer(after.Id, 0));
        var count = writer.Members + (Writes(after) ? 1 : -1);
        return count == 0 ? Writers.Remove(folder) : Writers.SetItem(folder, writer with { Members = count });
    }

    // Project the pending end and replay the committed end from the same scope's history.
    internal Session BeforeEnd(Session session)
    {
        var hit = session.Limits.AtEnd;
        var usage = Accounts.GetValueOrDefault((hit.Provider!, hit.Account));
        return session with { Limits = session.Limits with { Last = usage?.Limit?.Last } };
    }

    ImmutableDictionary<(string, string?), AccountUsage> Measure(Session session, SessionFact.TurnEnded end, long seq)
    {
        if (session.Runs.LastOrDefault() is not { } run) return Accounts;
        var key = (run.Provider, session.Limits.Current?.Account ?? run.Cast.Account);
        var probing = Probes.TryGetValue(session.Id, out var scope) && !session.Summarising;
        if (probing && end.Reason == "yielded") key = scope;
        AccountUsage.Reset? limit = null;
        if (end is { Reason: "limited", LimitedAt: { } at }) limit = session.Limits.Current!.Wait(at);
        else if (end is not { Reason: "yielded", Ran: not null, InterruptedBy: null }) return Accounts;
        var usage = Accounts.GetValueOrDefault(key) ?? new AccountUsage();
        if (seq > usage.Sequence) usage = usage with { Limit = limit, Sequence = seq };
        if (probing && scope == key && seq > (usage.Probe?.Sequence ?? 0))
            usage = usage with { Probe = new(seq, limit) };
        return Accounts.SetItem(key, usage);
    }
}
