using Xunit;

namespace Daoris.Agents.Tests;

public class UsageReadsTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    static DateTimeOffset At(int day, int hour) => new(2026, 12, day, hour, 0, 0, TimeSpan.Zero);

    static string Claude(string windows) =>
        "{\"type\":\"control_response\",\"response\":{\"subtype\":\"success\",\"request_id\":\"x\",\"response\":{\"rate_limits\":" + windows + "}}}";

    public static TheoryData<string, string, string> Rows => new()
    {
        { "claude", Claude("{\"five_hour\":{\"utilization\":12.5,\"resets_at\":\"2026-12-01T12:00:00Z\"},\"seven_day\":{\"utilization\":40,\"resets_at\":\"2026-12-05T00:00:00Z\"}}"),
            "five_hour 0.125 2026-12-01T12; seven_day 0.4 2026-12-05T00" },
        // an unopened window (nothing used, no reset) resets a full length from now
        { "claude", Claude("{\"five_hour\":{\"utilization\":0,\"resets_at\":null},\"seven_day_opus\":{\"utilization\":0,\"resets_at\":null}}"),
            "five_hour 0 2026-12-01T14; seven_day_opus 0 2026-12-08T09" },
        // a window with use and no reset cannot be placed, so it is left out
        { "claude", Claude("{\"five_hour\":{\"utilization\":50,\"resets_at\":null},\"seven_day\":{\"utilization\":10,\"resets_at\":\"2026-12-05T00:00:00Z\"}}"),
            "seven_day 0.1 2026-12-05T00" },
        { "claude", Claude("{\"extra_usage\":{\"utilization\":3}}"), "extra 0.03 -" },
        { "claude", Claude("{\"five_hour\":{\"utilization\":250,\"resets_at\":\"2026-12-01T12:00:00Z\"}}"), "five_hour 1 2026-12-01T12" },
        { "claude", "{\"type\":\"control_response\",\"response\":{\"subtype\":\"error\",\"error\":\"nope\"}}", "" },
        { "claude", "{\"type\":\"assistant\"}", "not an answer" },
        { "codex", "{\"id\":2,\"result\":{\"rateLimits\":{\"primary\":{\"usedPercent\":20,\"windowDurationMins\":300,\"resetsAt\":1796130000},\"secondary\":{\"usedPercent\":55,\"windowDurationMins\":10080,\"resetsAt\":1796400000}}}}",
            "five_hour 0.2 2026-12-01T13; seven_day 0.55 2026-12-04T16" },
        { "codex", "{\"id\":2,\"error\":{\"message\":\"nope\"}}", "" },
        // a reset out of range (milliseconds, not seconds) places nothing: its window is left out, and the read never throws
        { "codex", "{\"id\":2,\"result\":{\"rateLimits\":{\"primary\":{\"usedPercent\":20,\"windowDurationMins\":300,\"resetsAt\":1796130000000},\"secondary\":{\"usedPercent\":55,\"windowDurationMins\":10080,\"resetsAt\":1796400000}}}}", "seven_day 0.55 2026-12-04T16" },
        // Claude's live windows (a fraction, a reset in seconds) by the same rule
        { "live", "{\"sessionUpdate\":\"usage_update\",\"_meta\":{\"_claude/rateLimit\":{\"unifiedWindows\":{\"five_hour\":{\"utilization\":0.5},\"seven_day\":{\"utilization\":0.2,\"resetsAt\":1796400000000},\"seven_day_opus\":{\"utilization\":0}}}}}", "seven_day_opus 0 2026-12-08T09" },
        { "stub", "{\"windows\":[{\"window\":\"five_hour\",\"used\":0.25,\"resetsAt\":null}]}", "five_hour 0.25 -" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void A_line_of_a_probe_reads_as_windows_or_as_not_the_answer(string agent, string line, string expected)
    {
        var read = agent switch { "claude" => UsageReads.Claude(line, Now), "codex" => UsageReads.Codex(line, Now), "live" => AcpShapes.LiveWindows(System.Text.Json.Nodes.JsonNode.Parse(line)!.AsObject(), Now), _ => TestAgents.ReadStubUsage(line, Now) };
        var shown = read is null ? "not an answer"
            : string.Join("; ", read.Select(w => $"{w.Window} {w.UsedShare:0.###} {(w.ResetsAt is { } r ? r.ToString("yyyy-MM-ddTHH") : "-")}"));
        Assert.Equal(expected, shown);
    }
}

[Trait("Category", "Process")]
public class UsageAndSignInTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    int Reads(string home) => File.Exists(Path.Combine(home, "usage-reads")) ? File.ReadAllLines(Path.Combine(home, "usage-reads")).Length : 0;

    [Fact]
    public async Task A_read_records_the_windows_as_readouts_and_returns_them()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var used = await h.Fleet.ReadUsageAsync(account, CancellationToken.None);
        Assert.Equal(0.25, Assert.Single(used!.Windows).UsedShare);
        var stored = Assert.Single(h.Accounts.List().Single().Windows);
        Assert.Equal(("five_hour", "readout", h.Clock.Now), (stored.Window, stored.Source, stored.ObservedAt));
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
        File.WriteAllText(Path.Combine(h.Home("a"), "usage.json"), "{\"windows\":[{\"window\":\"five_hour\",\"used\":0.5,\"resetsAt\":null}]}");
        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));

        File.WriteAllText(Path.Combine(h.Home("a"), "usage.json"), "{\"windows\":[]}");
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(0.5, h.Accounts.List().Single().Windows.Single().UsedShare);

        File.WriteAllText(Path.Combine(h.Home("a"), "usage.json"), "{\"windows\":[{\"window\":\"five_hour\",\"used\":0.6,\"resetsAt\":null}]}");
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(2, Reads(h.Home("a")));

        h.Clock.Now = h.Clock.Now.AddMinutes(1);
        Assert.NotNull(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(0.6, h.Accounts.List().Single().Windows.Single().UsedShare);
    }

    [Fact]
    public async Task A_read_that_runs_out_of_time_keeps_the_old_value_and_does_not_throw()
    {
        using var slow = new Harness(readTimeout: TimeSpan.Zero);
        var account = slow.Accounts.Add(TestAgents.Stub, "a", slow.Home("a"));
        slow.Accounts.Record(account, new Used(slow.Clock.Now, [new WindowUse("five_hour", 0.3, null)]));
        Assert.Null(await slow.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(0.3, slow.Accounts.List().Single().Windows.Single().UsedShare);
    }

    [Fact]
    public async Task Signing_in_asks_the_agent_for_a_session_and_authenticates_only_when_it_is_refused_for_want_of_it()
    {
        var account = h.Accounts.Add(TestAgents.Stub, "a", h.Home("a"));
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "authenticated")));

        File.WriteAllText(Path.Combine(h.Home("a"), "signed-out"), "");
        File.WriteAllText(Path.Combine(h.Home("a"), "login-refused"), "");
        Assert.False(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);

        File.WriteAllText(Path.Combine(h.Home("a"), "login-crashed"), "");   // any other failure of the login is unknown, not a refusal
        File.Delete(Path.Combine(h.Home("a"), "login-refused"));
        Assert.Null(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);
        File.Delete(Path.Combine(h.Home("a"), "login-crashed"));
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal("stub-login", File.ReadAllText(Path.Combine(h.Home("a"), "authenticated")));
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
    }

    [Fact]
    public async Task A_sign_in_reports_its_phases_the_start_alone_where_the_agent_is_signed_in_and_the_browser_then_the_check_where_it_asked_for_authentication()
    {
        var account = h.Accounts.Add(TestAgents.Stub, "p", h.Home("p"));
        var seen = new List<SignInPhase>();
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None, seen.Add));
        Assert.Equal([SignInPhase.Starting], seen);

        File.WriteAllText(Path.Combine(h.Home("p"), "signed-out"), "");
        seen.Clear();
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None, seen.Add));
        Assert.Equal([SignInPhase.Starting, SignInPhase.Browser, SignInPhase.Checking], seen);
    }

    [Fact]
    public async Task An_agent_that_cannot_be_started_leaves_the_account_as_it_was_and_answers_null()
    {
        var account = h.Accounts.Add(AgentId.OpenAiCompatible, "d", h.Home("d"));
        Assert.Null(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Null(await h.Fleet.ReadUsageAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);
    }
}
