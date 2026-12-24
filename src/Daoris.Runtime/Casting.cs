using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public sealed record ModelChoice(string Name, string? Unavailable);
/// <summary>The same account name can refer to another login in a project. Its availability and models must travel together.</summary>
public sealed record ScopedAccount(AccountPhase Phase, bool Ready, IReadOnlyList<Model>? Catalog);
public sealed record CastVerdict(string? Account, string? Problem, string? SaveProblem, bool Discovered, IReadOnlyList<ModelChoice> Models,
    IReadOnlyDictionary<string, ScopedAccount>? ScopedAccounts = null)
{
    public bool CanSave => SaveProblem is null;

    // An unavailable model can still be named. A driver default never completes a draft.
    public static CastVerdict Draft(Cast entry, Cast? primary = null)
    {
        var bound = primary is null ? entry : primary.Binding(entry);
        var conflict = bound is null ? "roles.pinned" : null;
        var missing = string.IsNullOrWhiteSpace(entry.Provider) || string.IsNullOrWhiteSpace(entry.Model);
        return new(bound?.Account, conflict, missing ? "roles.resolve" : conflict, false, []);
    }
}

public sealed partial class ProviderAccounts
{
    string? Problem(string provider, AccountReading? reading, string? model)
    {
        if (!providers.TryGetValue(provider, out var driver)) return AccountProblem.NoDriver;
        if (model is not null && driver.Card.Resolve(model) is null) return "accounts.notOffered";
        if (reading is null) return null;
        if (AccountProblem.IsSettled(reading.Problem) || AccountProblem.IsAbsent(reading.Problem)) return reading.Problem;
        return reading.Report.PhaseAt(clock.GetUtcNow()) switch
        {
            AccountPhase.SignedOut => "accounts.signedOut",
            AccountPhase.SigningIn => "accounts.signingIn",
            AccountPhase.Expired => "accounts.expired",
            _ => reading.Report.Incomplete ?? reading.Report.ModelProblem(model),
        };
    }

    public AccountCheck Check(string provider, Account account, string? model)
    {
        var reading = Book.Look(provider, account);
        var name = $"{provider}/{account.Name}";
        return new(reading.AccountId, Problem(provider, reading, model) switch
        {
            null => null,
            AccountProblem.NoDriver => $"no driver serves the provider {provider}",
            "accounts.notOffered" => $"{name} does not offer {model}",
            AccountProblem.NoProgram => $"{provider} is not installed or not on the search path for {name}",
            AccountProblem.NoSite => $"{Book.SiteName(account.Site)} is not available for {name}",
            AccountProblem.NoHome => $"{name} needs an account home",
            AccountProblem.SiteUnsupported => $"{provider} does not run at {Book.SiteName(account.Site)}",
            AccountProblem.SiteHome => $"{name} needs a home as {Book.SiteName(account.Site)} writes it",
            _ when reading.Report.Incomplete is not null => $"{name} needs account discovery to finish",
            _ => $"{name} needs sign-in",
        }, Book.Home(provider, account));
    }

    public bool ReadyWithoutAccount(string provider, string? model) =>
        providers.TryGetValue(provider, out var driver) && driver.Driver.Accounts is null && driver.Card.Resolve(model) is not null;

    public bool Carries(Cast cast, OwnRules own, bool readOnly) =>
        Fitness.Of(cast, providers.GetValueOrDefault(cast.Provider ?? "").Card, own, readOnly) is null;

    public CastVerdict[] Judge(string scope, string? workspace, RoleCast role, string key)
    {
        lock (gate)
        {
            var place = settings.At(scope, workspace);
            var accounts = settings.Resolve(place, role.Role)
                .ToDictionary(p => (p.Provider, p.Account.Name), p => Book.Look(p.Provider, p.Account, key));
            CastVerdict JudgeCast(Cast entry, Cast? primary = null)
            {
                var draft = CastVerdict.Draft(entry, primary);
                if (draft.Problem is not null || string.IsNullOrWhiteSpace(entry.Provider)) return draft;
                var provider = entry.Provider;
                var choice = entry with { Account = draft.Account };
                var all = accounts.Where(a => a.Key.Provider == provider).Select(a => a.Value);
                var candidates = settings.Eligible(choice)?.Select(a => accounts[(provider, a.Name)]).ToArray();
                // A driver with no sign-in is never read: its card is all there is to know, unless it takes any name.
                var (driver, card) = providers.GetValueOrDefault(provider);
                var discovered = driver is not null && driver.Accounts is null ? !card.AcceptsNamedModels
                    : candidates is { Length: > 0 } && candidates.All(a => a.Report.Models is not null);
                string? Reason(string? model)
                {
                    if (candidates is null) return Problem(provider, null, model);
                    if (candidates.Length == 0) return "accounts.noAccount";
                    var reasons = candidates.Select(a => Problem(provider, a, model)).ToArray();
                    return reasons.Contains(null) ? null : reasons[0];
                }
                var names = all.SelectMany(a => a.Report.Models ?? []).Concat(card?.Models.Select(m => m.Name) ?? []).Distinct();
                var scoped = all.Where(a => a.Apart).ToDictionary(a => a.Name, a =>
                {
                    var phase = a.Report.PhaseAt(clock.GetUtcNow());
                    return new ScopedAccount(phase, a.Ready(phase), a.Report.Catalog ?? a.Models?.Select(name => new Model(name, null)).ToArray());
                });
                return draft with
                {
                    Problem = Reason(choice.Model), Discovered = discovered, ScopedAccounts = scoped.Count > 0 ? scoped : null,
                    Models = [.. names.Select(m => new ModelChoice(m, Reason(m)))],
                };
            }
            return [JudgeCast(role.Cast), .. role.Next.Select(c => JudgeCast(c, role.Cast))];
        }
    }
}
