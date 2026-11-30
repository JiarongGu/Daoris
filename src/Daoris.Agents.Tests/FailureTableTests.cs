using Xunit;

namespace Daoris.Agents.Tests;

// Each row is a sentence recorded from the agent (see docs/rebuild/02-agents-harvest.md), read at 2026-12-01 09:00 UTC, a Tuesday.
public class FailureTableTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    static DateTimeOffset At(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

    static Failure Read(AgentId agent, string message) => AgentAdapter.For(agent)!.Read(message, Now, TimeZoneInfo.Utc);

    public static TheoryData<string, string, EndKind, string?, string> Rows => new()
    {
        // claude-code: the three limits, each reset form
        { "claude-code", "You've hit your session limit · resets 7am (UTC)", EndKind.Limit, null, "2026-12-02T07:02:00" },
        { "claude-code", "You've hit your weekly limit · resets Dec 5, 4pm (UTC)", EndKind.Limit, null, "2026-12-05T16:02:00" },
        { "claude-code", "You've hit your weekly limit · resets Mon 12:00am (UTC)", EndKind.Limit, null, "2026-12-07T00:02:00" },
        { "claude-code", "You've hit your weekly limit · resets Dec 5 (UTC)", EndKind.Limit, null, "2026-12-05T00:15:00" },
        { "claude-code", "You've hit your session limit · resets 7am (Europe/Berlin)", EndKind.Limit, null, "2026-12-02T06:02:00" },
        { "claude-code", "You’ve hit your session limit · resets 10am (UTC)", EndKind.Limit, null, "2026-12-01T10:02:00" },
        { "claude-code", "You've hit your weekly limit · resets Jan 3, 4pm (UTC)", EndKind.Limit, null, "2026-12-01T10:00:00" },
        { "claude-code", "You've hit your individual spend limit", EndKind.Limit, null, "2026-12-01T10:00:00" },
        { "claude-code", "You've hit your weekly limit · resets Dec 20, 4pm (UTC)", EndKind.Limit, null, "2026-12-01T10:00:00" },
        { "claude-code", "You've hit your Opus limit · resets 7am (UTC)", EndKind.Limit, "Opus", "2026-12-02T07:02:00" },
        // signed out, transient and unread
        { "claude-code", "authentication required", EndKind.Access, null, "" },
        { "claude-code", "Internal error: authentication required", EndKind.Access, null, "" },
        { "claude-code", "the page said authentication required", EndKind.Fatal, null, "" },
        { "claude-code", "API Error: 529 overloaded_error", EndKind.Transient, null, "" },
        { "claude-code", "something nobody recorded", EndKind.Fatal, null, "" },
        { "claude-code", "", EndKind.Fatal, null, "" },
        // codex-acp
        { "codex-acp", "You’ve hit your usage limit. Try again at 4:05 PM.", EndKind.Limit, null, "2026-12-01T16:07:00" },
        { "codex-acp", "You've hit your usage limit for GPT-5-Codex. Try again at Oct 3rd, 2026 4:05 PM.", EndKind.Limit, "GPT-5-Codex", "2026-12-01T10:00:00" },
        { "codex-acp", "You've hit your usage limit. Try again at Dec 3rd, 2026 4:05 PM.", EndKind.Limit, null, "2026-12-03T16:07:00" },
        { "codex-acp", "You've hit your usage limit. Try again later.", EndKind.Limit, null, "2026-12-01T10:00:00" },
        { "codex-acp", "You hit your spend cap set by the owner of your workspace", EndKind.Limit, null, "2026-12-01T10:00:00" },
        { "codex-acp", "Not logged in", EndKind.Access, null, "" },
        { "codex-acp", "Selected model is at capacity right now", EndKind.Transient, null, "" },
        { "codex-acp", "unrecorded words", EndKind.Fatal, null, "" },
        // dsh
        { "dsh", "no key", EndKind.Access, null, "" },
        { "dsh", "unrecorded words", EndKind.Fatal, null, "" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void A_recorded_message_reads_as_its_kind(string agent, string message, EndKind kind, string? family, string lifts)
    {
        var failure = Read(new AgentId(agent), message);
        Assert.Equal(kind, failure.Kind);
        Assert.Equal(family, failure.Family);
        Assert.Equal(message, failure.Raw);
        if (kind != EndKind.Limit) { Assert.Null(failure.ResetsAt); return; }
        var expected = DateTimeOffset.Parse(lifts + "Z");
        Assert.Equal(expected, failure.ResetsAt);
    }

    // The last message of a turn that ended normally: only a limit or a sign-out that begins it is a failure.
    [Theory]
    [InlineData("claude-code", "You've hit your session limit · resets 7am (UTC)", EndKind.Limit)]
    [InlineData("claude-code", "  You’ve hit your weekly limit · resets Dec 5, 4pm (UTC)\n", EndKind.Limit)]
    [InlineData("claude-code", "authentication required", EndKind.Access)]
    [InlineData("codex-acp", "You've hit your usage limit. Try again later.", EndKind.Limit)]
    [InlineData("codex-acp", "You hit your spend cap set by the owner of your workspace", EndKind.Limit)]
    [InlineData("codex-acp", "Not logged in", EndKind.Access)]
    [InlineData("dsh", "no key", EndKind.Access)]
    public void A_turn_s_last_message_that_begins_with_a_recorded_limit_or_sign_out_is_that_failure(string agent, string message, EndKind kind) =>
        Assert.Equal(kind, AgentAdapter.For(new AgentId(agent))!.ReadFinal(message, Now, TimeZoneInfo.Utc)?.Kind);

    [Theory]
    [InlineData("claude-code", "That service is temporarily unavailable, so I used the cache.")]
    [InlineData("claude-code", "The build was overloaded, so I ran it again. API Error: 529 was only in the log.")]
    [InlineData("claude-code", "Internal error: authentication required")]
    [InlineData("claude-code", "The user said: You've hit your session limit · resets 7am (UTC)")]
    [InlineData("claude-code", "You've hit your stride today.")]
    [InlineData("claude-code", "API Error: 529 overloaded_error")]
    [InlineData("claude-code", "something nobody recorded")]
    [InlineData("codex-acp", "Selected model is at capacity right now")]
    [InlineData("codex-acp", "I told them: Not logged in")]
    [InlineData("dsh", "HTTP 429 too many")]
    [InlineData("dsh", "there was no key in the file")]
    public void Anything_else_in_a_turn_s_last_message_is_the_agent_s_answer_and_not_a_failure(string agent, string message) =>
        Assert.Null(AgentAdapter.For(new AgentId(agent))!.ReadFinal(message, Now, TimeZoneInfo.Utc));

    [Fact]
    public void A_limit_becomes_a_limited_fact_then_an_ended_one_and_a_sign_out_a_signed_out_one()
    {
        var limit = Read(AgentId.ClaudeCode, "You've hit your session limit · resets 7am (UTC)").ToFacts(Now);
        Assert.Equal(At(12, 2, 7, 2), Assert.IsType<Limited>(limit[0]).ResetsAt);
        Assert.Equal(EndKind.Limit, Assert.IsType<Ended>(limit[1]).Kind);
        var out_ = Read(AgentId.CodexAcp, "Not logged in").ToFacts(Now);
        Assert.IsType<SignedOut>(out_[0]);
        Assert.Equal(EndKind.Access, Assert.IsType<Ended>(out_[1]).Kind);
    }

    [Theory]
    [InlineData("claude-code", "{\"loggedIn\": true, \"tier\": \"max_5x\"}", true)]
    [InlineData("claude-code", "{\"loggedIn\": false}", false)]
    [InlineData("claude-code", "garbage", null)]
    [InlineData("codex-acp", "Logged in using ChatGPT", true)]
    [InlineData("codex-acp", "Not logged in", false)]
    [InlineData("codex-acp", "", null)]
    [InlineData("dsh", "no key", false)]
    public void A_status_output_reads_signed_in_signed_out_or_neither(string agent, string output, bool? expected) =>
        Assert.Equal(expected, AgentAdapter.For(new AgentId(agent))!.ReadSignIn(output));
}
