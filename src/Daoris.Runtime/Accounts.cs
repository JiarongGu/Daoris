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
    ImmutableDictionary<string, string> Models { get; init; } = ImmutableDictionary<string, string>.Empty;

    internal Reset? For(string? model)
    {
        if (model is null || !Families.TryGetValue(Models.GetValueOrDefault(model, model), out var family)) return Limit;
        return Limit?.Next > family.Next ? Limit : family;
    }

    internal AccountUsage Limited(string? model, string? family, Reset reset) => family is null
        ? this with { Limit = reset }
        : this with { Families = Families.SetItem(family, reset), Models = model is null ? Models : Models.SetItem(model, family) };

    internal AccountUsage Clear(string? model) => this with
    {
        Limit = null, Families = model is null ? Families : Families.Remove(Models.GetValueOrDefault(model, model)),
    };
}

public sealed partial class RuntimeService
{
    readonly SemaphoreSlim accountWrites = new(1, 1);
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

    static bool Measures(SessionFact fact) => fact is SessionFact.Used or SessionFact.AccountUsed or SessionFact.TurnEnded;

    void Measure(Session? before, Session session, SessionFact fact)
    {
        if (!Measures(fact)) return;
        if (session.Runs.LastOrDefault() is not { } run) return;
        var key = (run.Provider, fact is SessionFact.TurnEnded ? session.Limit?.Account ?? run.Cast.Account : run.Cast.Account);
        if (fact is SessionFact.TurnEnded { Reason: not "limited" } end)
        {
            if (end is { Reason: "yielded", Ran: not null, InterruptedBy: null } && accounts.TryGetValue(key, out var prior))
                accounts = accounts.SetItem(key, prior.Clear(run.Cast.Model));
            return;
        }
        var account = accounts.GetValueOrDefault(key) ?? new AccountUsage();
        switch (fact)
        {
            case SessionFact.Used used:
                var last = before!.TurnUsage;
                var totals = new Report.Usage(account.Totals.Input + used.Usage.Input - last.Input, account.Totals.Output + used.Usage.Output - last.Output);
                account = account with { Totals = totals };
                break;
            case SessionFact.AccountUsed reading:
                account = account with { Quota = reading.Quota };
                break;
            case SessionFact.TurnEnded { LimitedAt: { } at }:
                account = account.Limited(run.Cast.Model, session.Limit!.Family, session.Limit.Wait(at));
                break;
        }
        accounts = accounts.SetItem(key, account);
    }
}
