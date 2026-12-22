using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>A provider's accounts and what its driver declares: the variable holding each home, if it keeps one,
/// and the problem of a provider no installed driver serves.</summary>
public sealed record ProviderReading(string Provider, string? HomeVariable, IReadOnlyList<AccountReading> Accounts,
    bool ReportsPercent = false)
{
    public string? Problem { get; init; }
    public string[] Variables { get; init; } = [];
    public bool IgnoreCase { get; init; }
}

/// <summary>An account's latest evidence. Home is the folder its login lives in where the driver keeps one; an
/// account without one is identified by name. An account whose driver has no sign-in is never read: it is ready
/// while enabled and not limited.</summary>
public sealed record AccountReading(string Name, bool Enabled, AccountReport Report, string? Operation = null,
    SignInPrompt? Prompt = null, string? Problem = null, DateTimeOffset? ReadAt = null, string? Home = null)
{
    public string? AccountId => Home is null ? null : Account.Id(Home, Report.Identity);
    public IReadOnlyList<string>? Models => Report.Models?.Distinct().ToArray();
    /// <summary>The driver can read and sign in to this account now.</summary>
    public bool CanConnect { get; init; }
    public bool Ready(AccountPhase phase) => Enabled && Report.Incomplete is null && phase is AccountPhase.SignedIn or AccountPhase.NoSignIn;
}

/// <summary>Each provider account owns its sign-in state across roles. Run a check with
/// the environment Configuration resolved for the scope that requested it.</summary>
public sealed partial class ProviderAccounts(IReadOnlyDictionary<string, (IDriver Driver, Card Card)> providers, ProgramRunner programs, TimeProvider clock, string folder,
    Action<IReadOnlyList<ProviderReading>> publish, CancellationToken closing) : IAccountCatalog, IAsyncDisposable
{
    sealed class Slot(string provider, Account account, AccountAccess? access, AccountReading state)
    {
        public string Provider => provider;
        public AccountAccess? Access => access;
        public Account Definition => account;
        public CancellationTokenSource? Stop;
        public AccountReading State = state;
    }

    KeyValuePair<string, string>? Binding(Account account, AccountAccess? access) => access?.HomeVariable is { } name
        ? ProgramEnvironment.Binding(account.Env, name, settings.Variables) : null;

    Slot Open(string provider, Account account)
    {
        var installed = providers.TryGetValue(provider, out var entry);
        var access = entry.Driver?.Accounts;
        var home = Binding(account, access)?.Value;
        var missing = access?.HomeVariable is not null && string.IsNullOrWhiteSpace(home);
        var phase = installed && access is null ? AccountPhase.NoSignIn : AccountPhase.Unchecked;
        return new(provider, account, access, new(account.Name, account.Enabled, new(phase),
            Problem: !installed ? "accounts.noDriver" : missing ? "accounts.noHome" : null, Home: home)
            { CanConnect = access is not null && !missing });
    }

    readonly Lock gate = new();
    Dictionary<(string Provider, string Name), Slot> slots = [];
    readonly List<Slot> scoped = [];
    AccountSettings settings = new([]);

    public void Configure(AccountSettings current)
    {
        lock (gate)
        {
            if (closed) return;
            Dictionary<(string, string), Slot> next = [];
            settings = current;
            foreach (var (provider, account) in current.Resolve(new(), null))
            {
                var key = (provider, account.Name);
                next[key] = slots.TryGetValue(key, out var prior) && prior.Definition.Enabled == account.Enabled &&
                    prior.Definition.Env.SequenceEqual(account.Env)
                    ? prior : Open(provider, account);
            }
            var retired = slots.Values.Concat(scoped).Except(next.Values).ToArray();
            scoped.Clear();
            slots = next;
            foreach (var old in retired) old.Stop?.Cancel();
            Publish();
        }
    }

    void Publish() => publish([.. providers.Keys.Union(slots.Keys.Select(k => k.Provider)).Select(provider =>
    {
        var (driver, card) = providers.GetValueOrDefault(provider);
        var access = driver?.Accounts;
        return new ProviderReading(provider, access?.HomeVariable,
            [.. slots.Where(p => p.Key.Provider == provider).Select(p => p.Value.State)], access?.ReportsPercent == true)
        {
            Problem = driver is null ? "accounts.noDriver" : null,
            Variables = [.. card?.LaunchVariables ?? []],
            IgnoreCase = settings.Variables.Equals("Path", "PATH"),
        };
    })]);

    Slot Find(string provider, Account account)
    {
        bool Matches(Slot s) => s.Provider == provider && s.State.Name == account.Name &&
            (s.Access is null || (s.Access.HomeVariable is null
                ? s.Definition.Env.SequenceEqual(account.Env) : s.State.Home == Binding(account, s.Access)?.Value));
        if (slots.TryGetValue((provider, account.Name), out var primary) && Matches(primary)) return primary;
        if (scoped.FirstOrDefault(Matches) is { } found) return found;
        var slot = Open(provider, account);
        scoped.Add(slot);
        return slot;
    }

    internal (string Provider, string Name, AccountScope Scope)[] Scopes(Place place, string role)
    {
        lock (gate)
            return [.. settings.Resolve(place, role).Select(p => (p.Provider, p.Account.Name,
                AccountScope.Of(p.Provider, p.Account.Name, Find(p.Provider, p.Account).State.AccountId)))];
    }
}
