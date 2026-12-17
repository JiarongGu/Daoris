using Daoris.Runtime;

namespace Daoris.Views;

public sealed record UsageWindow(Report.Quota Quota, DateTimeOffset At, bool Percent = false);
public sealed record TurnLimit(DateTimeOffset At, DateTimeOffset? Resets);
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
    IReadOnlyList<ReportedAccount> Reported, IReadOnlyList<SharedReset> SharedResets);

/// <summary>Join transient driver reports with the window's ordered account.usage facts.
/// The same row follows every place, including sessions without their transcript open.</summary>
sealed class AccountRows(TimeProvider clock, Action wake) : IDisposable
{
    IReadOnlyList<ProviderReading>? providers;
    readonly record struct Window(string? Name);
    sealed class AccountFacts
    {
        public readonly Dictionary<Window, UsageWindow> Windows = [];
        public TurnLimit? Limit;
        public DateTimeOffset? LimitedSince;

        public IEnumerable<(DateTimeOffset At, AccountFacts Account, string? Window, bool Turn)> Resets()
        {
            foreach (var usage in Windows.Values)
                if (usage.Quota.Resets is { } reset) yield return (reset, this, usage.Quota.Window, false);
            if (Limit?.Resets is { } at) yield return (at, this, null, true);
        }
    }
    readonly Dictionary<AccountScope, AccountFacts> facts = [];
    readonly Dictionary<AccountScope, string?> names = [];
    ITimer? timer;
    public Row? Row { get; private set; }

    public void Dispose() => timer?.Dispose();

    AccountFacts For(AccountScope scope) => facts.TryGetValue(scope, out var found) ? found : facts[scope] = new();

    // One facts object per AccountScope. Apply the current display name only after grouping.
    static IEnumerable<SharedReset> Shared(Dictionary<AccountFacts, string?> visible)
    {
        foreach (var instant in visible.Keys.SelectMany(a => a.Resets()).GroupBy(r => r.At).OrderBy(g => g.Key))
        {
            if (instant.Count() < 2) continue;
            yield return new(instant.Key, [.. instant.GroupBy(r => r.Account).Select(account => new ResetAccount(visible[account.Key],
                [.. account.Where(r => !r.Turn).Select(r => r.Window)], account.Any(r => r.Turn)))]);
        }
    }

    public void Apply(Session session, SessionFact fact, DateTimeOffset at)
    {
        if (session.Runs.LastOrDefault() is not { } run) return;
        AccountFacts FromRun(string? account)
        {
            account ??= run.Cast.Account;
            var scope = AccountScope.Of(run.Provider, account, run.IdFor(account));
            names[scope] = account;
            return For(scope);
        }
        if (fact is SessionFact.AccountUsed used && used.Run == run.Run)
            Record(FromRun(used.Account), used.Quota, at);
        else if (fact is SessionFact.TurnEnded { Reason: "limited" } end && session.Limits.Current is { } limit)
        {
            var account = FromRun(limit.Account);
            account.Limit = new(end.LimitedAt ?? at, limit.Resets?.ToUniversalTime());
            account.LimitedSince = at;
        }
        else if (fact is SessionFact.TurnEnded { Reason: "yielded", InterruptedBy: null, Ran: not null } finished &&
            facts.GetValueOrDefault(session.Limits.Observed(finished)) is { Limit: not null } cleared)
            (cleared.Limit, cleared.LimitedSince) = (null, null);
        else return;
        Refresh();
    }

    static void Record(AccountFacts account, Report.Quota quota, DateTimeOffset at)
    {
        quota = quota with { Resets = quota.Resets?.ToUniversalTime() };
        var name = new Window(quota.Window);
        if (account.Windows.TryGetValue(name, out var prior) && at < prior.At) return;
        account.Windows[name] = new(quota, at);
        // A fresh reading can change readiness. Only a successful turn clears the outcome.
        if (account.LimitedSince <= at) account.LimitedSince = null;
    }

    public void Update(IReadOnlyList<ProviderReading> readings)
    {
        foreach (var provider in readings)
        foreach (var account in provider.Accounts)
            if (account.AccountId is { } id && account.Report.Usage is { } quotas && account.ReadAt is { } at &&
                providers?.FirstOrDefault(p => p.Provider == provider.Provider)?.Accounts.Any(a =>
                    a.AccountId == id && a.ReadAt == at && a.Report.Usage == quotas) != true)
                foreach (var quota in quotas) Record(For(new(provider.Provider, null, id)), quota, at);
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
            Dictionary<AccountFacts, string?> visible = [];
            UsageWindow[] Windows(AccountFacts? found, string? name)
            {
                if (found is null) return [];
                visible.TryAdd(found, name);
                return [.. found.Windows.Values.Select(w => w with { Percent = provider.ReportsPercent })];
            }
            AccountView ProjectAccount(AccountReading account)
            {
                var report = account.Report;
                var found = account.AccountId is { } id ? facts.GetValueOrDefault(new(provider.Provider, null, id)) : null;
                var windows = Windows(found, account.Name);
                var limit = found?.Limit;
                var phase = report.PhaseAt(now);
                if (phase == AccountPhase.SignedIn) Schedule(report.Expires);
                foreach (var window in windows) Schedule(window.Quota.Resets);
                Schedule(limit?.Resets);
                var spent = found?.LimitedSince is not null && (limit?.Resets is null || limit.Resets > now);
                if (phase is AccountPhase.SignedIn or AccountPhase.Unchecked && (spent || windows.Any(w =>
                    w.Quota.Blocks && (w.Quota.Resets is null || w.Quota.Resets > now)))) phase = AccountPhase.Limited;
                return new(account.Name, account.Enabled, phase, report.Identity, account.Ready(phase), account.Models,
                    account.CanConnect, windows, account.Operation, account.Prompt,
                    account.Problem is { } issue ? new(issue) : null, account.ReadAt, report.Expires, limit);
            }
            // Never attach a report from a different or unnamed home to a configured account by name.
            var accounts = provider.Accounts.Select(ProjectAccount).ToArray();
            var others = names.Where(pair => pair.Key.Provider == provider.Provider && !visible.ContainsKey(facts[pair.Key]))
                .Select(pair => new ReportedAccount(pair.Value, Windows(facts[pair.Key], pair.Value), facts[pair.Key].Limit))
                .Where(a => a.Usage.Count > 0 || a.Limit is not null).ToArray();
            return new(provider.Provider, provider.HomeVariable, accounts, others, [.. Shared(visible)]);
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
