using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Testing;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

public sealed partial class LifetimeTests
{
    async Task<HostWindow> WithAccounts(string folder = "day")
    {
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), System.Text.Encoding.UTF8.GetBytes($$$$"""
            {"version":1,"accounts":{
              "scripted":[{"name":"day","env":{"HOME":"/agent-home/{{{{folder}}}}"}}]},
             "defaults":{"cast":{"provider":"scripted","model":"asked","account":"day"}}}
            """));
        host = WithDriver(FakeClock.Lease);
        return await Open();
    }

    [Fact]
    public async Task An_automatic_cast_needs_an_account_only_when_the_provider_declares_a_list()
    {
        var window = await Interactive();
        const string scope = "machine";
        var value = new RoleCast("builder", new("scripted"), []);
        async Task Check(bool available)
        {
            var preview = await Press(window, "home", "preview", new { role = value.Role });
            Assert.Equal(available, preview.Refusal is null);
            var cast = await Press(window, "accounts", "casting", new { scope, value });
            var verdict = Assert.Single(cast.Casting!);
            Assert.Equal(available ? null : "accounts.noAccount", verdict.Problem);
            Assert.True(verdict.CanSave);
        }
        await Check(true);
        var read = (await Press(window, "settings", "read", new { scope })).Settings!;
        Assert.True((await Press(window, "settings", "write", new
        {
            scope, replaces = read.Hash, revision = read.Revision, source = read.Text, path = new[] { "accounts", "scripted" }, text = "[]",
        })).InForce);
        await Check(false);
    }

    [Fact]
    public async Task Sign_out_is_stable_until_the_provider_reports_an_expiry()
    {
        var report = new AccountReport(AccountPhase.SignedIn, "Day", ["asked"]);
        driver = new("scripted") { Accounts = new("HOME", (_, _, _, _) => Task.FromResult(report)) };
        var window = await WithAccounts();
        await Press(window, "accounts", "inspect");
        await Account(window, "scripted", a => a.Ready);
        foreach (var phase in new[] { AccountPhase.SignedOut, AccountPhase.SignedOut, AccountPhase.Expired })
        {
            report = new(phase);
            await Press(window, "accounts", "refresh", new { provider = "scripted", account = "day" });
            var check = await Account(window, "scripted", a => !a.Busy);
            Assert.Equal(phase, check.Phase);
            Assert.False(check.Ready);
            Assert.NotNull((await Press(window, "home", "preview", new { role = "builder" })).Refusal);
        }
    }

    [Theory]
    [InlineData("replacement", "Day")]
    [InlineData("day", "Night")]
    public async Task Replay_attaches_a_spent_window_only_to_the_original_home_and_identity(string folder, string identity)
    {
        var owner = "Day";
        driver = new("scripted", new TaskCompletionSource().Task)
        {
            Accounts = new("HOME", (_, _, _, _) => Task.FromResult(new AccountReport(AccountPhase.SignedIn, owner, ["asked"]))),
        };
        var window = await WithAccounts();
        await Press(window, "accounts", "inspect");
        await Account(window, "scripted", a => a.Ready);
        await StartSession(window);
        await Written(Runtime.Protocol.RuntimeProtocol.TurnRan);
        driver.Current.Report(new Report.Quota("allowed", Window: "week"));
        driver.Current.Report(new Report.LimitHit(Resets: clock.Now.AddHours(1)));
        driver.Current.End("limited");
        await Account(window, "scripted", a => a.Phase == AccountPhase.Limited && a.Usage.Count == 2);
        await Quit();

        owner = identity;
        window = await WithAccounts(folder);
        await Press(window, "accounts", "inspect");
        var replacement = await Account(window, "scripted", a => a.Identity == identity && !a.Busy);
        Assert.Empty(replacement.Usage);
        Assert.True(replacement.Ready);
        await Quit();
        owner = "Day";
        window = await WithAccounts();
        await Press(window, "accounts", "inspect");
        var original = await Account(window, "scripted", a => a.Identity == owner && !a.Busy);
        Assert.Equal(AccountPhase.Limited, original.Phase);
        Assert.Equal(2, original.Usage.Count);
    }

    [Fact]
    public async Task Replacing_a_home_while_a_run_is_live_keeps_its_late_reports_off_the_replacement()
    {
        driver = new("scripted", new TaskCompletionSource().Task)
        {
            Accounts = new("HOME", (_, _, _, _) => Task.FromResult(new AccountReport(AccountPhase.SignedIn, "Day", ["asked"]))),
        };
        var window = await WithAccounts();
        await Press(window, "accounts", "inspect");
        await Account(window, "scripted", a => a.Ready);
        await StartSession(window);
        await Written(Runtime.Protocol.RuntimeProtocol.TurnRan);
        var scope = "machine";
        var settings = (await Press(window, "settings", "read", new { scope })).Settings!;
        var saved = await Press(window, "settings", "write", new
        {
            scope, replaces = settings.Hash, revision = settings.Revision, text = settings.Text.Replace("/agent-home/day", "/agent-home/new"),
        });
        Assert.True(saved.InForce);
        await Press(window, "accounts", "inspect");
        await Account(window, "scripted", a => a.Ready);
        driver.Current.Report(new Report.Quota("allowed", Window: "week"));
        driver.Current.End("limited");
        while (window.Open(new("home")).Snapshot!.Rows.All(r => r.Limit is null)) await window.Changed.WaitAsync(bound.Token);
        var current = await Account(window, "scripted", _ => true);
        Assert.Empty(current.Usage);
        Assert.True(current.Ready);
    }

    [Fact]
    public async Task A_scoped_fallback_can_only_use_models_on_the_primary_pin()
    {
        var path = home.Path / Scope.Repository("app").File(false);
        await files.CreateFolderAsync(path.Parent!.Value);
        await files.WriteWholeAsync(path, """
            {"version":1,"roles":{"builder":{"env":{"HOME":"/repo","REMOVE":false}}}}
            """u8.ToArray());
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), """
            {"version":1,"accounts":{"scripted":[{"name":"day","env":{}},{"name":"night","env":{"home":"/night"}}]},
             "defaults":{"env":{"HOME":"/machine","REMOVE":"obsolete"},"cast":{"provider":"scripted","model":"asked","account":"day"}}}
            """u8.ToArray());
        programs.Register("discover", (io, _) => Task.FromResult(io.Environment.ContainsKey("REMOVE") ? 9 :
            io.Environment.Single(p => p.Key.Equals("HOME", StringComparison.OrdinalIgnoreCase)).Value switch
                { "/repo" => 1, "/night" => 2, _ => 3 }));
        driver = new("scripted")
        {
            Accounts = new("HOME", async (process, _, _, ct) =>
            {
                var code = await process.RunAsync(["discover"], (_, exit, _) => exit(), ct);
                return new(AccountPhase.SignedIn, "Day", [code switch { 1 => "asked", 2 => "small", _ => "wrong" }]);
            }),
        };
        host = WithDriver(FakeClock.Lease);
        var window = await Open();
        async Task<IReadOnlyList<CastVerdict>> Verdict(string? pin)
        {
            var role = new RoleCast("builder", new("scripted", "asked", Account: pin), [new("scripted", "small")]);
            var reply = await Press(window, "accounts", "casting", new { scope = "repositories/app", value = role });
            Assert.Null(reply.Refusal);
            return reply.Casting!;
        }
        while (true)
        {
            window.Open(new("settings"));
            var changed = window.Changed;
            if ((await Verdict(null))[1].Discovered)
            {
                var pinned = await Verdict("day");
                Assert.Null(pinned[0].Problem);
                Assert.Equal("accounts.notOffered", pinned[1].Problem);
                Assert.True(pinned[1].CanSave);
                Assert.Equal("day", pinned[1].Account);
                Assert.NotNull(Assert.Single(pinned[1].Models, m => m.Name == "small").Unavailable);
                break;
            }
            await changed.WaitAsync(bound.Token);
        }
        Assert.Null((await Verdict(null))[1].Problem);
        Assert.Null((await Press(window, "home", "preview", new { role = "builder", repository = "app" })).Refusal);
    }

    [Fact]
    public async Task A_role_home_does_not_borrow_the_machine_homes_discovery()
    {
        driver = new("scripted")
        {
            Accounts = new("HOME", (_, _, _, _) => Task.FromResult(new AccountReport(AccountPhase.SignedIn, "Day", ["small"]))),
        };
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), """
            {"version":1,"accounts":{"scripted":[{"name":"day","env":{}}]},
             "defaults":{"env":{"HOME":"/machine"},"cast":{"provider":"scripted","model":"asked","account":"day"}},
             "roles":{"builder":{"env":{"HOME":"/role"}}}}
            """u8.ToArray());
        host = WithDriver(FakeClock.Lease);
        var window = await Open();
        await Press(window, "accounts", "inspect");
        await Account(window, "scripted", a => a.Ready);
        Assert.NotNull((await Press(window, "home", "preview", new { role = "other" })).Refusal);
        Assert.Null((await Press(window, "home", "preview", new { role = "builder" })).Refusal);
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
