namespace Daoris.Runtime;

public sealed record UsageWindow(Report.Quota Quota, DateTimeOffset At, bool Percent = false);
public sealed record TurnLimit(DateTimeOffset At, DateTimeOffset? Resets);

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

    public void Record(Limit? hit, DateTimeOffset ended, DateTimeOffset at)
    {
        Limit = hit is null ? null : new(ended, hit.Resets?.ToUniversalTime());
        limitedSince = hit is null ? null : at;
    }

    public AccountPhase PhaseAt(AccountPhase phase, DateTimeOffset now)
    {
        bool Active(DateTimeOffset? reset) => reset is null || reset > now;
        return phase is AccountPhase.SignedIn or AccountPhase.Unchecked or AccountPhase.NoSignIn &&
            (limitedSince.HasValue && Active(Limit?.Resets) || Windows.Any(w => w.Quota.Blocks && Active(w.Quota.Resets)))
            ? AccountPhase.Limited : phase;
    }
}
