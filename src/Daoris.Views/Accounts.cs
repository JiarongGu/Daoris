using Daoris.Runtime;

namespace Daoris.Views;

public sealed record ModelChoice(string Name, Words? Unavailable);
public sealed record UsageWindow(Report.Quota Quota, DateTimeOffset At, bool Percent = false);
public sealed record AccountView(string Name, bool Enabled, AccountPhase Phase, string? Identity, bool Ready,
    IReadOnlyList<ModelChoice> Models, bool Discovered, IReadOnlyList<UsageWindow> Usage, string? Operation,
    SignInPrompt? Prompt, Words? Problem, DateTimeOffset? ReadAt, DateTimeOffset? Expires)
{
    public bool Busy => Operation is not null;
    public bool CanConnect => Problem?.Key is not ("accounts.noHome" or "accounts.noDriver");
}
public sealed record ProviderView(string Provider, string? HomeVariable, IReadOnlyList<AccountView> Accounts,
    IReadOnlyList<ModelChoice> Models, bool Discovered);

/// <summary>Join transient driver reports with the window's ordered account.usage facts.
/// The same row follows every place, including sessions without their transcript open.</summary>
sealed class AccountRows(TimeProvider clock, Action wake) : IDisposable
{
    IReadOnlyList<ProviderReading>? providers;
    readonly Dictionary<(string Provider, string Account), Dictionary<(string? Window, bool End), UsageWindow>> usage = [];
    ITimer? timer;
    public Row? Row { get; private set; }

    public void Dispose() => timer?.Dispose();

    public void Apply(Session session, SessionFact fact, DateTimeOffset at)
    {
        if (session.Runs.LastOrDefault() is not { } run) return;
        if (fact is SessionFact.AccountUsed used && used.Run == run.Run && (used.Account ?? run.Cast.Account) is { } name)
            Record(run.Provider, name, used.Quota, at);
        else if (fact is SessionFact.TurnEnded { Reason: "limited" } &&
            session.Limits.Current is { Provider: { } provider, Account: { } account } limit)
            Record(provider, account, new("rejected", limit.Resets), at, end: true);
        else if (fact is SessionFact.TurnEnded { Reason: "yielded", InterruptedBy: null, Ran: { } ran } &&
            (ran.Account ?? run.Cast.Account) is { } active && usage.TryGetValue((ran.Provider ?? run.Provider, active), out var windows))
            windows.Remove((null, true));
        else return;
        Refresh();
    }

    static bool Blocks(Report.Quota quota) =>
        quota is { Status: "rejected", Overage: not ("allowed" or "allowed_warning") };

    void Record(string provider, string account, Report.Quota quota, DateTimeOffset at, bool end = false)
    {
        var key = (provider, account);
        if (!usage.TryGetValue(key, out var windows)) usage[key] = windows = [];
        // A limited turn can supply a reset on its own, or confirm a window we already have.
        if (end && windows.Values.Any(w => Blocks(w.Quota) && w.Quota.Resets == quota.Resets)) return;
        var name = (quota.Window, end);
        if (!end && windows.TryGetValue((null, true), out var stop) && stop.At <= at) windows.Remove((null, true));
        if (!windows.TryGetValue(name, out var prior) || at >= prior.At) windows[name] = new(quota, at);
    }

    public void Update(IReadOnlyList<ProviderReading> readings)
    {
        var prior = providers?.SelectMany(p => p.Accounts.Select(a => (Key: (p.Provider, a.Name), Reading: a)))
            .ToDictionary(a => a.Key, a => a.Reading) ?? [];
        foreach (var provider in readings)
        foreach (var account in provider.Accounts)
        {
            var key = (provider.Provider, account.Name);
            prior.Remove(key, out var previous);
            if (previous?.Report.Identity is { } identity && identity != account.Report.Identity ||
                previous?.ReadAt is not null && account.ReadAt is null) usage.Remove(key);
            if (account.Report.Usage is { } quotas && account.ReadAt is { } at &&
                (previous?.ReadAt != at || previous.Report.Usage != quotas))
                foreach (var quota in quotas) Record(provider.Provider, account.Name, quota, at);
        }
        foreach (var key in prior.Keys) usage.Remove(key);
        providers = readings;
        Refresh();
    }

    public void Refresh()
    {
        if (providers is null) return;
        var now = clock.GetUtcNow();
        DateTimeOffset? due = null;
        void Schedule(DateTimeOffset? at)
        {
            if (at > now && (due is null || at < due)) due = at;
        }
        ProviderView Project(ProviderReading provider)
        {
            var models = provider.Accounts.SelectMany(a => a.Report.Models ?? []).Distinct().ToArray();
            AccountView ProjectAccount(AccountReading account)
            {
                var report = account.Report;
                UsageWindow[] windows = usage.TryGetValue((provider.Provider, account.Name), out var found)
                    ? [.. found.Values.Select(w => w with { Percent = provider.ReportsPercent })] : [];
                var phase = report.PhaseAt(now);
                if (phase == AccountPhase.SignedIn) Schedule(report.Expires);
                foreach (var window in windows) Schedule(window.Quota.Resets);
                if (phase is AccountPhase.SignedIn or AccountPhase.Unchecked && windows.Any(w =>
                    Blocks(w.Quota) && (w.Quota.Resets is null || w.Quota.Resets > now))) phase = AccountPhase.Limited;
                var ready = phase == AccountPhase.SignedIn && account.Enabled;
                ModelChoice Choice(string name) => new(name, report.Models is not null && !report.Models.Contains(name)
                    ? new("accounts.notOffered") : null);
                return new(account.Name, account.Enabled, phase, report.Identity, ready, report.Models is null ? [] : [.. models.Select(Choice)],
                    report.Models is not null, windows, account.Operation, account.Prompt,
                    account.Problem is { } issue ? new(issue) : null, account.ReadAt, report.Expires);
            }
            var enabled = provider.Accounts.Where(a => a.Enabled).ToArray();
            var known = enabled.Length > 0 && enabled.All(a => a.Report.Models is not null);
            return new(provider.Provider, provider.HomeVariable, [.. provider.Accounts.Select(ProjectAccount)],
                [.. models.Select(m => new ModelChoice(m, known && !enabled.Any(a => a.Report.Models!.Contains(m))
                    ? new("accounts.notOffered") : null))], known);
        }
        Row = new("accounts", "accounts", (Row?.Version ?? 0) + 1, new("accounts.title"), Row?.Since ?? now, now, new(0))
        {
            Providers = [.. providers.Select(Project)], Acts = ["inspect", "login", "cancel", "refresh"],
        };
        if (due is { } next)
        {
            timer ??= clock.CreateTimer(_ => wake(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            timer.Change(TimeSpan.FromMilliseconds(Math.Clamp((next - now).TotalMilliseconds, 1, int.MaxValue)), Timeout.InfiniteTimeSpan);
        }
        else timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }
}
