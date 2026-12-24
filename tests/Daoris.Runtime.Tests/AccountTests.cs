using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Testing;

namespace Daoris.Runtime.Tests;

/// <summary>What a driver declares about accounts decides what may run on them: the card alone for a driver with no sign-in, and what the account itself
/// said for one that signs in, with a home or without.</summary>
public sealed class AccountTests
{
    /// <summary>The drivers here answer without a program.</summary>
    sealed class NoPrograms : IAccountHost
    {
        public StringComparer VariableNames => StringComparer.Ordinal;
        public string Folder => "/home";
        public Task<ProgramEnvironment> EnvironmentAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<T> RunAsync<T>(AccountStart start, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    const string Plain = "plain", Open = "open", Absent = "absent";
    readonly Scripted open = new(Open) { Accounts = new(null, (_, _, _, _) => Task.FromResult(new AccountReport(AccountPhase.SignedIn, "Me", ["small"]))) };
    IReadOnlyList<ProviderReading> published = [];
    readonly TaskCompletionSource checkedAccount = new(TaskCreationOptions.RunContinuationsAsynchronously);

    ProviderAccounts Accounts(string accounts, Scripted? program = null)
    {
        var drivers = new IDriver[] { new Scripted(Plain), program ?? open }.ToDictionary(d => d.Describe().Provider, d => (d, d.Describe()));
        var catalog = new ProviderAccounts(drivers, new NoPrograms(), new FakeClock(), readings =>
        {
            published = readings;
            if (readings.SelectMany(p => p.Accounts).Any(a => a.Report.Phase == AccountPhase.SignedIn || a.Problem == AccountProblem.NoProgram)) checkedAccount.TrySetResult();
        }, CancellationToken.None);
        catalog.Configure(new([SettingsFile.Read(new(), """{"version":1,"accounts":""" + accounts + "}", Scope.Machine)], StringComparer.Ordinal));
        return catalog;
    }

    ProviderReading Provider(string name) => published.Single(p => p.Provider == name);
    static Account Named(string name) => new(name, System.Collections.Immutable.ImmutableSortedDictionary<string, string>.Empty, true);

    [Fact]
    public async Task A_missing_program_is_not_a_check_still_in_progress()
    {
        var missing = new Scripted(Open) { Accounts = new(null, (_, _, _, _) => throw new HalFault(Fault.NotFound, Open)) };
        await using var catalog = Accounts("""{"open":[{"name":"me","env":{}}]}""", missing);
        Assert.True(catalog.Book.Press("inspect", "inspect", null, null, null));
        await checkedAccount.Task.WaitAsync(Patience.Token);
        Assert.Contains("is not installed", catalog.Check(Open, Named("me"), "small").Refusal);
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

        Assert.True(catalog.Book.Press("inspect", "inspect", null, null, null));
        await checkedAccount.Task.WaitAsync(Patience.Token);
        me = Assert.Single(Provider(Open).Accounts);
        Assert.True(me.Ready(me.Report.Phase));
        var verdict = Assert.Single(catalog.Judge("machine", null, new("builder", new(Open, "small"), []), "judge"));
        Assert.Null(verdict.Problem);
        Assert.NotNull(Assert.Single(verdict.Models, m => m.Name == "asked").Unavailable);
    }
}
