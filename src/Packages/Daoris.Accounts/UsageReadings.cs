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
    DateTimeOffset next;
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
    /// <param name="next">When the runtime tries it again. Where nobody says, that is at its reset or, with none known, at a first probe.</param>
    public void Ended(TurnLimit? limit, DateTimeOffset at, DateTimeOffset? next = null)
    {
        Limit = limit is null ? null : limit with { Resets = limit.Resets?.ToUniversalTime() };
        limitedSince = limit is null ? null : at;
        this.next = limit is null ? default : next ?? limit.Resets ?? LimitRetry.Probe(limit.At);
    }

    /// <summary>What holds it back longest, none while nothing does. A limit always ends: where no reset is known, when the account is tried again.</summary>
    public AccountHold? HoldAt(DateTimeOffset now)
    {
        // A full window with no reset goes by the try the runtime has set after it was read, if a turn has stopped there.
        var holds = Windows.Where(w => w.Quota.Blocks).Select(w => w.Quota.Resets is { } reset ? new AccountHold(reset, true)
            : new(next > w.At ? next : LimitRetry.Probe(w.At), false));
        if (limitedSince.HasValue) holds = holds.Append(new(next, next <= Limit?.Resets + LimitRetry.Skew));
        return holds.Where(h => h.Until > now).MaxBy(h => h.Until);
    }

    public AccountPhase PhaseAt(AccountPhase phase, DateTimeOffset now) =>
        phase is AccountPhase.SignedIn or AccountPhase.Unchecked or AccountPhase.NoSignIn && HoldAt(now) is not null ? AccountPhase.Limited : phase;
}
