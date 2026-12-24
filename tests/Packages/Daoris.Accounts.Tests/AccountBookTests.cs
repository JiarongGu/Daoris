using Daoris.Runtime;
using static Daoris.Accounts.Tests.Desk;

namespace Daoris.Accounts.Tests;

/// <summary>The accounts of a host that has none of the runtime, its settings or its record.</summary>
public sealed class AccountBookTests
{
    [Fact]
    public async Task Closing_the_book_stops_site_discovery_even_when_the_host_stays_open()
    {
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<Daoris.Hal.Protocol.ProgramSites?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var desk = new Desk(new() { Sites = ct => { started.SetResult(ct); return release.Task.WaitAsync(ct); } });
        Assert.True(desk.Book.Press("inspect", "show", null, null, null));
        var discovery = await started.Task.WaitAsync(Patience.Token);
        Assert.False(discovery.IsCancellationRequested);
        var ending = desk.DisposeAsync();
        var stopped = discovery.IsCancellationRequested;
        release.SetResult(null);
        await ending;
        Assert.True(stopped);
    }

    const string Page = "https://example.org/start?client=1&state=s1&redirect_uri=http%3A%2F%2Flocalhost%3A41277%2Fauth%2Fcallback",
        Back = "http://localhost:41277/auth/callback?code=c&state=s1";

    static AccountAccess Reads(string? home, string? siteHome = null) =>
        new(home, (_, _, _, _) => Task.FromResult(new AccountReport(AccountPhase.SignedIn, "Me", ["small"]))) { SiteHome = siteHome };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_home_and_editor_follow_the_systems_variable_names(bool fold)
    {
        await using var desk = new Desk(new(fold ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal), ("local", Reads("HOME")));
        desk.Book.Configure([("local", Named("day", null, ("Home", "/profile")))]);
        Assert.Equal(fold, desk.Provider("local").IgnoreCase);
        Assert.Equal(fold, Assert.Single(desk.Provider("local").Accounts).CanConnect);
    }

    [Theory]
    [InlineData("local", "HOME", "/work", "accounts.siteUnsupported")]
    [InlineData("away", "WORK_HOME", "C:/work", "accounts.siteHome")]
    [InlineData("away", "WORK_HOME", "~/work", null)]
    [InlineData("away", "OTHER", "", null)]
    public async Task An_account_says_at_once_that_its_driver_or_its_home_cannot_be_at_the_site(string provider, string name, string value, string? problem)
    {
        await using var desk = new Desk(new(), ("local", Reads("HOME")), ("away", Reads("WORK_HOME", "~/.work")));
        desk.Book.Configure([(provider, Named("day", StandInHost.Hill, (name, value)))]);
        var account = Assert.Single(desk.Provider(provider).Accounts);
        Assert.Equal((problem, problem is null, StandInHost.Hill), (account.Problem, account.CanConnect, account.Site));
    }

    [Theory]
    [InlineData("/day", false)]
    [InlineData("/night", true)]
    public async Task A_changed_account_waits_for_the_program_that_still_has_its_home(string home, bool together)
    {
        var (first, leave, second) = (new TaskCompletionSource(), new TaskCompletionSource(), new TaskCompletionSource());
        var reads = 0;
        var access = new AccountAccess("HOME", async (process, _, _, ct) =>
        {
            if (Interlocked.Increment(ref reads) > 1) second.TrySetResult();
            else
            {
                first.SetResult();
                // A program that is told to end takes a moment to put its sign-in away.
                await leave.Task;
            }
            return new(AccountPhase.SignedIn);
        });
        await using var desk = new Desk(new StandInHost(), ("local", access));
        desk.Book.Configure([("local", Named("day", null, ("HOME", "/day")))]);
        Assert.True(desk.Book.Press("inspect", "look", null, null, null));
        await first.Task.WaitAsync(Patience.Token);
        desk.Book.Configure([("local", Named("day", null, ("HOME", home), ("TOOL", "new")))]);
        try
        {
            if (together) await second.Task.WaitAsync(Patience.Token);
            else await Assert.ThrowsAsync<TimeoutException>(() => second.Task.WaitAsync(TimeSpan.FromMilliseconds(300)));
        }
        finally { leave.SetResult(); }
        await second.Task.WaitAsync(Patience.Token);
        await desk.Until("local", a => a.ReadAt is not null);
    }

    [Fact]
    public async Task An_account_is_read_apart_only_where_a_place_gives_it_another_home()
    {
        await using var desk = new Desk(new(), ("local", Reads("HOME")));
        desk.Book.Configure([("local", Named("day", null, ("HOME", "/day")))]);
        Assert.False(desk.Book.Look("local", Named("day", null, ("HOME", "/day"), ("TOOL", "role"))).Apart);

        var role = Named("day", null, ("HOME", "/role"));
        Assert.Equal("look", desk.Book.Look("local", role, "look").Operation);
        await desk.Until("local", _ => desk.Book.Look("local", role).Report.Phase == AccountPhase.SignedIn);
        Assert.True(desk.Book.Look("local", role).Apart);
        Assert.Equal(AccountPhase.Unchecked, Assert.Single(desk.Provider("local").Accounts).Report.Phase);
    }

    [Fact]
    public async Task A_sign_in_beside_this_system_runs_there_and_takes_the_address_its_page_could_not_open()
    {
        var arrived = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new StandInHost();
        host.Programs["ask"] = async input => { arrived.TrySetResult(await input.ReadLineAsync()); return 0; };
        host.Programs["tool"] = async _ => { await arrived.Task; return 0; };
        await using var desk = new Desk(host, ("away", new("WORK_HOME", async (process, login, show, ct) =>
        {
            if (login) show(new(Page));
            await process.RunAsync(["tool", "login"], (_, exit, _) => exit(), ct);
            process.Authenticated();
            return process.Identified(new(AccountPhase.SignedIn, "Hill", ["small"]));
        }) { SiteHome = "~/.work" }));
        desk.Book.Configure([("away", Named("day", StandInHost.Hill, ("TOOL", "own")))]);

        Assert.True(desk.Book.Press("login", "one", "away", "day", null));
        Assert.True((await desk.Until("away", a => a.Prompt is not null)).Prompt!.Returns);
        Assert.False(desk.Book.Press("return", "other", "away", "day", "another", address: Back));
        Assert.True(desk.Book.Press("return", "two", "away", "day", "one", address: Back.Replace("s1", "s2")));
        await desk.Until("away", a => a.Prompt?.Problem == AccountProblem.ReturnWrong);
        Assert.True(desk.Book.Press("return", "three", "away", "day", "one", address: $" {Back}\n"));

        Assert.Equal(Back, await arrived.Task.WaitAsync(Patience.Token));
        var signed = await desk.Until("away", a => a.Operation is null);
        Assert.Equal(("Hill", null, true), (signed.Identity(), signed.Prompt, signed.Ready(signed.Report.Phase)));
        var start = host.Started.First(s => s.Command[0] == "tool");
        Assert.Equal((StandInHost.Hill, "/people/me", "//hill/people/me/.work"), (start.Site, start.Folder, start.Home));
        Assert.Equal(["HOME=/people/me", "PATH=/hill/bin", "TOOL=own", "WORK_HOME=/people/me/.work"],
            start.Environment.Select(v => $"{v.Key}={v.Value}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_sign_in_the_provider_took_stays_when_the_reading_after_it_is_cut_short()
    {
        var (logins, checks) = (0, 0);
        await using var desk = new Desk(new(), ("local", new("HOME", async (process, login, _, ct) =>
        {
            if (process.StatusOnly) { checks++; return new(AccountPhase.SignedIn, "Night"); }
            if (login) { logins++; process.Authenticated(); }
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        })));
        desk.Book.Configure([("local", Named("day", null, ("HOME", "/day")))]);
        Assert.True(desk.Book.Press("login", "one", "local", "day", null));
        Assert.True(desk.Book.Press("cancel", "two", "local", "day", "one"));

        var cut = await desk.Until("local", a => a.Operation is null);
        Assert.Equal(("Night", AccountProblem.DiscoveryCancelled, AccountPhase.SignedIn), (cut.Identity(), cut.Problem, cut.Report.Phase));
        Assert.False(cut.Ready(cut.Report.Phase));
        Assert.Equal((1, 1), (logins, checks));
    }

    [Theory]
    [InlineData("  http://127.0.0.1:41277/auth/callback?state=s1&code=c\n", true)]
    [InlineData("http://localhost:41277/auth/callback?error=denied&state=s1", true)]
    [InlineData("http://localhost:41277/auth/callback?code=c&state=other", false)]
    [InlineData("http://localhost:41277/auth/callback?state=s1", false)]
    [InlineData("http://localhost:41278/auth/callback?code=c&state=s1", false)]
    [InlineData("http://localhost:41277/cancel?code=c&state=s1", false)]
    [InlineData("http://example.org:41277/auth/callback?code=c&state=s1", false)]
    [InlineData("https://localhost:41277/auth/callback?code=c&state=s1", false)]
    [InlineData("http://x@localhost:41277/auth/callback?code=c&state=s1", false)]
    [InlineData("the page", false)]
    public void Only_the_end_of_the_sign_in_under_way_is_taken_as_its_address(string given, bool taken) =>
        Assert.Equal(taken, SignInReturn.Accept(Page, given) is not null);

    /// <summary>Sessions already on record name their account by these.</summary>
    [Theory]
    [InlineData("/homes/day", null, null, "cbe5c3b5e6848bc6f8465ec4ba6a74bf7556bde914a30b65ec8360d2c83f4050")]
    [InlineData("/homes/day", "Day", null, "924b8f21552e9748703db0067e4704745db1977be5d2c84c4037c8fe90de8723")]
    [InlineData("~/.codex", "\u6653+1@example.org", "hill:1", "27fb02cf269a88f2bbb7afa6408e5bc95b2b73497a779405e65de7e7c40db013")]
    public void A_fingerprint_keeps_its_form(string home, string? identity, string? site, string id) => Assert.Equal(id, Account.Id(home, identity, site));

    [Theory]
    [InlineData(Page, 41277)]
    [InlineData("https://example.org/start", null)]
    [InlineData("https://example.org/start?redirect_uri=https%3A%2F%2Fexample.org%2Fdone", null)]
    public void A_sign_in_returns_here_only_where_its_page_says_so(string page, int? port) => Assert.Equal(port, SignInReturn.Of(page)?.Port);

    [Fact]
    public void A_check_counts_once_however_often_it_is_shown_and_a_turn_at_the_limit_outlasts_it()
    {
        var at = DateTimeOffset.UnixEpoch;
        var check = new AccountReading("day", true, new(AccountPhase.SignedIn, "Me", Usage: [new("allowed", Utilization: .2, Window: "week")]), ReadAt: at, Home: "/day");
        IReadOnlyList<ProviderReading> shown = [new("local", "HOME", [check])];
        var usage = new UsageReadings();
        usage.Take(shown);
        var account = usage.Of(check.Scope("local"));
        // A run reports at the very time of the check. Showing the check again does not put its figure back.
        account.Record(new("allowed", Utilization: .4, Window: "week"), at);
        usage.Take([.. shown]);
        Assert.Equal(.4, Assert.Single(account.Windows).Quota.Utilization);

        account.Ended(new(at, at.AddHours(1)), at.AddMinutes(1));
        usage.Take([.. shown]);
        Assert.Equal([AccountPhase.Limited, AccountPhase.SignedIn], new[] { 2, 61 }.Select(m => account.PhaseAt(AccountPhase.SignedIn, at.AddMinutes(m))));
        Assert.Null(usage.Find(AccountScope.Of("local", "night", null)));
    }
}

static class Readings
{
    public static string? Identity(this AccountReading account) => account.Report.Identity;
}
