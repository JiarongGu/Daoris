using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

public sealed class AccountsTests : HostFixture
{
    async Task<HostWindow> WithAccounts(string? machine = null, AccountAccess? access = null)
    {
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), System.Text.Encoding.UTF8.GetBytes(machine ?? Machine("day")));
        var window = await Interactive(new("scripted", new TaskCompletionSource().Task)
        {
            Accounts = access ?? new("HOME", (_, _, _, _) => Task.FromResult(report)),
        });
        if (access is null) await Press(window, "accounts", "inspect");
        return window;
    }

    async Task ReplaceAccounts(HostWindow window, string text)
    {
        const string scope = "machine";
        var read = (await Press(window, "settings", "read", new { scope })).Settings!;
        Assert.True((await Press(window, "settings", "write", new
        {
            scope, replaces = read.Hash, revision = read.Revision, source = read.Text, path = new[] { "accounts", "scripted" }, text,
        })).InForce);
    }

    [Fact]
    public async Task An_automatic_cast_needs_a_declared_account_only_for_a_list_and_an_explicit_model_to_save()
    {
        var window = await Interactive();
        var value = new RoleCast("builder", new("scripted"), []);
        async Task Check(bool available)
        {
            var preview = await Press(window, "home", "preview", new { role = value.Role });
            Assert.Equal(available, preview.Refusal is null);
            var cast = await Press(window, "accounts", "casting", new { scope = "machine", value });
            var verdict = Assert.Single(cast.Casting!);
            Assert.Equal(available ? null : "accounts.noAccount", verdict.Problem);
            Assert.False(verdict.CanSave);
        }
        await Check(true);
        await ReplaceAccounts(window, Homes("day"));
        await Check(true);
        await ReplaceAccounts(window, "[]");
        await Check(false);
    }

    [Fact]
    public async Task Sign_out_is_stable_until_the_provider_reports_an_expiry()
    {
        var window = await WithAccounts();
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
        var window = await WithAccounts();
        await Account(window, "scripted", a => a.Ready);
        await StartSession(window);
        await Written(Runtime.Protocol.RuntimeProtocol.TurnRan);
        driver.Current.Report(new Report.Quota("allowed", Window: "week"));
        var reset = clock.Now.AddHours(1);
        driver.Current.Report(new Report.LimitHit(Resets: reset));
        driver.Current.End("limited");
        var spent = await Account(window, "scripted", a => a.Phase == AccountPhase.Limited);
        Assert.Equal("week", Assert.Single(spent.Usage).Quota.Window);
        await Quit();

        report = report with { Identity = identity };
        window = await WithAccounts(Machine(folder));
        var replacement = await Account(window, "scripted", a => a.Identity == identity && !a.Busy);
        Assert.Empty(replacement.Usage);
        Assert.Null(replacement.Limit);
        Assert.True(replacement.Ready);
        await Quit();
        report = report with { Identity = "Day" };
        window = await WithAccounts();
        var original = await Account(window, "scripted", a => a.Identity == "Day" && !a.Busy);
        Assert.Equal(AccountPhase.Limited, original.Phase);
        Assert.Equal(spent.Usage, original.Usage);
        Assert.Equal(reset, original.Limit?.Resets);
    }

    [Fact]
    public async Task Replacing_a_home_while_a_run_is_live_keeps_its_late_reports_off_the_replacement()
    {
        var window = await WithAccounts();
        await Account(window, "scripted", a => a.Ready);
        await StartSession(window);
        await Written(Runtime.Protocol.RuntimeProtocol.TurnRan);
        // Somebody looked at the accounts once. The replacement is read without being asked for again.
        await ReplaceAccounts(window, Homes("new"));
        await Account(window, "scripted", a => a.Ready);
        driver.Current.Report(new Report.Quota("allowed", Window: "week"));
        driver.Current.End("limited");
        await Observe(window, rows => rows.FirstOrDefault(r => r.Limit is not null));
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
        const string machine = """
            {"version":1,"accounts":{"scripted":[{"name":"day","env":{}},{"name":"night","env":{"home":"/night"}}]},
             "defaults":{"env":{"HOME":"/machine","REMOVE":"obsolete"},"cast":{"provider":"scripted","model":"asked","account":"day"}}}
            """;
        programs.Register("discover", (io, _) => Task.FromResult(io.Environment.ContainsKey("REMOVE") ? 9 :
            io.Environment.Single(p => p.Key.Equals("HOME", StringComparison.OrdinalIgnoreCase)).Value switch
                { "/repo" => 1, "/night" => 2, _ => 3 }));
        var window = await WithAccounts(machine, new("HOME", async (process, _, _, ct) =>
        {
            var code = await process.RunAsync(["discover"], (_, exit, _) => exit(), ct);
            return new(AccountPhase.SignedIn, "Day")
            {
                Catalog = [code switch { 1 => new("asked", 65000) { Efforts = ["careful"] }, 2 => new("small", 4000), _ => new("wrong", 8000) }],
            };
        }));
        async Task<IReadOnlyList<CastVerdict>> Verdict(string? pin, string? fallback = null, string? model = "small")
        {
            var role = new RoleCast("builder", new("scripted", "asked", Account: pin), [new("scripted", model, Account: fallback)]);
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
                var scoped = pinned[1].ScopedAccounts!["day"];
                Assert.Equal(AccountPhase.SignedIn, scoped.Phase);
                var model = Assert.Single(scoped.Catalog!);
                Assert.Equal("asked", model.Name);
                Assert.Equal(65000, model.Window);
                Assert.Equal(["careful"], model.Efforts);
                Assert.NotNull(Assert.Single(pinned[1].Models, m => m.Name == "small").Unavailable);
                break;
            }
            await changed.WaitAsync(bound.Token);
        }
        Assert.Equal("roles.pinned", (await Verdict("day", "night"))[1].SaveProblem);
        var incomplete = await Verdict("day", model: null);
        Assert.True(incomplete[0].CanSave);
        Assert.False(incomplete[1].CanSave);
        Assert.Equal("roles.resolve", incomplete[1].SaveProblem);
        Assert.Null((await Verdict(null))[1].Problem);
        Assert.Null((await Press(window, "home", "preview", new { role = "builder", repository = "app" })).Refusal);
    }

    [Fact]
    public async Task A_role_home_does_not_borrow_the_machine_homes_discovery()
    {
        report = report with { Models = ["small"] };
        var window = await WithAccounts("""
            {"version":1,"accounts":{"scripted":[{"name":"day","env":{}}]},
             "defaults":{"env":{"HOME":"/machine"},"cast":{"provider":"scripted","model":"asked","account":"day"}},
             "roles":{"builder":{"env":{"HOME":"/role"}}}}
            """);
        await Account(window, "scripted", a => a.Ready);
        Assert.NotNull((await Press(window, "home", "preview", new { role = "other" })).Refusal);
        Assert.Null((await Press(window, "home", "preview", new { role = "builder" })).Refusal);
    }

    [Fact]
    public async Task A_reported_login_deadline_expires_in_the_open_window_without_another_program()
    {
        var end = clock.Now.AddMinutes(2);
        report = report with { Expires = end };
        var window = await WithAccounts();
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
        var window = await WithAccounts(access: new("HOME", async (_, login, prompt, ct) =>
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
        }));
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

    [Fact]
    public async Task A_second_account_signs_in_right_after_it_is_added_and_leaves_the_first_alone()
    {
        var login = new TaskCompletionSource<string>();
        var release = new TaskCompletionSource();
        string folder = "";
        programs.Register("where", (io, _) =>
        {
            folder = io.Environment.Single(p => p.Key.Equals("HOME", StringComparison.OrdinalIgnoreCase)).Value;
            return Task.FromResult(0);
        });
        var window = await WithAccounts(access: new("HOME", async (process, signing, prompt, ct) =>
        {
            await process.RunAsync(["where"], (_, exit, _) => exit(), ct);
            if (!signing) return folder.EndsWith("/day", StringComparison.Ordinal) ? report : new(AccountPhase.SignedOut);
            login.TrySetResult(folder);
            prompt(new("https://example.org/login"));
            await release.Task.WaitAsync(ct);
            return new(AccountPhase.SignedIn, "Night", ["asked"]);
        }));
        AccountView[] Read() => [.. window.Open(new("settings")).Snapshot!.Rows.Single(r => r.Id == "accounts").Providers!.Single().Accounts];
        Task<AccountView> Named(string name, Func<AccountView, bool> ready) => Observe(window, _ => Read().SingleOrDefault(a => a.Name == name) is { } item && ready(item) ? item : null);
        var homes = window.Open(new("settings")).Snapshot!.Rows.Single(r => r.Id == "accounts").Providers!.Single().Homes!;
        Assert.StartsWith(home.Path.Text, homes);
        await Press(window, "accounts", "inspect");
        await Named("day", a => a.Ready);
        var apart = homes + "/0a1b2c3d";
        await ReplaceAccounts(window, $$$"""[{"name":"day","env":{"HOME":"/agent-home/day"}},{"name":"night","env":{"HOME":"{{{apart}}}"}}]""");
        Assert.Null((await Press(window, "accounts", "login", new { provider = "scripted", account = "night" })).Refusal);
        Assert.Equal(apart, await login.Task.WaitAsync(bound.Token));
        var waiting = await Named("night", a => a.Prompt is not null);
        Assert.Equal((SignInStep.Waiting, false, apart), (waiting.Step, waiting.Local, waiting.Home));
        release.SetResult();
        Assert.Equal("Night", (await Named("night", a => a.Ready)).Identity);
        var day = Read()[0];
        Assert.Equal(("Day", true, (SignInStep?)null), (day.Identity, day.Ready, day.Step));
    }
}
