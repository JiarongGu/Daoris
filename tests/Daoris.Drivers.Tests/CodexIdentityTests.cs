using Xunit;

namespace Daoris.Drivers.Tests;

/// <summary>Who a Codex account is signed in as comes from the app-server's `account/read` beside its rate-limit read, never from `auth.json`.
/// The stub answers `account/read` with the file `account-read.json` in its home (the reply's body), else as someone signed in on a plan; it answers it after the rate-limit read while `account-read-late` exists, and fails that read while `rate-limits-fails` does.</summary>
[Trait("Category", "Process")]
public class CodexIdentityTests : IAsyncLifetime
{
    const string Email = "someone@example.invalid";
    readonly Harness h = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => h.DisposeAsync().AsTask();

    AccountIdentity? Who(AccountId id) => h.Accounts.Shown().Single(s => s.View.Id == id).Who;

    [Fact]
    public async Task A_signed_in_codex_account_shows_who_it_is_signed_in_as_once_its_usage_is_read()
    {
        var account = await h.SignedIn(TestAgents.StubCodex, "a");
        Assert.Null(Who(account));

        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));

        var who = Who(account)!;
        Assert.Equal((Email, Email), (who.Label, who.Said));   // no display name: the address names the card
        Assert.Equal("plus", h.Accounts.List().Single().Plan);
    }

    [Theory]
    [InlineData("""{"result":{"account":null,"requiresOpenaiAuth":true}}""")]
    [InlineData("""{"error":{"code":-32603,"message":"account/read failed"}}""")]
    public async Task A_signed_out_or_failed_account_read_leaves_the_card_without_one(string reply)
    {
        var account = await h.SignedIn(TestAgents.StubCodex, "a");
        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.NotNull(Who(account));
        h.Clock.Now = h.Clock.Now.AddHours(1);
        File.WriteAllText(Path.Combine(h.Home("a"), "account-read.json"), reply);

        await h.Fleet.ReadUsageAsync(account, CancellationToken.None);

        Assert.Null(Who(account));
    }

    [Theory]
    [InlineData("account-read-late")]
    [InlineData("rate-limits-fails")]
    public async Task The_identity_is_taken_whatever_the_order_of_the_answers_and_whether_or_not_the_rate_limit_read_succeeds(string quirk)
    {
        var account = await h.SignedIn(TestAgents.StubCodex, "a");
        File.WriteAllText(Path.Combine(h.Home("a"), quirk), "");

        await h.Fleet.ReadUsageAsync(account, CancellationToken.None);

        Assert.Equal(Email, Who(account)?.Label);
    }

    [Fact]
    public async Task A_sign_out_forgets_who_the_account_was_until_a_new_read_says_who_it_is_now()
    {
        var account = await h.SignedIn(TestAgents.StubCodex, "a");
        await h.Fleet.ReadUsageAsync(account, CancellationToken.None);
        h.Accounts.Record(account, new SignedOut(h.Clock.Now, "signed out"));
        h.Accounts.Record(account, new SignedIn(h.Clock.Now));

        Assert.Null(Who(account));
    }
}
