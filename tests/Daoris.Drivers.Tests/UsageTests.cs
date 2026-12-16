using System.Globalization;
using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Drivers.Tests;

public class UsageReadsTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    static DateTimeOffset At(int day, int hour) => new(2026, 12, day, hour, 0, 0, TimeSpan.Zero);

    static string Claude(string windows) =>
        "{\"type\":\"control_response\",\"response\":{\"subtype\":\"success\",\"request_id\":\"x\",\"response\":{\"rate_limits\":" + windows + "}}}";

    static readonly string ClaudeStandard = Claude("""{"five_hour":{"utilization":12.5,"resets_at":"2026-12-01T12:00:00Z"},"seven_day":{"utilization":40,"resets_at":"2026-12-05T00:00:00Z"}}""");
    const string CodexStandard = """{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":20,"windowDurationMins":300,"resetsAt":1796130000},"secondary":{"usedPercent":55,"windowDurationMins":10080,"resetsAt":1796400000}}}}""";

    public static TheoryData<string, string, string> Rows => new()
    {
        { "claude", ClaudeStandard, "300 0.125 2026-12-01T12; 10080 0.4 2026-12-05T00" },
        // an unopened window (nothing used, no reset) resets a full length from now
        { "claude", Claude("{\"five_hour\":{\"utilization\":0,\"resets_at\":null},\"seven_day_opus\":{\"utilization\":0,\"resets_at\":null}}"),
            "300 0 2026-12-01T14; 10080/opus 0 2026-12-08T09" },
        // a window with use and no reset cannot be placed, so it is left out
        { "claude", Claude("{\"five_hour\":{\"utilization\":50,\"resets_at\":null},\"seven_day\":{\"utilization\":10,\"resets_at\":\"2026-12-05T00:00:00Z\"}}"),
            "10080 0.1 2026-12-05T00" },
        { "claude", Claude("{\"extra_usage\":{\"utilization\":3}}"), "extra 0.03 -" },
        { "claude", Claude("{\"five_hour\":{\"utilization\":250,\"resets_at\":\"2026-12-01T12:00:00Z\"}}"), "300 1 2026-12-01T12" },
        { "claude", "{\"type\":\"control_response\",\"response\":{\"subtype\":\"error\",\"error\":\"nope\"}}", "" },
        { "claude", "{\"type\":\"assistant\"}", "not an answer" },
        { "codex", CodexStandard, "300 0.2 2026-12-01T13; 10080 0.55 2026-12-04T16" },
        { "codex", "{\"id\":2,\"error\":{\"message\":\"nope\"}}", "" },
        // a reset out of range (milliseconds, not seconds) places nothing: its window is left out, and the read never throws
        { "codex", "{\"id\":2,\"result\":{\"rateLimits\":{\"primary\":{\"usedPercent\":20,\"windowDurationMins\":300,\"resetsAt\":1796130000000},\"secondary\":{\"usedPercent\":55,\"windowDurationMins\":10080,\"resetsAt\":1796400000}}}}", "10080 0.55 2026-12-04T16" },
        // Claude's live windows (a fraction, a reset in seconds) by the same rule
        { "live", "{\"sessionUpdate\":\"usage_update\",\"_meta\":{\"_claude/rateLimit\":{\"unifiedWindows\":{\"five_hour\":{\"utilization\":0.5},\"seven_day\":{\"utilization\":0.2,\"resetsAt\":1796400000000},\"seven_day_opus\":{\"utilization\":0}}}}}", "10080/opus 0 2026-12-08T09" },
        { "stub", "{\"windows\":[{\"lengthMinutes\":300,\"used\":0.25,\"resetsAt\":null}]}", "300 0.25 -" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void A_line_of_a_probe_reads_as_windows_or_as_not_the_answer(string agent, string line, string expected)
    {
        var read = agent switch { "claude" => UsageReads.Claude(line, Now)?.Windows, "codex" => UsageReads.Codex(line, Now)?.Windows,
            "live" => AcpShapes.LiveWindows(JsonNode.Parse(line)!.AsObject(), Now), _ => TestAgents.ReadStubUsage(line, Now)?.Windows };
        var shown = read is null ? "not an answer" : string.Join("; ", read.Select(w =>
        {
            var period = w.Extra ? "extra" : w.Length?.TotalMinutes.ToString(CultureInfo.InvariantCulture);
            var bucket = w.Bucket is { } b ? "/" + b.Name : "";
            return FormattableString.Invariant($"{period}{bucket} {w.UsedShare:0.###} {(w.ResetsAt is { } r ? r.ToString("yyyy-MM-ddTHH") : "-")}");
        }));
        Assert.Equal(expected, shown);
    }

    [Theory]
    [InlineData("Claude", UsageSource.Cli)]
    [InlineData("Codex", UsageSource.AppServer)]
    public void A_standard_reading_names_its_source_and_keeps_both_durations(string provider, UsageSource source)
    {
        var read = provider == "Claude" ? UsageReads.Claude(ClaudeStandard, Now) : UsageReads.Codex(CodexStandard, Now);
        Assert.Equal(source, read!.Source);
        Assert.Equal([TimeSpan.FromHours(5), TimeSpan.FromDays(7)], read.Windows.Select(w => w.Length!.Value));
    }

    [Fact]
    public void Claude_s_per_model_week_has_a_bucket_in_the_model_group()
    {
        var read = UsageReads.Claude(Claude("""{"seven_day_opus":{"utilization":40,"resets_at":"2026-12-05T00:00:00Z"}}"""), Now);
        var week = Assert.Single(read!.Windows);
        Assert.Equal(new UsageBucket("opus", "models"), week.Bucket);
        Assert.Equal((TimeSpan.FromDays(7), 0.4, At(5, 0)), (week.Length, week.UsedShare, week.ResetsAt));
    }
}

[Trait("Category", "Process")]
public class UsageAndSignInTests : IAsyncLifetime
{
    readonly Harness h = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => h.DisposeAsync().AsTask();

    int Reads(string home) => File.Exists(Path.Combine(home, "usage-reads")) ? File.ReadAllLines(Path.Combine(home, "usage-reads")).Length : 0;

    [Fact]
    public async Task A_read_records_the_windows_as_readouts_and_returns_them()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var used = await h.Fleet.ReadUsageAsync(account, CancellationToken.None);
        Assert.Equal(0.25, Assert.Single(used!.Windows).UsedShare);
        var stored = Assert.Single(h.Accounts.List().Single().Windows);
        Assert.Equal((WindowUse.FiveHours, UsageSource.Cli, h.Clock.Now), (stored.Window.Length, stored.Source, stored.ObservedAt));
    }

    [Fact]
    public async Task Reads_of_one_account_at_a_time_share_one_process()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var hold = Path.Combine(h.Home("a"), "usage-hold");
        File.WriteAllText(hold, "");
        var pending = Enumerable.Range(0, 4).Select(_ => h.Fleet.ReadUsageAsync(account, CancellationToken.None)).ToList();
        Assert.All(pending, p => Assert.False(p.IsCompleted));
        File.Delete(hold);
        var reads = await Task.WhenAll(pending);
        Assert.All(reads, r => Assert.NotNull(r));
        Assert.Equal(1, Reads(h.Home("a")));
    }

    [Fact]
    public async Task An_account_at_its_limit_is_never_read()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        h.Accounts.Record(account, new Limited(h.Clock.Now, null, h.Clock.Now.AddHours(2), "You've hit your session limit"));
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(0, Reads(h.Home("a")));
    }

    [Fact]
    public async Task A_failed_read_keeps_what_the_account_had_and_waits_out_a_backoff_before_trying_again()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        File.WriteAllText(Path.Combine(h.Home("a"), "usage.json"), "{\"windows\":[{\"lengthMinutes\":300,\"used\":0.5,\"resetsAt\":null}]}");
        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));

        File.WriteAllText(Path.Combine(h.Home("a"), "usage.json"), "{\"windows\":[]}");
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(0.5, h.Accounts.List().Single().Windows.Single().Window.UsedShare);

        File.WriteAllText(Path.Combine(h.Home("a"), "usage.json"), "{\"windows\":[{\"lengthMinutes\":300,\"used\":0.6,\"resetsAt\":null}]}");
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(2, Reads(h.Home("a")));

        h.Clock.Now = h.Clock.Now.AddMinutes(1);
        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(0.6, h.Accounts.List().Single().Windows.Single().Window.UsedShare);
    }

    void Empty(string home) => File.WriteAllText(Path.Combine(home, "usage.json"), "{\"windows\":[]}");

    static void Credentials(string home, long expires) =>
        File.WriteAllText(Path.Combine(home, ".credentials.json"), new System.Text.Json.Nodes.JsonObject { ["claudeAiOauth"] = new System.Text.Json.Nodes.JsonObject { ["accessToken"] = "a", ["refreshToken"] = "r", ["expiresAt"] = expires } }.ToJsonString());

    [Fact]
    public async Task A_read_that_gets_nothing_says_why_in_words_a_limit_an_empty_answer_a_backoff_and_a_kind_with_no_probe()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        h.Accounts.Record(account, new Limited(h.Clock.Now, null, h.Clock.Now.AddHours(2), "x"));
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        var limited = h.Fleet.WhyNoUsage(account)!.Words;
        Assert.Equal(("agents.read.limited", h.Clock.Now.AddHours(2)), (limited.Key, limited.Times!["until"]));

        var other = await h.SignedIn(TestAgents.Stub, "b");
        Empty(h.Home("b"));
        Assert.Null(await h.Fleet.ReadUsageAsync(other, CancellationToken.None));
        Assert.Equal("agents.read.empty", h.Fleet.WhyNoUsage(other)!.Words.Key);
        Assert.Null(await h.Fleet.ReadUsageAsync(other, CancellationToken.None));
        var backoff = h.Fleet.WhyNoUsage(other)!.Words;
        Assert.Equal(("agents.read.backoff", "1", "agents.read.empty"), (backoff.Key, backoff.Args!["n"], backoff.Parts!["last"].Key));
        Assert.True(backoff.Times!["until"] > h.Clock.Now);

        var keyed = h.Accounts.Add(TestAgents.StubNoModes, h.Home("k"));
        Assert.Null(await h.Fleet.ReadUsageAsync(keyed, CancellationToken.None));
        Assert.Equal("agents.read.no-probe", h.Fleet.WhyNoUsage(keyed)!.Words.Key);
    }

    [Fact]
    public async Task A_read_whose_agent_dies_says_its_exit_code_and_last_error_line_without_a_machine_path_and_a_timeout_says_so()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        File.WriteAllText(Path.Combine(h.Home("a"), "usage-fails"), "");
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        var died = h.Fleet.WhyNoUsage(account)!.Words;
        Assert.Equal(("agents.read.exited", "3"), (died.Key, died.Args!["code"]));
        Assert.Contains("boom", died.Args["last"]);
        Assert.DoesNotContain("secret", died.Args["last"]);   // the path has a space in it: none of its name is left
        Assert.DoesNotContain("sk-ant", died.Args["last"]);
        Assert.DoesNotContain("pw@", died.Args["last"]);

        await using var slow = new Harness(with: o => o with { ReadTimeout = TimeSpan.Zero });
        var late = slow.Accounts.Add(TestAgents.Stub, slow.Home("a"));
        Assert.Null(await slow.Fleet.ReadUsageAsync(late, CancellationToken.None));
        Assert.Equal("agents.read.timeout", slow.Fleet.WhyNoUsage(late)!.Words.Key);
    }

    [Theory]
    [InlineData("\"refreshToken\":\"\"", "")]
    [InlineData("\"refreshToken\":\"r\"", ",\"refreshTokenExpiresAt\":1500000000000")]
    public async Task A_login_that_cannot_be_renewed_is_signed_out_with_words_and_never_read_again(string refresh, string more)
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        File.WriteAllText(Path.Combine(h.Home("a"), ".credentials.json"), "{\"claudeAiOauth\":{\"accessToken\":\"a\"," + refresh + ",\"expiresAt\":946684800000" + more + "}}");
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(("agents.read.dead-login", AccountState.SignedOut, 0), (h.Fleet.WhyNoUsage(account)!.Words.Key, h.Accounts.List().Single().State, Reads(h.Home("a"))));
    }

    [Fact]
    public async Task A_renewal_that_empties_the_stored_sign_in_has_it_put_back_and_is_no_sign_out()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        Credentials(h.Home("a"), 946684800000);
        File.WriteAllText(Path.Combine(h.Home("a"), "usage-empties"), "");
        var before = File.ReadAllBytes(Path.Combine(h.Home("a"), ".credentials.json"));
        await h.Fleet.ReadUsageAsync(account, CancellationToken.None);
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(h.Home("a"), ".credentials.json")));
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
    }

    [Fact]
    public async Task The_machine_account_is_never_renewed_by_a_read_the_press_included_and_says_it_updates_when_Claude_next_runs_and_is_read_while_fresh()
    {
        await using var m = new Harness(adapters: root => [.. TestAgents.All, new StubAdapter(new AgentId("stub-machine"), machine: Path.Combine(root, "machine-home"))]);
        var account = m.Accounts.Add(new AgentId("stub-machine"), Directory.CreateDirectory(m.Home("machine-home")).FullName);
        m.Accounts.Record(account, new SignedIn(m.Clock.Now));
        Credentials(m.Home("machine-home"), 946684800000);
        foreach (var read in new[] { m.Fleet.ReadUsageAsync(account, CancellationToken.None), m.Fleet.ReadNowAsync(account, CancellationToken.None) })
        {
            Assert.Null(await read);
            Assert.Equal("agents.read.machine-expiring", m.Fleet.WhyNoUsage(account)!.Words.Key);
        }
        Assert.False(File.Exists(Path.Combine(m.Home("machine-home"), "usage-reads")));
        Credentials(m.Home("machine-home"), 4102444800000);
        Assert.NotNull(await m.Fleet.ReadNowAsync(account, CancellationToken.None));
    }

    [Fact]
    public async Task An_empty_read_returns_its_failure_kind_with_the_existing_words_in_both_languages()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        Empty(h.Home("a"));
        var failed = await h.Fleet.ReadAsync(account, owner: false, CancellationToken.None);
        Assert.Equal((null, "agents.read.empty"), (failed.Used, failed.Why!.Key));
        Assert.Equal((UsageFailureKind.UsageUnavailable, UsageSource.Cli), (failed.Failure!.Kind, failed.Source));
        using var words = typeof(Accounts).Assembly.GetManifestResourceStream("Daoris.Drivers.Words.json")!;
        var catalogue = JsonNode.Parse(words)!;
        foreach (var failure in Enum.GetValues<UsageFailureKind>().Select(UsageFailure.Of).Append(failed.Failure))
            Assert.All(new[] { "en", "zh" }, language => Assert.False(string.IsNullOrWhiteSpace(catalogue[failure.Words.Key]?[language]?.GetValue<string>()), failure.Words.Key));
        File.Delete(Path.Combine(h.Home("a"), "usage.json"));
        var ok = await h.Fleet.ReadAsync(account, owner: true, CancellationToken.None);
        Assert.Equal((true, null), (ok.Used is not null, ok.Why));
    }

    [Fact]
    public async Task The_owner_s_press_that_gets_nothing_leaves_the_automatic_backoff_as_it_was()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        Empty(h.Home("a"));
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Null(await h.Fleet.ReadNowAsync(account, CancellationToken.None));
        Assert.Null(await h.Fleet.ReadNowAsync(account, CancellationToken.None));
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal("1", h.Fleet.WhyNoUsage(account)!.Words.Args!["n"]);   // still the one failure of the automatic read
    }

    [Fact]
    public async Task A_refresh_token_expiry_a_seconds_value_never_makes_a_live_login_dead()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        File.WriteAllText(Path.Combine(h.Home("a"), ".credentials.json"), "{\"claudeAiOauth\":{\"accessToken\":\"a\",\"refreshToken\":\"r\",\"expiresAt\":946684800000,\"refreshTokenExpiresAt\":4102444800}}");
        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
    }

    [Fact]
    public async Task Each_failed_read_writes_one_line_to_the_log_with_its_reason_and_no_path()
    {
        var log = new List<string>();
        await using var logged = new Harness(with: o => o with { Log = line => { lock (log) log.Add(line); } });
        var account = await logged.SignedIn(TestAgents.Stub, "a");
        File.WriteAllText(Path.Combine(logged.Home("a"), "usage-fails"), "");
        await logged.Fleet.ReadUsageAsync(account, CancellationToken.None);
        var line = Assert.Single(log);
        Assert.Contains("agents.read.exited", line);
        Assert.DoesNotContain("secret", line);
        Assert.DoesNotContain("sk-ant", line);
        Assert.DoesNotContain("pw@", line);
        Assert.DoesNotContain(logged.Dir.Path, line);
    }

    [Fact]
    public async Task The_owner_s_read_skips_the_backoff_and_the_limit_and_renews_an_expiring_sign_in_where_an_automatic_read_does_not()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        Empty(h.Home("a"));
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));   // a failure: the next automatic read backs off
        File.Delete(Path.Combine(h.Home("a"), "usage.json"));
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.NotNull(await h.Fleet.ReadNowAsync(account, CancellationToken.None));

        h.Accounts.Record(account, new Limited(h.Clock.Now, null, h.Clock.Now.AddHours(2), "x"));
        Assert.NotNull(await h.Fleet.ReadNowAsync(account, CancellationToken.None));

        var expiring = await h.SignedIn(TestAgents.Stub, "e");
        Credentials(h.Home("e"), 946684800000);
        Assert.NotNull(await h.Fleet.ReadNowAsync(expiring, CancellationToken.None));
        Assert.True(File.Exists(Path.Combine(h.Home("e"), "usage-reads")));
    }

    [Fact]
    public async Task A_read_that_runs_past_its_deadline_on_the_fleet_s_clock_keeps_the_old_value_and_does_not_throw()
    {
        var account = h.Accounts.Add(TestAgents.Stub, h.Home("a"));
        h.Accounts.Record(account, new Used(h.Clock.Now, [new WindowUse(WindowUse.FiveHours, 0.3, null)], UsageSource.Cli));
        Directory.CreateDirectory(h.Home("a"));
        File.WriteAllText(Path.Combine(h.Home("a"), "usage-hold"), "");   // the agent's read never answers
        var reading = h.Fleet.ReadUsageAsync(account, CancellationToken.None);
        var limit = new AgentFleetOptions().ReadTimeout;
        await h.Clock.UntilWaiting(h.Clock.Now + limit, Patience.Token);   // the read's deadline is set, on the fleet's clock and not the wall's
        h.Clock.Now += limit;
        Assert.Null(await reading.WaitAsync(Harness.Guard));
        Assert.Equal(0.3, h.Accounts.List().Single().Windows.Single().Window.UsedShare);
        Assert.Equal("agents.read.timeout", h.Fleet.WhyNoUsage(account)!.Words.Key);
    }

    [Fact]
    public async Task Signing_in_asks_the_agent_for_a_session_and_authenticates_only_when_it_is_refused_for_want_of_it_reporting_each_phase_it_reaches()
    {
        var account = h.Accounts.Add(TestAgents.Stub, h.Home("a"));
        var seen = new List<SignInPhase>();
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None, seen.Add));
        Assert.Equal([SignInPhase.Starting], seen);   // signed in: the start alone
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "authenticated")));

        File.WriteAllText(Path.Combine(h.Home("a"), "signed-out"), "");
        File.WriteAllText(Path.Combine(h.Home("a"), "login-refused"), "");
        Assert.False(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);

        File.WriteAllText(Path.Combine(h.Home("a"), "login-crashed"), "");   // any other failure of the login is a stopped sign-in that says so, not a refusal
        File.Delete(Path.Combine(h.Home("a"), "login-refused"));
        Assert.Equal(SignInWhy.LoginFailed, (await Assert.ThrowsAsync<SignInStopped>(() => h.Fleet.SignInAsync(account, CancellationToken.None))).Why);
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);
        File.Delete(Path.Combine(h.Home("a"), "login-crashed"));
        seen.Clear();
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None, seen.Add));
        Assert.Equal([SignInPhase.Starting, SignInPhase.Browser, SignInPhase.Checking], seen);   // it asked for authentication: the browser, then the check
        Assert.Equal("stub-login", File.ReadAllText(Path.Combine(h.Home("a"), "authenticated")));
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
    }
}
