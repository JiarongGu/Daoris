using Daoris.Runtime;

namespace Daoris.Views;

public sealed record UsageWindow(Report.Quota Quota, DateTimeOffset At, bool Percent = false);
public sealed record AccountView(string Name, bool Enabled, AccountPhase Phase, string? Identity, bool Ready,
    IReadOnlyList<string>? Models, bool CanConnect, IReadOnlyList<UsageWindow> Usage, string? Operation,
    SignInPrompt? Prompt, Words? Problem, DateTimeOffset? ReadAt, DateTimeOffset? Expires)
{
    public bool Busy => Operation is not null;
}
public sealed record ReportedAccount(string? Name, IReadOnlyList<UsageWindow> Usage);
public sealed record SharedReset(DateTimeOffset At, IReadOnlyList<string?> Accounts);
public sealed record ProviderView(string Provider, string? HomeVariable, IReadOnlyList<AccountView> Accounts,
    IReadOnlyList<ReportedAccount> Reported)
{
    public IReadOnlyList<SharedReset> SharedResets { get; } = [.. Accounts
        .Select(a => new ReportedAccount(a.Name, a.Usage)).Concat(Reported)
        .SelectMany(a => a.Usage.Where(w => w.Quota.Resets.HasValue).Select(w => (a.Name, At: w.Quota.Resets!.Value)))
        .GroupBy(w => w.At).Select(g => new SharedReset(g.Key, [.. g.Select(w => w.Name).Distinct()]))
        .Where(r => r.Accounts.Count > 1).OrderBy(r => r.At)];
}

/// <summary>Join transient driver reports with the window's ordered account.usage facts.
/// The same row follows every place, including sessions without their transcript open.</summary>
sealed class AccountRows(TimeProvider clock, Action wake) : IDisposable
{
    IReadOnlyList<ProviderReading>? providers;
    readonly Dictionary<AccountScope, Dictionary<(string? Window, bool End), UsageWindow>> usage = [];
    readonly Dictionary<AccountScope, string?> names = [];
    ITimer? timer;
    public Row? Row { get; private set; }

    public void Dispose() => timer?.Dispose();

    public void Apply(Session session, SessionFact fact, DateTimeOffset at)
    {
        if (session.Runs.LastOrDefault() is not { } run) return;
        void FromRun(string? account, Report.Quota quota, bool end = false)
        {
            account ??= run.Cast.Account;
            var scope = AccountScope.Of(run.Provider, account, run.IdFor(account));
            names[scope] = account;
            Record(scope, quota, at, end);
        }
        if (fact is SessionFact.AccountUsed used && used.Run == run.Run)
            FromRun(used.Account, used.Quota);
        else if (fact is SessionFact.TurnEnded { Reason: "limited" } && session.Limits.Current is { } limit)
            FromRun(limit.Account, new("rejected", limit.Resets, Blocks: true), end: true);
        else if (fact is SessionFact.TurnEnded { Reason: "yielded", InterruptedBy: null, Ran: not null } finished &&
            usage.TryGetValue(session.Limits.Observed(finished), out var windows))
            windows.Remove((null, true));
        else return;
        Refresh();
    }

    void Record(AccountScope key, Report.Quota quota, DateTimeOffset at, bool end = false)
    {
        quota = quota with { Resets = quota.Resets?.ToUniversalTime() };
        if (!usage.TryGetValue(key, out var windows)) usage[key] = windows = [];
        // A limited turn can supply a reset on its own, or confirm a window we already have.
        if (end && windows.Values.Any(w => w.Quota.Blocks && w.Quota.Resets == quota.Resets)) return;
        var name = (quota.Window, end);
        if (!end && windows.TryGetValue((null, true), out var stop) && stop.At <= at) windows.Remove((null, true));
        if (!windows.TryGetValue(name, out var prior) || at >= prior.At) windows[name] = new(quota, at);
    }

    public void Update(IReadOnlyList<ProviderReading> readings)
    {
        foreach (var provider in readings)
        foreach (var account in provider.Accounts)
            if (account.AccountId is { } id && account.Report.Usage is { } quotas && account.ReadAt is { } at &&
                providers?.FirstOrDefault(p => p.Provider == provider.Provider)?.Accounts.Any(a =>
                    a.AccountId == id && a.ReadAt == at && a.Report.Usage == quotas) != true)
                foreach (var quota in quotas) Record(new(provider.Provider, null, id), quota, at);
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
            UsageWindow[] Windows(AccountScope scope) => usage.TryGetValue(scope, out var found)
                ? [.. found.Values.Select(w => w with { Percent = provider.ReportsPercent })] : [];
            AccountView ProjectAccount(AccountReading account)
            {
                var report = account.Report;
                var windows = account.AccountId is { } id ? Windows(new(provider.Provider, null, id)) : [];
                var phase = report.PhaseAt(now);
                if (phase == AccountPhase.SignedIn) Schedule(report.Expires);
                foreach (var window in windows) Schedule(window.Quota.Resets);
                if (phase is AccountPhase.SignedIn or AccountPhase.Unchecked && windows.Any(w =>
                    w.Quota.Blocks && (w.Quota.Resets is null || w.Quota.Resets > now))) phase = AccountPhase.Limited;
                return new(account.Name, account.Enabled, phase, report.Identity, account.Ready(phase), account.Models,
                    account.CanConnect, windows, account.Operation, account.Prompt,
                    account.Problem is { } issue ? new(issue) : null, account.ReadAt, report.Expires);
            }
            // Never attach a report from a different or unnamed home to a configured account by name.
            var others = names.Where(pair => pair.Key.Provider == provider.Provider &&
                (pair.Key.Id is null || !provider.Accounts.Any(a => a.AccountId == pair.Key.Id)))
                .Select(pair => new ReportedAccount(pair.Value, Windows(pair.Key))).Where(a => a.Usage.Count > 0);
            return new(provider.Provider, provider.HomeVariable, [.. provider.Accounts.Select(ProjectAccount)], [.. others]);
        }
        Row = new("accounts", "accounts", (Row?.Version ?? 0) + 1, new("accounts.title"), Row?.Since ?? now, now, new(0))
        {
            Providers = [.. providers.Select(Project)], Acts = ["inspect", "login", "cancel", "refresh", "casting"],
        };
        if (due is { } next)
        {
            timer ??= clock.CreateTimer(_ => wake(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            timer.Change(TimeSpan.FromMilliseconds(Math.Clamp((next - now).TotalMilliseconds, 1, int.MaxValue)), Timeout.InfiniteTimeSpan);
        }
        else timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }
}
