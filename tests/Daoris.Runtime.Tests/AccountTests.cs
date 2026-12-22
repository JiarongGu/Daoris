using Daoris.Configuration;
using Daoris.Testing;

namespace Daoris.Runtime.Tests;

/// <summary>What a driver declares about accounts decides what Daoris checks: none for a driver with no sign-in, a home for one that keeps its login
/// in a folder, and the account's whole environment for one that signs in without a home.</summary>
public sealed class AccountTests
{
    const string Plain = "plain", Open = "open", Absent = "absent";
    readonly Scripted open = new(Open) { Accounts = new(null, (_, _, _, _) => Task.FromResult(new AccountReport(AccountPhase.SignedIn, "Me", ["small"]))) };
    IReadOnlyList<ProviderReading> published = [];
    readonly TaskCompletionSource signedIn = new(TaskCreationOptions.RunContinuationsAsynchronously);

    ProviderAccounts Accounts(string accounts, StringComparer? variables = null)
    {
        var drivers = new IDriver[] { new Scripted(Plain), open, new Scripted("local") { Accounts = open.Accounts! with { HomeVariable = "HOME" } } }.ToDictionary(d => d.Describe().Provider, d => (d, d.Describe()));
        var catalog = new ProviderAccounts(drivers, null!, new FakeClock(), "/home", readings =>
        {
            published = readings;
            if (readings.SelectMany(p => p.Accounts).Any(a => a.Report.Phase == AccountPhase.SignedIn)) signedIn.TrySetResult();
        }, CancellationToken.None);
        catalog.Configure(new([SettingsFile.Read(new(), """{"version":1,"accounts":""" + accounts + "}", Scope.Machine)], variables));
        return catalog;
    }

    ProviderReading Provider(string name) => published.Single(p => p.Provider == name);
    static Account Named(string name) => new(name, System.Collections.Immutable.ImmutableSortedDictionary<string, string>.Empty, true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_home_and_editor_follow_the_platforms_variable_names(bool fold)
    {
        await using var catalog = Accounts("""{"local":[{"name":"day","env":{"Home":"/profile"}}]}""",
            fold ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var provider = Provider("local");
        Assert.Equal(fold, provider.IgnoreCase);
        Assert.Equal(fold, Assert.Single(provider.Accounts).CanConnect);
    }

    [Fact]
    public async Task A_driver_with_no_sign_in_serves_its_accounts_and_its_card_models_as_they_stand()
    {
        await using var catalog = Accounts("""{"plain":[{"name":"key","env":{"API_KEY":"k"}}],"absent":[{"name":"a","env":{}}]}""");
        var key = Assert.Single(Provider(Plain).Accounts);
        Assert.True(key.Ready(key.Report.Phase));
        Assert.False(key.CanConnect);
        Assert.Null(key.Problem);
        Assert.Null(catalog.Check(Plain, Named("key"), "small").Refusal);
        Assert.Equal([null, "accounts.noDriver"], new[] { Plain, Absent }.Select(p => Provider(p).Problem));
        Assert.Equal("accounts.noDriver", Assert.Single(Provider(Absent).Accounts).Problem);

        var verdict = Assert.Single(catalog.Judge("machine", null, new("builder", new(Plain), []), "judge"));
        Assert.Null(verdict.Problem);
        Assert.True(verdict.Discovered);
        Assert.Equal(new Scripted(Plain).Describe().Models.Select(m => m.Name).Order(), verdict.Models.Select(m => m.Name).Order());
    }

    [Fact]
    public async Task A_driver_that_signs_in_without_a_home_reads_each_account_and_never_asks_for_one()
    {
        await using var catalog = Accounts("""{"open":[{"name":"me","env":{"PROFILE":"work"}}]}""");
        var me = Assert.Single(Provider(Open).Accounts);
        Assert.Null(me.Problem);
        Assert.True(me.CanConnect);

        Assert.True(catalog.Press("inspect", "inspect", null, null, null));
        await signedIn.Task.WaitAsync(Patience.Token);
        me = Assert.Single(Provider(Open).Accounts);
        Assert.True(me.Ready(me.Report.Phase));
        var verdict = Assert.Single(catalog.Judge("machine", null, new("builder", new(Open, "small"), []), "judge"));
        Assert.Null(verdict.Problem);
        Assert.NotNull(Assert.Single(verdict.Models, m => m.Name == "asked").Unavailable);
    }
}
