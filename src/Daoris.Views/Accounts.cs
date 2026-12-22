using Daoris.Runtime;

namespace Daoris.Views;

public sealed record AccountView(string Name, bool Enabled, AccountPhase Phase, string? Identity, bool Ready,
    IReadOnlyList<string>? Models, bool CanConnect, IReadOnlyList<UsageWindow> Usage, string? Operation,
    SignInPrompt? Prompt, Words? Problem, DateTimeOffset? ReadAt, DateTimeOffset? Expires, TurnLimit? Limit = null)
{
    public bool Busy => Operation is not null;
}
public sealed record ReportedAccount(string? Name, IReadOnlyList<UsageWindow> Usage, TurnLimit? Limit);
public sealed record ResetAccount(string? Name, IReadOnlyList<string?> Windows, bool Turn);
public sealed record SharedReset(DateTimeOffset At, IReadOnlyList<ResetAccount> Accounts);
public sealed record ProviderView(string Provider, string? HomeVariable, IReadOnlyList<AccountView> Accounts,
    IReadOnlyList<ReportedAccount> Reported, IReadOnlyList<SharedReset> SharedResets, IReadOnlyList<string> Variables, bool IgnoreCase, Words? Problem = null);

/// <summary>Join transient driver reports with the window's ordered account.usage facts.
/// The same row follows every place, including sessions without their transcript open.</summary>
sealed class AccountRows(TimeProvider clock, Action<DateTimeOffset?> schedule)
{
    IReadOnlyList<ProviderReading>? providers;
    readonly Dictionary<AccountScope, AccountReadings> facts = [];
    readonly Dictionary<AccountScope, string?> names = [];
    public DateTimeOffset? NextRefresh { get; private set; }
    public Row? Row { get; private set; }

    AccountReadings For(AccountScope scope) => facts.TryGetValue(scope, out var found) ? found : facts[scope] = new();
    // An account with no home is known by its name alone, as its runs record it.
    static AccountScope Scope(string provider, AccountReading account) => AccountScope.Of(provider, account.Name, account.AccountId);

    IEnumerable<SharedReset> Shared(Dictionary<AccountScope, string?> visible)
    {
        IEnumerable<(DateTimeOffset At, AccountScope Account, string? Window, bool Turn)> Resets(AccountScope scope)
        {
            var account = facts[scope];
            foreach (var usage in account.Windows)
                if (usage.Quota.Resets is { } reset) yield return (reset, scope, usage.Quota.Window, false);
            if (account.Limit?.Resets is { } at) yield return (at, scope, null, true);
        }
        foreach (var instant in visible.Keys.SelectMany(Resets).GroupBy(r => r.At).OrderBy(g => g.Key))
        {
            if (instant.Count() < 2) continue;
            yield return new(instant.Key, [.. instant.GroupBy(r => r.Account).Select(account => new ResetAccount(visible[account.Key],
                [.. account.Where(r => !r.Turn).Select(r => r.Window)], account.Any(r => r.Turn)))]);
        }
    }

    public void Apply(Session session, SessionFact fact, DateTimeOffset at)
    {
        if (session.Runs.LastOrDefault() is not { } run) return;
        if (fact is SessionFact.AccountUsed used && used.Run == run.Run)
        {
            var account = used.Account ?? run.Cast.Account;
            var scope = AccountScope.Of(run.Provider, account, run.IdFor(account));
            names[scope] = account;
            For(scope).Record(used.Quota, at);
        }
        else if (fact is SessionFact.TurnEnded end && session.Limits.Change(end) is { } change)
        {
            var (scope, hit) = change;
            if (hit is null && facts.GetValueOrDefault(scope)?.Limit is null) return;
            if (hit is not null) names[scope] = hit.Account;
            For(scope).Record(hit, end.LimitedAt ?? at, at);
        }
        else return;
        Refresh();
    }

    public void Update(IReadOnlyList<ProviderReading> readings)
    {
        foreach (var provider in readings)
        foreach (var account in provider.Accounts)
            if (account.Report.Usage is { } quotas && account.ReadAt is { } at &&
                providers?.FirstOrDefault(p => p.Provider == provider.Provider)?.Accounts.Any(a =>
                    Scope(provider.Provider, a) == Scope(provider.Provider, account) && a.ReadAt == at && a.Report.Usage == quotas) != true)
                foreach (var quota in quotas) For(Scope(provider.Provider, account)).Record(quota, at);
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
            Dictionary<AccountScope, string?> visible = [];
            UsageWindow[] Windows(AccountReadings? found) => found is null ? [] :
                [.. found.Windows.Select(w => w with { Percent = provider.ReportsPercent })];
            AccountView ProjectAccount(AccountReading account)
            {
                var report = account.Report;
                var scope = Scope(provider.Provider, account);
                var found = facts.GetValueOrDefault(scope);
                if (found is not null) visible.TryAdd(scope, account.Name);
                var windows = Windows(found);
                var limit = found?.Limit;
                var phase = report.PhaseAt(now);
                if (phase == AccountPhase.SignedIn) Schedule(report.Expires);
                foreach (var window in windows) Schedule(window.Quota.Resets);
                Schedule(limit?.Resets);
                if (found is not null) phase = found.PhaseAt(phase, now);
                return new(account.Name, account.Enabled, phase, report.Identity, account.Ready(phase), account.Models,
                    account.CanConnect, windows, account.Operation, account.Prompt,
                    account.Problem is { } issue ? new(issue) : null, account.ReadAt, report.Expires, limit);
            }
            // Never attach a report from a different or unnamed home to a configured account by name.
            var accounts = provider.Accounts.Select(ProjectAccount).ToArray();
            List<ReportedAccount> others = [];
            foreach (var (scope, name) in names)
            {
                if (scope.Provider != provider.Provider || !visible.TryAdd(scope, name)) continue;
                var report = facts[scope];
                if (report.Windows.Any() || report.Limit is not null) others.Add(new(name, Windows(report), report.Limit));
            }
            return new(provider.Provider, provider.HomeVariable, accounts, others, [.. Shared(visible)],
                provider.Variables, provider.IgnoreCase, provider.Problem is { } problem ? new(problem) : null);
        }
        Row = new("accounts", "accounts", (Row?.Version ?? 0) + 1, new("accounts.title"), Row?.Since ?? now, now, new(0))
        {
            Providers = [.. providers.Select(Project)], Acts = ["inspect", "login", "cancel", "refresh", "casting"],
        };
        NextRefresh = due;
        schedule(due);
    }
}
