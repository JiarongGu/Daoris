using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Testing;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

public sealed partial class LifetimeTests
{
    async Task<HostWindow> WithAccounts()
    {
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), """
            {"version":1,"accounts":{
              "scripted":[{"name":"day","env":{"HOME":"/agent-home/day"}}]},
             "defaults":{"cast":{"provider":"scripted","model":"asked","account":"day"}}}
            """u8.ToArray());
        host = WithDriver(FakeClock.Lease);
        return await Open();
    }

    async Task<AccountView> Account(HostWindow window, string provider, Func<AccountView, bool> ready)
    {
        while (true)
        {
            var rows = window.Open(new("home")).Snapshot!.Rows;
            var item = rows.Single(r => r.Id == "accounts").Providers!.Single(p => p.Provider == provider).Accounts.Single();
            if (ready(item)) return item;
            await window.Changed.WaitAsync(bound.Token);
        }
    }

    [Fact]
    public async Task A_reported_login_deadline_expires_in_the_open_window_without_another_program()
    {
        var end = clock.Now.AddMinutes(2);
        driver = new("scripted")
        {
            Accounts = new("HOME", (_, _, _, _) => Task.FromResult(
                new AccountReport(AccountPhase.SignedIn, "Day", ["asked"], Expires: end))),
        };
        var window = await WithAccounts();
        await Press(window, "accounts", "inspect");
        var day = await Account(window, "scripted", a => a.Ready);
        var preview = await Press(window, "home", "preview", new { role = "builder" });
        Assert.Equal(day.Name, preview.Preview!.Cast.Account);
        clock.Now = end;
        var expired = window.Open(new("settings")).Snapshot!.Rows.Single(r => r.Id == "accounts").Providers!.Single().Accounts.Single();
        Assert.Equal(AccountPhase.Expired, expired.Phase);
        Assert.Equal(day.ReadAt, expired.ReadAt);
        Assert.NotNull((await Press(window, "home", "preview", new { role = "builder" })).Refusal);
    }

    [Fact]
    public async Task A_cancelled_attempt_cannot_overwrite_the_retry_and_a_refresh_can_report_expiry()
    {
        var calls = 0;
        driver = new("scripted")
        {
            Accounts = new("HOME", async (_, login, prompt, ct) =>
            {
                if (!login) return new(AccountPhase.Expired);
                var attempt = Interlocked.Increment(ref calls);
                prompt(new("https://example.org/login", "ABCD"));
                if (attempt == 1)
                {
                    try { await Task.Delay(Timeout.Infinite, ct).WaitAsync(bound.Token); }
                    catch (OperationCanceledException) { return new(AccountPhase.SignedIn, "Late"); }
                }
                if (attempt == 2) throw new IOException("failed");
                return new(AccountPhase.SignedIn, "Day", ["small"]);
            }),
        };
        var window = await WithAccounts();
        var target = new { provider = "scripted", account = "day" };
        Assert.Null((await Press(window, "accounts", "login", target, "first")).Refusal);
        var signing = await Account(window, "scripted", a => a.Prompt?.Code == "ABCD");
        Assert.Equal(AccountPhase.SigningIn, signing.Phase);
        Assert.Null((await Press(window, "accounts", "cancel", new { target.provider, target.account, operation = signing.Operation })).Refusal);
        await Account(window, "scripted", a => a.Phase == AccountPhase.SignedOut && !a.Busy);
        await Press(window, "accounts", "login", target, "first");
        await Press(window, "accounts", "login", target);
        await Account(window, "scripted", a => !a.Busy && a.Problem is not null);
        await Press(window, "accounts", "login", target);
        var signed = await Account(window, "scripted", a => a.Ready);
        Assert.Equal("Day", signed.Identity);
        Assert.Null(signed.Prompt);
        Assert.Equal(3, calls);
        var preview = await Press(window, "home", "preview", new { role = "builder" });
        Assert.NotNull(preview.Refusal);
        Assert.Contains("asked", preview.Refusal!.Text);
        await Press(window, "accounts", "refresh", target);
        Assert.False((await Account(window, "scripted", a => a.Phase == AccountPhase.Expired)).Ready);
        Assert.Empty(driver.Starts);
    }
}
