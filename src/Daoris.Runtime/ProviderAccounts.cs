using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Which accounts a cast can run on. The settings of the place that asks say what each account's environment is, and <see cref="Book"/> what is
/// known of it. The runtime judges both saved roles and launches by the same answer.</summary>
public sealed partial class ProviderAccounts(IReadOnlyDictionary<string, (IDriver Driver, Card Card)> providers, IAccountHost host, TimeProvider clock,
    Action<IReadOnlyList<ProviderReading>> publish, CancellationToken closing) : IAccountCatalog, IAsyncDisposable
{
    readonly Lock gate = new();
    AccountSettings settings = new([], StringComparer.Ordinal);   // none yet

    /// <summary>The accounts themselves: signing in, checking and what was read.</summary>
    public AccountBook Book { get; } = new(providers, host, clock, publish, closing);

    public void Configure(AccountSettings current)
    {
        lock (gate)
        {
            settings = current;
            Book.Configure(current.Resolve(new(), null));
        }
    }

    internal (string Provider, string Name, AccountScope Scope)[] Scopes(Place place, string role)
    {
        lock (gate)
            return [.. settings.Resolve(place, role).Select(p => (p.Provider, p.Account.Name, Book.Look(p.Provider, p.Account).Scope(p.Provider)))];
    }

    /// <summary>What is known of the models on the account a cast names at a place, before any of them has run there. <paramref name="id"/> is the fingerprint
    /// the attempt was given. What was read since of somebody else who signed in there says nothing about it. While the cast leaves the account open, its
    /// model holds what the roomiest account it can go to says, and is unknown where one of them is, so none is ruled out unheard.</summary>
    internal AccountModels? Models(Place place, string? role, Cast cast, string? id = null)
    {
        lock (gate)
        {
            if (cast.Provider is not { } provider || !providers.TryGetValue(provider, out var driver)) return null;
            var able = cast.Account is { } named ? [named] : settings.Eligible(cast)?.Select(a => a.Name).ToArray() ?? [];
            var read = settings.Resolve(place, role).Where(a => a.Provider == provider && able.Contains(a.Account.Name))
                .Select(a => Book.Look(provider, a.Account)).ToArray();
            if (cast.Account is null)
                return driver.Card.Resolve(cast.Model) is { } asked && read.Length > 0
                    && read.Select(a => a.Report.Catalog?.FirstOrDefault(m => m.Name == asked.Name)?.Window ?? asked.Window).ToArray() is var sizes
                    ? new(null, [asked with { Window = sizes.Contains(null) ? null : sizes.Max() }]) : null;
            if (read is not [var one]) return id is null ? null : new(id);
            var now = new AccountModels(one.AccountId, one.Report.Catalog) { Unread = one.UnreadId };
            return now.Is(id) ? now : new(id) { Unread = now.Unread };
        }
    }

    public ValueTask DisposeAsync() => Book.DisposeAsync();
}
