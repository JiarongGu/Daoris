using System.Diagnostics;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>Who a Codex account is signed in as comes from the app-server's `account/read` beside its rate-limit read, never from `auth.json`.
/// The stub answers `account/read` with the file `account-read.json` in its home (the reply's body), else as someone signed in on a plan.</summary>
[Trait("Category", "Process")]
public class CodexIdentityTests : IDisposable
{
    const string Email = "someone@example.invalid";
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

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
    [InlineData("""{"error":{"code":-32603,"message":"account/read failed for someone@example.invalid"}}""")]
    public async Task A_signed_out_or_failed_account_read_leaves_the_card_without_one_and_logs_no_address(string reply)
    {
        var account = await h.SignedIn(TestAgents.StubCodex, "a");
        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.NotNull(Who(account));
        h.Clock.Now = h.Clock.Now.AddHours(1);
        File.WriteAllText(Path.Combine(h.Home("a"), "account-read.json"), reply);
        var log = new StringWriter();
        using var listener = new TextWriterTraceListener(log);
        Trace.Listeners.Add(listener);

        try { await h.Fleet.ReadUsageAsync(account, CancellationToken.None); }
        finally { Trace.Listeners.Remove(listener); }

        Assert.Null(Who(account));
        listener.Flush();
        Assert.DoesNotContain(Email, log.ToString());
    }
}
