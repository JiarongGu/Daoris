using System.Collections.Immutable;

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

public sealed partial class RuntimeService
{
    ImmutableDictionary<(string Provider, string? Account), AccountUsage> accounts = ImmutableDictionary<(string, string?), AccountUsage>.Empty;

    public IReadOnlyDictionary<(string Provider, string? Account), AccountUsage> Accounts
    {
        get { lock (gate) return accounts; }
    }

    // Project the pending end and replay the committed end from the same scope's history.
    Session BeforeEnd(Session session)
    {
        var hit = session.Limits.AtEnd(session.Runs.LastOrDefault());
        var usage = Accounts.GetValueOrDefault((hit.Provider!, hit.Account));
        return session with { Limits = session.Limits with { Last = usage?.Limit?.Last } };
    }

    void Measure(Session session, SessionFact.TurnEnded end, long seq)
    {
        if (session.Runs.LastOrDefault() is not { } run) return;
        var key = (run.Provider, session.Limits.Current?.Account ?? run.Cast.Account);
        if (accounts.TryGetValue(key, out var previous) && seq <= previous.Sequence) return;
        if (end is { Reason: "limited", LimitedAt: { } at })
            accounts = accounts.SetItem(key, new() { Limit = session.Limits.Current!.Wait(at), Sequence = seq });
        else if (end is { Reason: "yielded", Ran: not null, InterruptedBy: null })
            accounts = accounts.SetItem(key, new() { Sequence = seq });
    }
}
