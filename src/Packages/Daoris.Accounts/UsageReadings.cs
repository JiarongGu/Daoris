namespace Daoris.Runtime;

public sealed record UsageWindow(Report.Quota Quota, DateTimeOffset At, bool Percent = false);
public sealed record TurnLimit(DateTimeOffset At, DateTimeOffset? Resets);

/// <summary>What is known of each account's allowance, whichever way it came: a driver's check, or a run on the account. A check is shown again with every
/// change of the accounts, and counts once.</summary>
public sealed class UsageReadings
{
    readonly Dictionary<AccountScope, AccountReadings> accounts = [];
    IReadOnlyList<ProviderReading> taken = [];

    public AccountReadings? Find(AccountScope scope) => accounts.GetValueOrDefault(scope);
    public AccountReadings Of(AccountScope scope) => accounts.TryGetValue(scope, out var found) ? found : accounts[scope] = new();

    public void Take(IReadOnlyList<ProviderReading> readings)
    {
        foreach (var provider in readings)
        foreach (var account in provider.Accounts)
        {
            if (account.Report.Usage is not { } quotas || account.ReadAt is not { } at) continue;
            var scope = account.Scope(provider.Provider);
            if (taken.FirstOrDefault(p => p.Provider == provider.Provider)?.Accounts.Any(a =>
                a.ReadAt == at && a.Report.Usage == quotas && a.Scope(provider.Provider) == scope) == true) continue;
            foreach (var quota in quotas) Of(scope).Record(quota, at);
        }
        taken = readings;
    }
}

/// <summary>One account's ordered observations. A fresh reading can change readiness.
/// Only a successful turn clears the outcome.</summary>
public sealed class AccountReadings
{
    readonly record struct Window(string? Name);
    readonly Dictionary<Window, UsageWindow> windows = [];
    DateTimeOffset? limitedSince;
    public IEnumerable<UsageWindow> Windows => windows.Values;
    public TurnLimit? Limit { get; private set; }

    public void Record(Report.Quota quota, DateTimeOffset at)
    {
        var name = new Window(quota.Window);
        if (windows.TryGetValue(name, out var prior) && at < prior.At) return;
        windows[name] = new(quota with { Resets = quota.Resets?.ToUniversalTime() }, at);
        if (limitedSince <= at) limitedSince = null;
    }

    /// <summary>A turn on it ended at the provider's limit, or well where there is none.</summary>
    public void Ended(TurnLimit? limit, DateTimeOffset at)
    {
        Limit = limit is null ? null : limit with { Resets = limit.Resets?.ToUniversalTime() };
        limitedSince = limit is null ? null : at;
    }

    public AccountPhase PhaseAt(AccountPhase phase, DateTimeOffset now)
    {
        bool Active(DateTimeOffset? reset) => reset is null || reset > now;
        return phase is AccountPhase.SignedIn or AccountPhase.Unchecked or AccountPhase.NoSignIn &&
            (limitedSince.HasValue && Active(Limit?.Resets) || Windows.Any(w => w.Quota.Blocks && Active(w.Quota.Resets)))
            ? AccountPhase.Limited : phase;
    }
}
