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
    // A session keeps its work account while queued, parked or running a summary.
    internal ImmutableDictionary<string, Cast> Assignments { get; private init; } = ImmutableDictionary<string, Cast>.Empty;
    public ImmutableDictionary<(string Provider, string? Account), AccountUsage> Accounts { get; private init; }
        = ImmutableDictionary<(string, string?), AccountUsage>.Empty;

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
            Assignments = fact switch
            {
                SessionFact.Closed or SessionFact.Became { State: SessionState.Stopped } => Assignments.Remove(session.Id),
                SessionFact.Opened { Resolved: { } cast } when !session.Ended => Assignments.SetItem(session.Id, cast),
                SessionFact.Moved move => Assignments.SetItem(session.Id, move.To),
                _ => Assignments,
            },
            Writers = Writing(before, session),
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
        if (Accounts.TryGetValue(key, out var previous) && seq <= previous.Sequence) return Accounts;
        if (end is { Reason: "limited", LimitedAt: { } at })
            return Accounts.SetItem(key, new() { Limit = session.Limits.Current!.Wait(at), Sequence = seq });
        if (end is { Reason: "yielded", Ran: not null, InterruptedBy: null })
            return Accounts.SetItem(key, new() { Sequence = seq });
        return Accounts;
    }
}
