using System.Collections.Immutable;

namespace Daoris.Runtime;

public sealed record AccountUsage
{
    public Report.Usage Totals { get; init; } = new(0, 0);
    public Report.Quota? Quota { get; init; }
    public sealed record Reset(DateTimeOffset? Until, DateTimeOffset Next, Limit Last)
    {
        internal SessionFact.Waiting Waiting(string id, SessionFact.Moved? move = null) =>
            new(id, Last.Account, Until, Until is null, Last.Attempts, Next) { Family = Last.Family, OnReset = move };
    }
    public Reset? Limit { get; init; }
    public DateTimeOffset? LimitedUntil => Limit?.Until ?? Limit?.Next;
    public ImmutableDictionary<string, Reset> Families { get; init; } = ImmutableDictionary<string, Reset>.Empty;
    // Sessions can resume out of commit order. A clear keeps its sequence even when no limit has arrived yet.
    internal long QuotaSeq { get; init; }
    long LimitSeq { get; init; }
    ImmutableDictionary<string, long> FamilySeq { get; init; } = ImmutableDictionary<string, long>.Empty;
    ImmutableDictionary<string, (string? Family, long Seq, long Cleared)> Models { get; init; } =
        ImmutableDictionary<string, (string?, long, long)>.Empty;

    internal Reset? For(string? model)
    {
        if (model is null || !Families.TryGetValue(Models.GetValueOrDefault(model).Family ?? model, out var family)) return Limit;
        return Limit?.Next > family.Next ? Limit : family;
    }

    AccountUsage SetFamily(string name, Reset? reset, long seq) => seq <= FamilySeq.GetValueOrDefault(name) ? this : this with
    {
        FamilySeq = FamilySeq.SetItem(name, seq),
        Families = reset is null ? Families.Remove(name) : Families.SetItem(name, reset),
    };

    internal AccountUsage Limited(string? model, Reset reset, long seq)
    {
        if (reset.Last.Family is not { } family)
            return seq > LimitSeq ? this with { Limit = reset, LimitSeq = seq } : this;
        if (model is null) return SetFamily(family, reset, seq);
        var prior = Models.GetValueOrDefault(model);
        var next = seq > prior.Seq ? this with { Models = Models.SetItem(model, (family, seq, prior.Cleared)) } : this;
        // The yield may have arrived before the report that identifies its family.
        return prior.Cleared > seq && prior.Seq < seq ? next.SetFamily(family, null, prior.Cleared) : next.SetFamily(family, reset, seq);
    }

    internal AccountUsage Clear(string? model, long seq)
    {
        var next = seq > LimitSeq ? this with { Limit = null, LimitSeq = seq } : this;
        if (model is null) return next;
        var known = Models.GetValueOrDefault(model);
        if (seq <= known.Cleared) return next;
        next = next with { Models = Models.SetItem(model, (known.Family, known.Seq, seq)) };
        return next.SetFamily(known.Family ?? model, null, seq);
    }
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
        var hit = session.CurrentLimit;
        var usage = Accounts.GetValueOrDefault((hit.Provider!, hit.Account));
        var reset = hit.Family is null ? usage?.Limit : usage?.Families.GetValueOrDefault(hit.Family);
        return session with { LastLimit = reset?.Last };
    }

    void Measure(Session? before, Session session, SessionFact fact, long seq)
    {
        if (fact is not (SessionFact.Used or SessionFact.AccountUsed or SessionFact.TurnEnded)) return;
        if (session.Runs.LastOrDefault() is not { } run) return;
        var key = (run.Provider, fact is SessionFact.TurnEnded ? session.Limit?.Account ?? run.Cast.Account : run.Cast.Account);
        var account = accounts.GetValueOrDefault(key) ?? new AccountUsage();
        switch (fact)
        {
            case SessionFact.Used used:
                var last = before!.TurnUsage;
                var totals = new Report.Usage(account.Totals.Input + used.Usage.Input - last.Input, account.Totals.Output + used.Usage.Output - last.Output);
                account = account with { Totals = totals };
                break;
            case SessionFact.AccountUsed reading when seq > account.QuotaSeq:
                account = account with { Quota = reading.Quota, QuotaSeq = seq };
                break;
            case SessionFact.TurnEnded { Reason: "limited", LimitedAt: { } at }:
                account = account.Limited(run.Cast.Model, session.Limit!.Wait(at), seq);
                break;
            case SessionFact.TurnEnded { Reason: "yielded", Ran: not null, InterruptedBy: null }:
                account = account.Clear(run.Cast.Model, seq);
                break;
            default: return;
        }
        accounts = accounts.SetItem(key, account);
    }
}
