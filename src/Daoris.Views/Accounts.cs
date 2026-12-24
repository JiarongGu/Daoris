using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record AccountView(string Name, bool Enabled, AccountPhase Phase, string? Identity, bool Ready,
    IReadOnlyList<string>? Models, bool CanConnect, IReadOnlyList<UsageWindow> Usage, string? Operation,
    SignInPrompt? Prompt, Words? Problem, DateTimeOffset? ReadAt, DateTimeOffset? Expires, TurnLimit? Limit = null)
{
    public IReadOnlyList<Model>? Catalog { get; init; }
    public bool Busy => Operation is not null;
    /// <summary>The id of the system it lives at, none for the one Daoris runs on.</summary>
    public string? Site { get; init; }
    /// <summary>The folder its sign-in is kept in, as that system writes it.</summary>
    public string? Home { get; init; }
    /// <summary>It is the sign-in the provider's own program has there, so signing in changes it for that program too.</summary>
    public bool Local { get; init; }
    /// <summary>How far the sign-in under way is.</summary>
    public SignInStep? Step { get; init; }
    /// <summary>Who was signed in before, where that is not who is signed in now.</summary>
    public string? Was { get; init; }
    /// <summary>Until when it is at its limit.</summary>
    public AccountHold? Hold { get; init; }
}
public sealed record ReportedAccount(string? Name, IReadOnlyList<UsageWindow> Usage, TurnLimit? Limit);
public sealed record ResetAccount(string? Name, IReadOnlyList<string?> Windows, bool Turn);
public sealed record SharedReset(DateTimeOffset At, IReadOnlyList<ResetAccount> Accounts);
public sealed record ProviderView(string Provider, string? HomeVariable, IReadOnlyList<AccountView> Accounts,
    IReadOnlyList<ReportedAccount> Reported, IReadOnlyList<SharedReset> SharedResets, IReadOnlyList<string> Variables, bool IgnoreCase, Words? Problem = null)
{
    public IReadOnlyList<Model>? Catalog { get; init; }
    /// <summary>The systems an account of this provider can live at, the one Daoris runs on first with no id. Empty where there is no choice.</summary>
    public IReadOnlyList<ProgramSite> Sites { get; init; } = [];
    /// <summary>The home an account at another system has when it names none.</summary>
    public string? SiteHome { get; init; }
    /// <summary>The folder that holds its separate sign-ins on this system, each in one of its own.</summary>
    public string? Homes { get; init; }
    /// <summary>An account can also sign in by a code.</summary>
    public bool ByCode { get; init; }
}

/// <summary>Join transient driver reports with the window's ordered account.usage facts.
/// The same row follows every place, including sessions without their transcript open.</summary>
sealed class AccountRows(TimeProvider clock, Action<DateTimeOffset?> schedule)
{
    IReadOnlyList<ProviderReading>? providers;
    readonly UsageReadings usage = new();
    AccountLimits limits = new();
    readonly Dictionary<AccountScope, string?> names = [];
    public DateTimeOffset? NextRefresh { get; private set; }
    public Row? Row { get; private set; }
    /// <summary>No enabled account can run, and only a sign-in would change that. One still being read may be ready, and a limit ends by itself.</summary>
    public bool SignIn => Row?.Providers is { } known && known.SelectMany(p => p.Accounts.Where(a => a.Enabled).Select(a => (Account: a, p.Problem)))
        .All(a => !a.Account.Ready && (a.Account.Phase is AccountPhase.SignedOut or AccountPhase.SigningIn or AccountPhase.Expired
            || a.Account.Phase == AccountPhase.Unchecked && !a.Account.Busy && (a.Account.Problem ?? a.Problem) is not null));

    IEnumerable<SharedReset> Shared(Dictionary<AccountScope, string?> visible)
    {
        IEnumerable<(DateTimeOffset At, AccountScope Account, string? Window, bool Turn)> Resets(AccountScope scope)
        {
            var account = usage.Of(scope);
            foreach (var window in account.Windows)
                if (window.Quota.Resets is { } reset) yield return (reset, scope, window.Quota.Window, false);
            if (account.Limit?.Resets is { } at) yield return (at, scope, null, true);
        }
        foreach (var instant in visible.Keys.SelectMany(Resets).GroupBy(r => r.At).OrderBy(g => g.Key))
        {
            if (instant.Count() < 2) continue;
            yield return new(instant.Key, [.. instant.GroupBy(r => r.Account).Select(account => new ResetAccount(visible[account.Key],
                [.. account.Where(r => !r.Turn).Select(r => r.Window)], account.Any(r => r.Turn)))]);
        }
    }

    /// <param name="before">The session before the fact.</param>
    public void Apply(Session? before, Session session, SessionFact fact, long seq, DateTimeOffset at)
    {
        if (session.Runs.LastOrDefault() is not { } run) return;
        if (fact is SessionFact.AccountUsed used && used.Run == run.Run)
        {
            var account = used.Account ?? run.Cast.Account;
            var scope = AccountScope.Of(run.Provider, account, run.IdFor(account));
            names[scope] = account;
            usage.Of(scope).Record(used.Quota, at);
        }
        else if (fact is SessionFact.TurnEnded end)
        {
            // A limit goes on from what other sessions met on the account, as it does for the runtime.
            if (end.Reason == "limited" && before is not null) session = Session.FoldStatus(limits.Before(before), fact, seq, at);
            if (session.Limits.Change(end) is not { } change) return;
            limits = limits.After(session, end, seq);
            var (scope, hit) = change;
            if (hit is null && usage.Find(scope)?.Limit is null) return;
            if (hit is not null) names[scope] = hit.Account;
            usage.Of(scope).Ended(hit is null ? null : new(end.LimitedAt ?? at, hit.Resets), at, limits.Accounts[scope].Limit?.Next);
        }
        else return;
        Refresh();
    }

    public void Update(IReadOnlyList<ProviderReading> readings)
    {
        usage.Take(readings);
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
                var scope = account.Scope(provider.Provider);
                var found = usage.Find(scope);
                if (found is not null) visible.TryAdd(scope, account.Name);
                var windows = Windows(found);
                var limit = found?.Limit;
                var phase = report.PhaseAt(now);
                if (phase == AccountPhase.SignedIn) Schedule(report.Expires);
                foreach (var window in windows) Schedule(window.Quota.Resets);
                Schedule(limit?.Resets);
                if (found is not null) phase = found.PhaseAt(phase, now);
                var hold = phase == AccountPhase.Limited ? found?.HoldAt(now) : null;
                Schedule(hold?.Until);
                return new(account.Name, account.Enabled, phase, report.Identity, account.Ready(phase), account.Models,
                    account.CanConnect, windows, account.Operation, account.Prompt,
                    account.Problem is { } issue ? new(issue, account.Detail is { } said ? new Dictionary<string, string> { ["detail"] = said } : null) : null,
                    account.ReadAt, report.Expires, limit)
                    { Site = account.Site, Home = account.Home, Local = account.Local, Step = account.Step, Was = account.Was, Catalog = report.Catalog, Hold = hold };
            }
            // Never attach a report from a different or unnamed home to a configured account by name.
            var accounts = provider.Accounts.Select(ProjectAccount).ToArray();
            List<ReportedAccount> others = [];
            foreach (var (scope, name) in names)
            {
                if (scope.Provider != provider.Provider || !visible.TryAdd(scope, name)) continue;
                var report = usage.Of(scope);
                if (report.Windows.Any() || report.Limit is not null) others.Add(new(name, Windows(report), report.Limit));
            }
            return new(provider.Provider, provider.HomeVariable, accounts, others, [.. Shared(visible)],
                provider.Variables, provider.IgnoreCase, provider.Problem is { } problem ? new(problem) : null)
                { Sites = provider.Sites, SiteHome = provider.SiteHome, Homes = provider.Homes, ByCode = provider.ByCode, Catalog = provider.Catalog };
        }
        Row = new("accounts", "accounts", (Row?.Version ?? 0) + 1, new("accounts.title"), Row?.Since ?? now, now, new(0))
        {
            Providers = [.. providers.Select(Project)], Acts = ["inspect", "login", "return", "cancel", "refresh", "casting"],
        };
        NextRefresh = due;
        schedule(due);
    }
}
