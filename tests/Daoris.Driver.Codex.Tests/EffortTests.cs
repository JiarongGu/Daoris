using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

/// <summary>Another effort for a thread, in its process and when it is opened again (note 200).</summary>
public sealed class EffortTests : Rows, IRunSink, IAsyncLifetime
{
    readonly Server server = new();
    readonly CancellationToken ct = Patience.Token;
    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    void IRunSink.Report(Report report) => reports.Writer.TryWrite(report);
    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync()
    {
        await server.Machine.DisposeAsync();
        server.Verify();
    }

    async Task<T> Next<T>() where T : Report => Assert.IsType<T>(await reports.Reader.ReadAsync(ct));

    async Task<IRun> Open(string? effort, Func<CodexServer, Task> play)
    {
        server.Turns = play;
        var run = await Server.Driver(new FakeClock()).Open(With(effort), this, server.Machine, ct).WaitAsync(ct);
        await Next<Ready>();
        return run;
    }

    static RunStart With(string? effort, string? mark = null) => Start with { Cast = Start.Cast with { Effort = effort }, Mark = mark };
    Task<bool> Set(IRun run, string? effort) => ((IEffortRun)run).SetEffort(effort, ct).WaitAsync(ct);

    static async Task<JsonElement> Asked(CodexServer s, string effort)
    {
        var request = await s.Request("thread/settings/update");
        Assert.Equal((threadId, effort), (request.Field("params").Name("threadId"), request.Field("params").Name("effort")));
        return request;
    }

    static Task Reply(CodexServer s, JsonElement to, object result) => s.Send(JsonSerializer.Serialize(new { id = to.Field("id"), result }));
    static Task Refuse(CodexServer s, JsonElement to, int code, string message) => s.Send(JsonSerializer.Serialize(new { id = to.Field("id"), error = new { code, message } }));

    internal static async Task Moves(CodexServer s, string effort, bool noticeFirst = false)
    {
        var request = await Asked(s, effort);
        if (noticeFirst) await s.Send(Tier("actual", effort));
        await Reply(s, request, new { });
        if (!noticeFirst) await s.Send(Tier("actual", effort));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_thread_goes_on_in_its_process_once_reply_and_notice_agree(bool noticeFirst)
    {
        await using var run = await Open("medium", async s =>
        {
            await Moves(s, "high", noticeFirst);
            await s.BeginTurn("seed\n\ngo");
            await s.Finish();
        });
        Assert.True(await Set(run, "medium"));
        Assert.True(await Set(run, "high"));
        await run.Turn(7, new(1, Entry.Brief, "go"), ct);
        Assert.Equal(new Ran(7, "codex", null, "actual", "high"), await Next<Ran>());
        await Next<TurnEnded>();
        Assert.Equal(1, server.Launches);
    }

    [Theory]
    [InlineData(-32601, "Method not found", "False")]
    [InlineData(-32600, "Invalid request: unknown variant `thread/settings/update`, expected one of `initialize`", "False")]
    [InlineData(-32600, "effort is managed by your organization", "effort is managed by your organization")]
    public async Task A_server_without_the_request_is_told_apart_from_one_that_refuses(int code, string message, string outcome)
    {
        await using var run = await Open("medium", async s => await Refuse(s, await Asked(s, "high"), code, message));
        try { Assert.Equal(outcome, (await Set(run, "high")).ToString()); }
        catch (InvalidOperationException refused) { Assert.Equal(outcome, refused.Message); }
    }

    /// <summary>A null in the request leaves the effort as it is, so the default is asked for by its name.</summary>
    [Fact]
    public async Task A_thread_opened_without_a_level_goes_back_to_the_one_it_began_at()
    {
        await using var run = await Open(null, async s =>
        {
            await Moves(s, "high");
            await Moves(s, "medium");
        });
        Assert.True(await Set(run, null));
        Assert.True(await Set(run, "high"));
        Assert.True(await Set(run, null));
    }

    [Theory]
    [InlineData("""{"data":[{"model":"other"}],"nextCursor":"more"}""", """{"data":[{"model":"actual","supportedReasoningEfforts":[{"reasoningEffort":"low"}],"defaultReasoningEffort":"low"}]}""", true)]
    [InlineData("""{"data":[{"model":"actual","defaultReasoningEffort":"medium"}]}""", null, true)]
    [InlineData("""{"data":[{"model":"other"}]}""", null, false)]
    public async Task A_thread_opened_with_a_level_asks_for_the_default_of_its_model(string page, string? then, bool restored)
    {
        await using var run = await Open("medium", async s =>
        {
            await Reply(s, await s.Request("model/list"), JsonNode.Parse(page)!);
            if (then is null) return;
            var more = await s.Request("model/list");
            Assert.Equal("more", more.Field("params").Name("cursor"));
            await Reply(s, more, JsonNode.Parse(then)!);
            await Moves(s, "low");
        });
        Assert.Equal(restored, await Set(run, null));
    }

    /// <summary>What a thread is opened with, and the mark it then has.</summary>
    static string Marked(string? effort, object? config = null)
    {
        var ready = Opened(With(effort), effort ?? "medium", config);
        return Assert.IsType<Ready>(Assert.Single(ready.Reports)).Mark!;
    }

    static Reading Opened(RunStart start, string runs, object? config = null)
    {
        var launch = Launch.For(start, Required);
        var read = Reply(Initialized(launch), new { config = config ?? new { }, origins = new { }, layers = Array.Empty<object>() });
        var thread = Listed(Ruled(read));
        var reply = JsonSerializer.SerializeToNode(ThreadResult("user", null, "readOnly", "/work", "/work", null, []))!;
        reply["reasoningEffort"] = runs;
        var taken = Reply(thread, reply);
        return taken.Lines.IsEmpty ? taken : Reply(taken, new { data = Array.Empty<object>() });
    }

    /// <summary>The thread holds what was said, and its effort is told to it anew at each opening. Without one it could go on at the last it had.</summary>
    [Theory]
    [InlineData("medium", "high", "high", true)]
    [InlineData(null, "high", "high", true)]
    [InlineData(null, null, "medium", true)]
    [InlineData(null, null, "high", false)]
    [InlineData("high", null, "medium", false)]
    [InlineData("medium", "high", "medium", false)]
    public void A_thread_goes_on_at_another_level_where_the_server_shows_it(string? before, string? asked, string runs, bool warm)
    {
        var read = Opened(With(asked, Marked(before)), runs);
        if (!warm) Assert.Empty(read.Reports);
        else Assert.Equal(runs, Assert.IsType<Ready>(Assert.Single(read.Reports)).Expects?.Effort);
    }

    [Fact]
    public void The_level_of_the_home_is_the_default_whatever_the_thread_was_opened_with()
    {
        var home = new { model_reasoning_effort = "low" };
        Assert.IsType<Ready>(Assert.Single(Opened(With(null, Marked("high", home)), "low", home).Reports));
        Assert.Empty(Opened(With(null, Marked("high", home)), "high", home).Reports);
    }
}
