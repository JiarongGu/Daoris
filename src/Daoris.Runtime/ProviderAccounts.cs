using Daoris.Admission;
using Daoris.Configuration;

namespace Daoris.Runtime;

public sealed record ProviderReading(string Provider, string? HomeVariable, IReadOnlyList<AccountReading> Accounts,
    bool ReportsPercent = false);
public sealed record AccountReading(string Name, bool Enabled, AccountReport Report, string? Operation = null,
    SignInPrompt? Prompt = null, string? Problem = null, DateTimeOffset? ReadAt = null, string? Home = null)
{
    public string? AccountId => Home is null ? null : Account.Id(Home, Report.Identity);
    public IReadOnlyList<string>? Models => Report.Models?.Distinct().ToArray();
    public bool CanConnect => !string.IsNullOrWhiteSpace(Home);
    public bool Ready(AccountPhase phase) => phase == AccountPhase.SignedIn && Enabled && Report.Incomplete is null;
}

/// <summary>Each provider home owns its sign-in state across roles. Run a check with
/// the environment Configuration resolved for the scope that requested it.</summary>
public sealed partial class ProviderAccounts(IReadOnlyDictionary<string, (IDriver Driver, Card Card)> providers, ProgramRunner programs, TimeProvider clock, string folder,
    Action<IReadOnlyList<ProviderReading>> publish, CancellationToken closing) : IAccountCatalog, IAsyncDisposable
{
    sealed class Slot(string provider, Account account, AccountAccess? access)
    {
        public string Provider => provider;
        public AccountAccess? Access => access;
        public Account Definition => account;
        public bool Matches(string driver, Account candidate) => provider == driver && account.Name == candidate.Name &&
            (access is null || State.Home == candidate.Variable(access.HomeVariable));
        public CancellationTokenSource? Stop;
        public AccountReading State = new(account.Name, account.Enabled, new(AccountPhase.Unchecked),
            Problem: access is null ? "accounts.noDriver" :
                string.IsNullOrWhiteSpace(account.Variable(access.HomeVariable)) ? "accounts.noHome" : null,
            Home: access is null ? null : account.Variable(access.HomeVariable));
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
                    ? prior : new(provider, account, providers.GetValueOrDefault(provider).Driver?.Accounts);
            }
            var retired = slots.Values.Concat(scoped).Except(next.Values).ToArray();
            scoped.Clear();
            slots = next;
            foreach (var old in retired) old.Stop?.Cancel();
            Publish();
        }
    }

    void Publish() => publish([.. providers.Keys.Union(slots.Keys.Select(k => k.Provider)).Select(provider =>
        new ProviderReading(provider, providers.GetValueOrDefault(provider).Driver?.Accounts?.HomeVariable,
            [.. slots.Where(p => p.Key.Provider == provider).Select(p => p.Value.State)],
            providers.GetValueOrDefault(provider).Driver?.Accounts?.ReportsPercent == true))]);

    Slot Find(string provider, Account account)
    {
        if (slots.TryGetValue((provider, account.Name), out var primary) && primary.Matches(provider, account)) return primary;
        if (scoped.FirstOrDefault(s => s.Matches(provider, account)) is { } found) return found;
        var slot = new Slot(provider, account, providers.GetValueOrDefault(provider).Driver?.Accounts);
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
