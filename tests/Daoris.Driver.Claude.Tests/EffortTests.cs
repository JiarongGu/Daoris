using System.Threading.Channels;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Claude.Tests.Recordings;

namespace Daoris.Driver.Claude.Tests;

/// <summary>Another effort in the process that has the conversation (note 200). The words of the program are those in Claude Code 2.1.355's own file. The
/// exchange is written from them and from Orca's use of the same two requests, and was not recorded.</summary>
public sealed class EffortTests : IRunSink
{
    const string Source = "claude.exe 2.1.355, read on 2026-12-24", Opus = "claude-opus-5-6";
    readonly CancellationToken ct = Patience.Token;
    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    void IRunSink.Report(Report report) => reports.Writer.TryWrite(report);
    async Task<T> Next<T>() where T : Report => Assert.IsType<T>(await reports.Reader.ReadAsync(ct));

    static string Level(string? effort) => effort is null ? "null" : $"\"{effort}\"";

    static Line[] Reads(string id, string? effort) => [In($$$"""{"type":"control_request","request_id":"{{{id}}}","request":{"subtype":"get_settings"}}""", Source),
        Out($$$$$"""{"type":"control_response","response":{"subtype":"success","request_id":"{{{{{id}}}}}","response":{"effective":{},"sources":[],"applied":{"model":"{{{{{Opus}}}}}[1m]","effort":{{{{{Level(effort)}}}}}}}}}""", Source)];

    static Line Asks(string id, string? effort) =>
        In($$$$"""{"type":"control_request","request_id":"{{{{id}}}}","request":{"subtype":"apply_flag_settings","settings":{"effortLevel":{{{{Level(effort)}}}}}}}""", Source);

    /// <summary>It takes the request, and then says what the next message will use.</summary>
    static Line[] Moves(string id, string? asked, string? now) => [Asks(id, asked),
        Out($$$"""{"type":"control_response","response":{"subtype":"success","request_id":"{{{id}}}"}}""", Source), .. Reads(id + "-read", now)];

    static Line[] Declines(string id, string? asked, string why) => [Asks(id, asked),
        Out($$$"""{"type":"control_response","response":{"subtype":"error","request_id":"{{{id}}}","error":"{{{why}}}"}}""", Source)];

    async Task<IRun> Open(string? effort, params Line[] rest)
    {
        var machine = new Replay(Tape([Initialize, Recordings.Ready, .. rest]));
        var run = await RunTests.CreateDriver(new FakeClock()).Open(RunTests.Start with { Cast = RunTests.Start.Cast with { Effort = effort } }, this, machine, ct).WaitAsync(ct);
        await Next<Report.Ready>();
        return run;
    }

    Task<bool> Set(IRun run, string? effort) => ((IEffortRun)run).SetEffort(effort, ct).WaitAsync(ct);

    [Fact]
    public async Task The_same_process_answers_the_next_turn_at_the_level_it_says_it_took()
    {
        Line[] Turn(int n) => [User(turn: n), Out($$$"""{"type":"assistant","message":{"model":"{{{Opus}}}","content":[]}}"""), Recordings.Yield];
        await using var run = await Open("high", [.. Reads("$open", "high"), .. Turn(1), .. Moves("$low", "low", "low"), .. Turn(2)]);
        await run.Turn(1, new(1, Entry.Brief, "go"), ct);
        Assert.Equal(new Report.Ran(1, "claude", null, Opus, "high"), await Next<Report.Ran>());
        await Next<Report.TurnEnded>();
        Assert.True(await Set(run, "low"));
        await run.Turn(2, new(2, Entry.Brief, "go"), ct);
        Assert.Equal(new Report.Ran(2, "claude", null, Opus, "low"), await Next<Report.Ran>());
        await Next<Report.TurnEnded>();
    }

    /// <summary>With no level of its own a run is at its default. One opened with a level has never said what that is.</summary>
    [Theory]
    [InlineData(null, "medium", "max", "max", "medium", "True")]
    [InlineData(null, "medium", "max", "max", "max", "False")]
    [InlineData("high", "high", "max", "max", "medium", "True")]
    [InlineData("high", "high", "max", "max", "max", "False")]
    public async Task The_default_is_restored_only_where_the_program_shows_it(string? launched, string at, string first, string then, string after, string restored)
    {
        await using var run = await Open(launched, [.. Reads("$open", at), .. Moves("$first", first, then), .. Moves("$default", null, after)]);
        Assert.True(await Set(run, first));
        Assert.Equal(restored, (await Set(run, null)).ToString());
    }

    [Fact]
    public async Task A_default_that_may_be_the_level_of_the_launch_is_not_told_as_restored()
    {
        await using var run = await Open("high", [.. Reads("$open", "high"), .. Moves("$max", "max", "max"), .. Moves("$default", null, "high"), .. Moves("$back", "max", "max")]);
        Assert.True(await Set(run, "max"));
        Assert.False(await Set(run, null));
    }

    [Fact]
    public async Task A_level_it_would_lower_is_refused_and_put_back()
    {
        await using var run = await Open("low", [.. Reads("$open", "low"), .. Moves("$max", "max", "high"), .. Moves("$back", "low", "low")]);
        Assert.Contains("high effort, not max", (await Assert.ThrowsAsync<InvalidOperationException>(() => Set(run, "max"))).Message);
    }

    [Theory]
    [InlineData("Unsupported control request subtype: apply_flag_settings", false)]
    [InlineData("apply_flag_settings: CLAUDE_CODE_EFFORT_LEVEL overrides effort for this session", true)]
    public async Task A_program_too_old_for_the_request_is_told_apart_from_one_that_refuses(string why, bool refuses)
    {
        await using var run = await Open("low", [.. Reads("$open", "low"), .. Declines("$max", "max", why)]);
        if (refuses) Assert.Equal(why, (await Assert.ThrowsAsync<InvalidOperationException>(() => Set(run, "max"))).Message);
        else Assert.False(await Set(run, "max"));
    }

    /// <summary>The tape ends with the opening, so anything sent would leave it.</summary>
    [Fact]
    public async Task What_cannot_be_read_back_is_never_asked_for()
    {
        await using var run = await Open("low", Settings);
        Assert.False(await Set(run, "max"));
    }
}
