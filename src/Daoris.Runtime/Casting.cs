using Daoris.Configuration;

namespace Daoris.Runtime;

public sealed record ModelChoice(string Name, string? Unavailable);
public sealed record CastVerdict(string? Account, string? Problem, bool CanSave, bool Discovered, IReadOnlyList<ModelChoice> Models,
    IReadOnlyDictionary<string, AccountPhase>? ScopedPhases = null);

/// <summary>Use the same pin binding for a move, a reader and the Roles editor.</summary>
internal static class Casting
{
    public static Cast? Bind(Cast primary, Cast next) => primary.Account is not null && primary.Provider == next.Provider
        ? next.OnAccount(primary.Account) : next;
}

public sealed partial class ProviderAccounts
{
    string? Problem(string provider, Slot? slot, string? model)
    {
        if (!providers.TryGetValue(provider, out var driver)) return "accounts.noDriver";
        if (model is not null && driver.Card.Resolve(model) is null) return "accounts.notOffered";
        if (slot is null) return null;
        var reading = slot.State;
        if (reading.Problem == "accounts.noHome") return reading.Problem;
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
        lock (gate)
        {
            var slot = Find(provider, account);
            var name = $"{provider}/{account.Name}";
            return new(slot.State.AccountId, Problem(provider, slot, model) switch
            {
                null => null,
                "accounts.noDriver" => $"no driver serves the provider {provider}",
                "accounts.notOffered" => $"{name} does not offer {model}",
                "accounts.noHome" => $"{name} needs an account home",
                _ when slot.State.Report.Incomplete is not null => $"{name} needs account discovery to finish",
                _ => $"{name} needs sign-in",
            }, slot.Access?.HomeVariable);
        }
    }

    public CastVerdict[] Judge(string scope, string? workspace, RoleCast role, string key)
    {
        lock (gate)
        {
            var place = settings.At(scope, workspace);
            var accounts = settings.Resolve(place, role.Role).ToDictionary(p => (p.Provider, p.Account.Name), p =>
            {
                var slot = Find(p.Provider, p.Account);
                if (!closed && !closing.IsCancellationRequested) Inspect(slot, p.Account, key);
                return slot;
            });
            CastVerdict JudgeCast(Cast? choice)
            {
                if (choice is null) return new(null, "roles.pinned", false, false, []);
                if (string.IsNullOrWhiteSpace(choice.Provider)) return new(null, null, false, false, []);
                var provider = choice.Provider;
                var all = accounts.Values.Where(s => s.Provider == provider);
                var candidates = settings.Eligible(choice)?.Select(a => accounts[(provider, a.Name)]).ToArray();
                var discovered = candidates is { Length: > 0 } && candidates.All(s => s.State.Report.Models is not null);
                var canSave = choice.Model is null ? providers.GetValueOrDefault(provider).Card?.Resolve(null) is not null
                    : !string.IsNullOrWhiteSpace(choice.Model);
                string? Reason(string? model)
                {
                    if (candidates is null) return Problem(provider, null, model);
                    if (candidates.Length == 0) return "accounts.noAccount";
                    var reasons = candidates.Select(s => Problem(provider, s, model)).ToArray();
                    return reasons.Contains(null) ? null : reasons[0];
                }
                var names = all.SelectMany(s => s.State.Report.Models ?? []).Distinct();
                var phases = all.Where(s => s != slots[(provider, s.State.Name)])
                    .ToDictionary(s => s.State.Name, s => s.State.Report.PhaseAt(clock.GetUtcNow()));
                return new(choice.Account, Reason(choice.Model), canSave, discovered,
                    [.. names.Select(m => new ModelChoice(m, Reason(m)))], phases);
            }
            return [JudgeCast(role.Cast), .. role.Next.Select(c => JudgeCast(Casting.Bind(role.Cast, c)))];
        }
    }
}
