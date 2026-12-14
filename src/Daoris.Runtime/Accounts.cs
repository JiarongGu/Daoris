using System.Collections.Immutable;

namespace Daoris.Runtime;

public sealed record AccountUsage
{
    public Report.Usage Totals { get; init; } = new(0, 0);
    public Report.Quota? Quota { get; init; }
    public sealed record Reset(DateTimeOffset? Until, DateTimeOffset Next);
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
}

public sealed partial class RuntimeService
{
    ImmutableDictionary<(string Provider, string? Account), AccountUsage> accounts = ImmutableDictionary<(string, string?), AccountUsage>.Empty;

    public IReadOnlyDictionary<(string Provider, string? Account), AccountUsage> Accounts
    {
        get { lock (gate) return accounts; }
    }

    void Measure(Session? before, Session session, SessionFact fact)
    {
        if (fact is not (SessionFact.Used or SessionFact.AccountUsed or SessionFact.Limited or SessionFact.TurnEnded { Reason: "limited" })) return;
        if (session.Runs.LastOrDefault() is not { } run) return;
        var key = (run.Provider, fact switch
        {
            SessionFact.Limited or SessionFact.TurnEnded => session.Limit?.Account,
            _ => run.Cast.Account,
        });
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
            case SessionFact.Limited { Resets: { } until } hit:
                account = account.Limited(run.Cast.Model, hit.Family, new(until, until.AddSeconds(5)));
                break;
            case SessionFact.TurnEnded { LimitedAt: { } at }:
                var wait = session.Limit!.Wait(session.Id, at);
                account = account.Limited(run.Cast.Model, session.Limit.Family, new(wait.Until, wait.Next));
                break;
        }
        accounts = accounts.SetItem(key, account);
    }
}
