using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

public sealed class UsageTests : Rows
{
    static object Counts(long input, long cached, long output, long? total = null) => new
    {
        inputTokens = input, cachedInputTokens = cached, outputTokens = output, reasoningOutputTokens = 0, totalTokens = total ?? input + output
    };
    static Reading Snapshot(Protocol state, object total, string turnId = Rows.turnId, object? last = null) => Codec.Read(state,
        Event("ThreadTokenUsageUpdatedNotification", new { threadId, turnId, tokenUsage = new { total, last = last ?? Counts(8, 1, 2), modelContextWindow = 99 } }));

    [Fact]
    public void A_fill_without_fresh_settings_uses_the_last_observed_model_across_silent_turns()
    {
        var routed = Codec.Read(Begin().State, Event("ModelReroutedNotification",
            new { threadId, turnId, fromModel = "actual", toModel = "other", reason = "highRiskCyberActivity" }));
        var silent = Begin(End(routed.State).State, 8, "silent");
        var next = Begin(End(silent.State, id: "silent").State, 9, "next");
        var measured = Snapshot(next.State, Counts(10, 2, 5), "next");
        Assert.Equal(new Fill(9, 10, 99, "other"), Assert.Single(measured.Reports));
    }

    [Fact]
    public void A_confirmed_turn_without_counts_breaks_the_baseline_until_a_new_boundary()
    {
        var confirmed = Item(Begin().State, new { type = "userMessage", id = "user", clientId = "client", content = Array.Empty<object>() });
        var next = Begin(End(confirmed.State).State, 8, "next");
        var boundary = End(Snapshot(next.State, Counts(50, 20, 12), "next").State, id: "next");
        Assert.Empty(boundary.Reports.OfType<Usage>());
        var last = Snapshot(Begin(boundary.State, 9, "last").State, Counts(62, 21, 17), "last");
        Assert.Equal(new Usage(9, 11, 5), End(last.State, id: "last").Reports.First());
    }

    [Fact]
    public void Ended_turns_cannot_publish_late_items_output_or_usage_or_cut_the_next_turn()
    {
        var idle = End(Begin().State).State;
        var late = Item(idle, new { type = "agentMessage", id = "a", text = "late" });
        Assert.Empty(late.Reports);
        var next = Begin(late.State, 8, "next").State;
        var output = Codec.Read(next, Event("CommandExecutionOutputDeltaNotification", new { threadId, turnId, itemId = "c", delta = "late" }));
        var usage = Snapshot(output.State, Counts(100, 5, 1));
        var duplicate = End(usage.State);
        Assert.Empty(output.Reports.Concat(usage.Reports).Concat(duplicate.Reports));
        Assert.Equal(next, duplicate.State);
        var ended = End(Snapshot(next, Counts(8, 1, 2), "next").State, id: "next");
        Assert.Equal(new Usage(8, 7, 2), ended.Reports.First());
        Assert.Empty(End(ended.State).Reports);
    }

    static Reading Resuming()
    {
        var mark = Assert.IsType<Ready>(Assert.Single(Open().Reports)).Mark;
        return Checked(launch: Launch.For(Start with { Mark = mark }, Required));
    }

    static Protocol Resume(Reading? start = null)
    {
        var thread = Reply(start ?? Resuming(), ThreadResult("user", null, "readOnly", "/work", "/work", null, [],
            WireTurn("completed", id: "earlier"), WireTurn("completed", id: "previous")));
        return Reply(thread, new { data = Array.Empty<object>() }).State;
    }

    [Theory]
    [InlineData("idle")]
    [InlineData("before")]
    [InlineData("after")]
    [InlineData("missing")]
    public void Replay_sets_the_baseline_and_only_the_final_delta_counts_for_each_turn(string replay)
    {
        Protocol Replayed(Protocol state)
        {
            var history = Snapshot(state, Counts(50, 20, 12), "previous");
            Assert.Empty(history.Reports);
            return history.State;
        }
        var ready = replay == "idle" ? Replayed(Open().State) : Resume();
        var sent = Codec.Turn(ready, 7, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), "client");
        if (replay == "before") sent = sent with { State = Replayed(sent.State) };
        var active = Reply(sent, new { turn = WireTurn("inProgress") }).State;
        if (replay == "after") active = Replayed(active);
        var first = Snapshot(active, Counts(60, 23, 14));
        Assert.Equal(new Fill(7, 10, 99, "actual"), Assert.Single(first.Reports));
        var last = Snapshot(first.State, Counts(80, 30, 20));
        var ended = End(last.State);
        if (replay == "missing") Assert.Equal(new TurnEnded(7, "yielded"), Assert.Single(ended.Reports));
        else Assert.Equal<Report>([new Usage(7, 20, 8), new TurnEnded(7, "yielded")], ended.Reports);
        var again = Snapshot(Begin(replay == "idle" ? ended.State : Replayed(ended.State), 8, "next").State, Counts(92, 31, 25), "next");
        Assert.Equal(new Usage(8, 11, 5), End(again.State, id: "next").Reports.First());
    }

    [Fact]
    public void A_replay_arriving_after_live_usage_cannot_make_the_delta_negative()
    {
        var live = Snapshot(Begin(Resume()).State, Counts(30, 10, 6));
        var history = Snapshot(live.State, Counts(50, 20, 12), "previous");
        Assert.Collection(End(history.State).Reports, x => Assert.IsType<Malformed>(x), x => Assert.IsType<TurnEnded>(x));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Further_replay_after_bad_history_neither_stops_the_run_nor_restores_the_baseline(bool resuming)
    {
        var start = resuming ? Resuming() : Open();
        var bad = Snapshot(start.State, Counts(5, 6, 2), "earlier");
        Assert.IsType<Malformed>(Assert.Single(bad.Reports));
        var later = Snapshot(bad.State, Counts(50, 20, 12), "previous");
        Assert.Empty(later.Reports);
        var ready = resuming ? Resume(start with { State = later.State }) : later.State;
        var live = Snapshot(Begin(ready).State, Counts(80, 30, 20));
        Assert.Equal(new TurnEnded(7, "yielded"), Assert.Single(End(live.State).Reports));
    }

    [Fact]
    public void An_inconsistent_replay_loses_the_baseline_without_losing_the_live_turn()
    {
        var earlier = Snapshot(Resume(), Counts(50, 20, 12), "earlier");
        var bad = Snapshot(earlier.State, Counts(55, 26, 14), "previous");
        Assert.IsType<Malformed>(Assert.Single(bad.Reports));
        var live = Snapshot(Begin(bad.State).State, Counts(80, 30, 20));
        Assert.Equal(new TurnEnded(7, "yielded"), Assert.Single(End(live.State).Reports));
        Assert.IsType<RunEnded>(Snapshot(live.State, Counts(90, 31, 22), "foreign").Reports.Last());
    }

    [Theory]
    [InlineData(45, 20, 30)]
    [InlineData(60, 19, 15)]
    [InlineData(60, 32, 16)]
    [InlineData(60, 21, 10)]
    [InlineData(60, 20, 15, 71L)]
    public void Inconsistent_counters_cannot_be_charged_or_shifted_to_the_next_turn(long input, long cache, long output, long? total = null)
    {
        var good = Snapshot(Begin().State, Counts(50, 20, 12));
        var bad = Snapshot(good.State, Counts(input, cache, output, total));
        var ended = End(bad.State);
        Assert.Collection(ended.Reports, x => Assert.IsType<Malformed>(x), x => Assert.IsType<TurnEnded>(x));
        CheckRecovery(ended);
    }

    static void CheckRecovery(Reading ended)
    {
        var next = Snapshot(Begin(ended.State, 8, "next").State, Counts(100, 15, 18), "next");
        var recovered = End(next.State, id: "next");
        Assert.Equal(new TurnEnded(8, "yielded"), Assert.Single(recovered.Reports));
        var last = Snapshot(Begin(recovered.State, 9, "last").State, Counts(113, 18, 20), "last");
        Assert.Equal(new Usage(9, 10, 2), End(last.State, id: "last").Reports.First());
    }

    [Fact]
    public void A_malformed_final_snapshot_invalidates_even_a_good_earlier_total()
    {
        var good = Snapshot(Begin().State, Counts(84, 12, 14));
        var raw = JsonSerializer.Serialize(new { method = "thread/tokenUsage/updated",
            @params = new { threadId, turnId, tokenUsage = new { total = new { inputTokens = 90 } } } });
        var bad = Codec.Read(good.State, raw);
        var end = End(bad.State);
        Assert.Equal<Report>([new Malformed(raw), new TurnEnded(7, "yielded")], bad.Reports.Concat(end.Reports));
        CheckRecovery(end);
    }

    [Fact]
    public void Only_a_consistent_last_measurement_can_report_fill_even_when_total_is_unreadable()
    {
        var bad = Codec.Read(Begin().State, Event("ThreadTokenUsageUpdatedNotification",
            new { threadId, turnId, tokenUsage = new { total = Counts(50, 20, 12), last = Counts(8, 1, 2, 999), modelContextWindow = 99 } }));
        Assert.Empty(bad.Reports);
        Assert.IsType<Malformed>(End(bad.State).Reports.First());
        var live = Codec.Read(Begin().State, JsonSerializer.Serialize(new { method = "thread/tokenUsage/updated",
            @params = new { threadId, turnId, tokenUsage = new { total = new { }, last = Counts(8, 1, 2), modelContextWindow = 99 } } }));
        Assert.Equal(new Fill(7, 10, 99, "actual"), Assert.Single(live.Reports.OfType<Fill>()));
        Assert.Single(live.Reports.OfType<Malformed>());
    }

    [Fact]
    public void Overflow_overwrites_totals_and_leaves_the_whole_turn_unknown()
    {
        var route = Codec.Read(Begin().State, Event("ModelReroutedNotification",
            new { threadId, turnId, fromModel = "actual", toModel = "other", reason = "highRiskCyberActivity" }));
        var previous = Snapshot(route.State, Counts(50, 20, 12));
        var overwritten = Snapshot(previous.State, Counts(0, 0, 0, 99));
        Assert.Equal(new Fill(7, 10, 99, "other"), Assert.Single(overwritten.Reports));
        var end = End(overwritten.State, "failed", Failure("contextWindowExceeded"));
        Assert.Equal(new TurnEnded(7, "overflow"), Assert.Single(end.Reports));
    }

    // The counts are those Codex 0.177.4 sent around a compaction of its own, on a model of this computer (2026-12-23).
    [Fact]
    public void Compacting_says_how_much_is_left_and_loses_none_of_the_turn_s_usage()
    {
        var summarised = Snapshot(Begin().State, Counts(64000, 300, 60), last: Counts(3000, 100, 20));
        var left = Snapshot(summarised.State, Counts(64000, 300, 60), last: Counts(0, 0, 0, 7942));
        Assert.Equal(new Fill(7, 7942, 99, "actual"), Assert.Single(left.Reports));
        var ended = End(Snapshot(left.State, Counts(73500, 400, 80), last: Counts(9500, 100, 20)).State);
        Assert.Equal<Report>([new Usage(7, 73100, 80), new TurnEnded(7, "yielded")], ended.Reports);
        var next = Snapshot(Begin(ended.State, 8, "next").State, Counts(83300, 500, 100), "next");
        Assert.Equal(new Usage(8, 9700, 20), End(next.State, id: "next").Reports.First());
    }

    [Theory]
    [InlineData(26960)]
    [InlineData(0)]
    public void What_an_overflow_writes_over_the_counts_measures_no_context(long rest)
    {
        var good = Snapshot(Begin().State, Counts(30000, 200, 40));
        var over = Snapshot(good.State, Counts(0, 0, 0, 57000), last: Counts(0, 0, 0, rest));
        Assert.Empty(over.Reports);
        Assert.Equal(new TurnEnded(7, "overflow"), Assert.Single(End(over.State, "failed", Failure("contextWindowExceeded")).Reports));
    }

    static object Window(int usedPercent, int? resetsAt, int windowDurationMins) => new { usedPercent, resetsAt, windowDurationMins };
    static DateTimeOffset At(int n) => DateTimeOffset.FromUnixTimeSeconds(n);

    [Fact]
    public void A_sparse_update_cannot_erase_another_exhausted_window_or_duplicate_the_mirrored_bucket()
    {
        var codex = new { primary = Window(100, 40, 300), secondary = Window(90, 20, 10080) };
        var read = Reply(Open(), new { rateLimits = codex, rateLimitsByLimitId = new { codex } });
        Assert.Equal(2, read.Reports.Length);
        var sparse = Codec.Read(read.State, Event("AccountRateLimitsUpdatedNotification",
            new { rateLimits = new { secondary = Window(100, 30, 10080) } }));
        Assert.Single(sparse.Reports);
        var ended = End(Begin(sparse.State).State, "failed", Failure("usageLimitExceeded"));
        Assert.Equal(new LimitHit(Resets: At(40)), ended.Reports.First());
    }

    [Theory]
    [InlineData(100, 20, 20)]
    [InlineData(100, 5, 10)]
    [InlineData(100, null, null)]
    [InlineData(99, 40, 10)]
    [InlineData(99, null, 10)]
    public void One_limit_hit_uses_the_latest_reset_only_if_all_spent_windows_have_one(int percent, int? reset, int? expected)
    {
        var read = Reply(Open(), new { rateLimits = new { primary = Window(25, 30, 300) } });
        var quota = Assert.IsType<Quota>(Assert.Single(read.Reports));
        Assert.Equal(("allowed", At(30), 0.25), (quota.Status, quota.Resets, quota.Utilization));
        Assert.Equal(new QuotaPeriod(300, Allowance: "codex"), quota.Period);
        var spent = Codec.Read(Begin(read.State).State, Event("AccountRateLimitsUpdatedNotification",
            new { rateLimits = new { primary = Window(100, 10, 300) } }));
        var error = Failure("usageLimitExceeded");
        var failed = Codec.Read(spent.State, Event("ErrorNotification", new { threadId, turnId, error, willRetry = false }));
        var updated = Codec.Read(failed.State, Event("AccountRateLimitsUpdatedNotification",
            new { rateLimits = new { secondary = Window(percent, reset, 10080) } }));
        Assert.Equal(percent >= 100, Assert.Single(updated.Reports.OfType<Quota>()).Blocks);
        Assert.Equal(2, spent.Reports.Concat(updated.Reports).OfType<Quota>().Select(q => q.Window).Distinct().Count());
        var end = End(updated.State, "failed", error);
        Assert.Equal<Report>([new LimitHit(Resets: expected is int n ? At(n) : null), new TurnEnded(7, "limited")], end.Reports);
        Assert.Empty(failed.Reports);
    }
}
