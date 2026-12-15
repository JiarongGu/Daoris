using System.Text.Json;
using System.Threading.Channels;
using FilePath = Daoris.Hal.FilePath;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

public sealed class RunTests : Rows, IRunSink, IAsyncLifetime
{
    readonly Server server = new();
    readonly FakeClock clock = new();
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
    Task<IRun> Launch() => Server.Driver(clock).Open(Start, this, server.Machine, ct).WaitAsync(ct);

    async Task<IRun> Turn(Func<Server, Task> play)
    {
        server.Turns = play;
        var run = await Launch();
        var ready = await Next<Ready>();
        Assert.Equal(("elevated", false), (ready.WindowsSandbox, ready.Seeded));
        Assert.StartsWith(threadId + ":", ready.Mark);
        await run.Turn(7, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        return run;
    }

    async Task Ended(IRun run, string reason = "closed", int exit = 0)
    {
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        server.Verify();
        var end = await Next<RunEnded>();
        Assert.Equal((reason, exit), (end.Reason, end.Exit));
        Assert.Equal(0, server.Processes.Alive);
        Assert.False(reports.Reader.TryRead(out _));
    }

    [Fact]
    public async Task A_checked_launch_seeds_the_turn_and_reports_the_actual_tier_text_and_usage()
    {
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo");
            await s.Complete(new { type = "agentMessage", id = "answer", text = "violet" });
            var total = new { inputTokens = 8, cachedInputTokens = 3, outputTokens = 2, reasoningOutputTokens = 0, totalTokens = 10 };
            await s.Send(Event("ThreadTokenUsageUpdatedNotification", new { threadId, turnId, tokenUsage = new { total, last = total } }));
            await s.Finish();
        });
        var spec = server.Machine.Start;
        Assert.Equal(Launching.Arguments, spec.Arguments);
        Assert.Equal("required", spec.Environment["SystemRoot"]);
        Assert.Equal(new Ran(7, "codex", null, "actual", "medium"), await Next<Ran>());
        Assert.Equal(new Text(7, "violet"), await Next<Text>());
        Assert.Equal(new Usage(7, 5, 2), await Next<Usage>());
        Assert.Equal(new TurnEnded(7, "yielded"), await Next<TurnEnded>());
        await run.Say(7, new(8, Entry.Message, "late"), ct).WaitAsync(ct);
        Assert.Equal(new SayNotTaken(8), await Next<SayNotTaken>());
        await Ended(run);
    }

    [Fact]
    public async Task Only_the_matching_result_answers_the_door_but_a_seen_write_gets_accept_without_a_decision()
    {
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo");
            await s.Send(Event("DynamicToolCallParams", new { threadId, turnId, callId = "call", tool = "hand_back",
                arguments = new { input = "question" } }, 42));
            var result = await s.Read();
            Assert.Equal(42, result.GetProperty("id").GetInt32());
            Assert.True(result.Field("result").Flag("success"));
            Assert.Equal("answer", result.Field("result").Field("contentItems")[0].Text("text"));
            object Patch(string status) => new { type = "fileChange", id = "p", status, changes = Array.Empty<object>() };
            await s.Send(Event("ItemStartedNotification", new { threadId, turnId, item = Patch("inProgress"), startedAtMs = 1 }));
            await s.Send(Event("FileChangeRequestApprovalParams", new { threadId, turnId, itemId = "p", startedAtMs = 1 }, "ask"));
            var answer = await s.Read();
            Assert.Equal(("ask", "accept"), (answer.Name("id"), answer.Field("result").Name("decision")));
            await s.Complete(Patch("completed"));
            await s.Finish();
        });
        await Next<Ran>();
        var door = await Next<ActProposed>();
        Assert.Equal(("hand_back", "question"), (door.Door, door.Input));
        await run.Result(door.Act with { Turn = 6 }, ActEnd.Refused, "stale", ct).WaitAsync(ct);
        await run.Result(door.Act, ActEnd.Done, "answer", ct).WaitAsync(ct);
        var write = await Next<ActProposed>();
        Assert.Equal(Catch.Seen, Server.Driver(clock).Describe().Caught(write.Class));
        Assert.Equal(ActClass.Write, write.Class);
        Assert.Equal(write.Act, (await Next<ActDone>()).Act);
        await run.Decide(write.Act, false, "late", ct).WaitAsync(ct);
        await Next<TurnEnded>();
        await Ended(run);
    }

    [Fact]
    public async Task An_early_interrupt_waits_for_the_wire_id_and_only_completion_ends_the_turn()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo", release.Task);
            await s.Send(JsonSerializer.Serialize(new { id = await s.Interrupt(), result = new { } }));
            await s.Complete(new { type = "agentMessage", id = "a", text = "last" });
            await s.Finish("interrupted");
        });
        await run.Interrupt(7, ct).WaitAsync(ct);
        release.SetResult();
        await Next<Ran>();
        await run.Interrupt(7, ct).WaitAsync(ct);
        Assert.Equal("last", (await Next<Text>()).Said);
        Assert.Equal(new TurnEnded(7, "interrupted"), await Next<TurnEnded>());
        await Ended(run);
    }

    [Fact]
    public async Task Closing_an_active_turn_interrupts_it_before_finishing_stdin_once()
    {
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo");
            await s.Interrupt();
        });
        await Next<Ran>();
        await Ended(run);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Assert.False(reports.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Death_mid_turn_keeps_the_exit_and_does_not_invent_a_turn_end()
    {
        server.Exit = 17;
        var run = await Turn(s => s.BeginTurn("seed\n\ngo"));
        await Next<Ran>();
        Assert.Equal(17, (await Next<RunEnded>()).Exit);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Assert.Equal(0, server.Processes.Alive);
        Assert.False(reports.Reader.TryRead(out _));
    }

    [Fact]
    public async Task A_different_home_ends_the_tree_before_readiness()
    {
        server.RejectHome = true;
        await Ended(await Launch(), "unexpected account home");
    }

    [Fact]
    public async Task A_rules_read_cannot_outlive_the_opening_deadline()
    {
        var reading = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Reading = reading;
        var opening = Launch();
        var token = await reading.Task.WaitAsync(ct);
        clock.Now = clock.Now.AddMinutes(1);
        await Ended(await opening, "initialize timed out");
        Assert.True(token.IsCancellationRequested);
    }

    [Fact]
    public async Task A_rule_in_an_enabled_layer_stops_the_launch_before_thread_start()
    {
        var folder = FilePath.Parse("/system/rules");
        await server.Files.CreateFolderAsync(folder);
        await server.Files.WriteWholeAsync(folder / "policy.rules", "prefix_rule(pattern=['a'], decision='allow')"u8.ToArray());
        await Ended(await Launch(), "unverified exec policy or allow rule");
    }

    [Fact]
    public async Task The_opening_deadline_ends_a_silent_process()
    {
        server.Silent = true;
        var opening = Launch();
        await server.Launched.Task.WaitAsync(ct);
        var due = clock.Now.AddMinutes(1);
        await clock.UntilWaiting(due, ct);
        clock.Now = due;
        await Ended(await opening, "initialize timed out");
    }
}
