using System.Text.Json;
using System.Threading.Channels;
using FilePath = Daoris.Hal.FilePath;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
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
    Task<IRun> Launch(RunStart? start = null) => Server.Driver(clock).Open(start ?? Start, this, server.Machine, ct).WaitAsync(ct);

    async Task<IRun> Turn(Func<CodexServer, Task> play)
    {
        server.Turns = play;
        var run = await Launch();
        var ready = await Next<Ready>();
        Assert.Equal(("elevated", false), (Daoris.Driver.Codex.Launch.SandboxOf(ready), ready.Seeded));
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
    public async Task The_stdout_drain_accepts_steer_receipts_but_no_new_turn_output()
    {
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo");
            var steer = await s.Request("turn/steer");
            await s.Interrupt();
            await s.Complete(new { type = "agentMessage", id = "late", text = "late" });
            await s.Send(JsonSerializer.Serialize(new { id = steer.Field("id"), result = new { turnId } }));
        });
        await Next<Ran>();
        await run.Say(7, new(2, Entry.Message, "extra", From: RuntimeProtocol.Person), ct);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        server.Verify();
        Assert.Equal(new SayTaken(2), await Next<SayTaken>());
        await Next<RunEnded>();
    }

    [Fact]
    public async Task Steering_keeps_each_receipt_with_its_offer_across_a_turn_boundary()
    {
        Assert.True(Server.Driver(clock).Describe().MidTurn);
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo");
            var one = await s.Request("turn/steer");
            var two = await s.Request("turn/steer");
            var three = await s.Request("turn/steer");
            string Client(JsonElement call, string text)
            {
                var p = call.Field("params");
                Assert.Equal((threadId, turnId, text), (p.Name("threadId"), p.Name("expectedTurnId"), p.Field("input")[0].Text("text")));
                return p.Name("clientUserMessageId");
            }
            var client = Client(two, "two");
            Assert.Distinct([Client(one, "one"), client, Client(three, "three")]);
            var message = new { type = "userMessage", id = "steer", clientId = client, content = Array.Empty<object>() };
            await s.Send(Event("ItemStartedNotification", new { threadId, turnId, item = message, startedAtMs = 1 }));
            await s.Send(JsonSerializer.Serialize(new { id = two.Field("id"), result = new { turnId } }));
            await s.Finish();
            s.TurnId = "next";
            await s.BeginTurn("next");
            await s.Send(Event("ItemCompletedNotification", new { threadId, turnId, item = message, completedAtMs = 2 }));
            await s.Send(JsonSerializer.Serialize(new { id = three.Field("id"), error = new { code = -1, message = "finished" } }));
            await s.Send(JsonSerializer.Serialize(new { id = one.Field("id"), result = new { turnId } }));
            await s.Finish();
        });
        await Next<Ran>();
        await run.Say(6, new(2, Entry.Message, "wrong turn", From: RuntimeProtocol.Person), ct);
        Assert.Equal(new SayNotTaken(2), await Next<SayNotTaken>());
        await run.Say(7, new(3, Entry.Message, "one", From: RuntimeProtocol.Person), ct);
        await run.Say(7, new(4, Entry.Message, "two", From: RuntimeProtocol.Person), ct);
        await run.Say(7, new(5, Entry.Message, "three", From: RuntimeProtocol.Person), ct);
        Assert.Equal(new SayTaken(4), await Next<SayTaken>());
        await Next<TurnEnded>();
        await run.Turn(8, new(6, Entry.Message, "next", From: RuntimeProtocol.Person), ct);
        Assert.Equal(8, (await Next<Ran>()).Turn);
        Assert.Equal(new SayNotTaken(5), await Next<SayNotTaken>());
        Assert.Equal(new SayTaken(3), await Next<SayTaken>());
        Assert.Equal(8, (await Next<TurnEnded>()).Turn);
        await Ended(run);
    }

    [Fact]
    public async Task A_home_reached_through_a_junction_can_resume_the_same_thread()
    {
        var warm = await Marked();
        var run = await Launch(warm with { Env = Start.Env.SetItem("codex_home", "/alias") });
        Assert.Equal(warm.Mark, (await Next<Ready>()).Mark);
        await Ended(run);
    }

    [Fact]
    public async Task A_checked_launch_seeds_the_turn_and_reports_the_actual_tier_text_and_usage()
    {
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo");
            await s.Complete(new { type = "agentMessage", id = "answer", text = "violet" });
            await s.Usage(turnId, 8, 3, 2);
            await s.Finish();
        });
        var spec = server.Machine.Start;
        Assert.Equal(Launching.Arguments, spec.Arguments);
        Assert.Equal("required", spec.Environment["SystemRoot"]);
        Assert.Equal(new Ran(7, "codex", null, "actual", "medium"), await Next<Ran>());
        Assert.Equal(new Text(7, "violet"), await Next<Text>());
        Assert.Equal(new Usage(7, 5, 2), await Next<Usage>());
        Assert.Equal(new TurnEnded(7, "yielded"), await Next<TurnEnded>());
        await run.Say(7, new(8, Entry.Message, "late", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        Assert.Equal(new SayNotTaken(8), await Next<SayNotTaken>());
        await Ended(run);
    }

    [Fact]
    public async Task Resume_keeps_the_original_alias_and_charges_only_usage_since_replay()
    {
        var warm = await Marked();
        server.Turns = async s =>
        {
            await s.BeginTurn("[Conversation history including previous requests and replies]\nsuffix\n\n[End of history. The current message to answer follows.]\nagain");
            await s.Send(Event("DynamicToolCallParams", new { threadId, turnId, callId = "c",
                tool = s.Doors.Single(d => d != "hand_back"), arguments = new { result = "done" } }, 3));
            Assert.True((await s.Read()).Field("result").Flag("success"));
            await s.Usage(turnId, 60, 23, 14);
            await s.Finish();
        };
        var run = await Launch(warm);
        Assert.Equal(warm.Mark, (await Next<Ready>()).Mark);
        await run.Turn(8, new(2, Entry.Message, "again", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        await Next<Ran>();
        var call = await Next<ActProposed>();
        Assert.Equal(("hand.back", "done"), (call.Door, call.Input));
        await run.Result(call.Act, ActEnd.Done, "ok", ct).WaitAsync(ct);
        Assert.Equal(new Usage(8, 7, 2), await Next<Usage>());
        await Next<TurnEnded>();
        await Ended(run);
        Assert.Equal(1, server.Resumes);
    }

    async Task<RunStart> Marked()
    {
        var run = await Launch();
        var mark = (await Next<Ready>()).Mark;
        await Ended(run);
        return Start with { Mark = mark, Run = Start.Run + 1, Plain = "suffix" };
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("eof")]
    [InlineData("sandbox")]
    [InlineData("unconfirmed")]
    [InlineData("effort")]
    public async Task Refusal_after_launch_reports_nothing_even_without_an_exit_code(string failure)
    {
        var warm = await Marked();
        server.LoseExit = failure == "unconfirmed";
        server.MissingRollout = failure is "missing" or "unconfirmed";
        if (failure == "eof") server.Exit = 17;
        // The thread is held at a level it was not asked for. A new one need not be.
        if (failure == "effort") server.Mismatch = reply => reply["reasoningEffort"] = "low";
        if (failure == "sandbox") server.Sandbox = "disabled";
        await Assert.ThrowsAsync<MarkRefusedException>(() => Launch(warm));
        Assert.Equal(2, server.Launches);
        Assert.Equal(failure == "sandbox" ? 0 : 1, server.Resumes);
        Assert.False(reports.Reader.TryRead(out _));
        Assert.Equal(0, server.Processes.Alive);
    }

    [Fact]
    public async Task A_thread_is_opened_again_at_another_level()
    {
        var warm = await Marked();
        var run = await Launch(warm with { Cast = warm.Cast with { Effort = "high" } });
        Assert.Equal("high", (await Next<Ready>()).Expects?.Effort);
        await Ended(run);
        Assert.Equal(1, server.Resumes);
    }

    static Task Ask(CodexServer s) => s.Send(Event("DynamicToolCallParams", new { threadId, turnId, callId = "call",
        tool = "hand_back", arguments = new { input = "question" } }, 42));

    [Fact]
    public async Task Only_the_matching_result_answers_the_door_and_a_write_waits_for_its_decision()
    {
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo");
            await Ask(s);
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
        Assert.Equal((ActClass.Write, true), (write.Class, write.NeedsDecision));
        await run.Decide(write.Act, true, null, ct).WaitAsync(ct);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Closing_an_active_turn_interrupts_it_before_finishing_stdin_once(bool pendingDoor)
    {
        var run = await Turn(async s =>
        {
            await s.BeginTurn("seed\n\ngo");
            if (pendingDoor) await Ask(s);
            await s.Interrupt();
        });
        await Next<Ran>();
        if (pendingDoor) Assert.Equal(ActClass.Door, (await Next<ActProposed>()).Class);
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
    public async Task The_opening_deadline_cancels_environment_preparation_before_launch()
    {
        CancellationToken environment = default;
        server.Preparing = token => { environment = token; clock.Now = clock.Now.AddMinutes(1); };
        await Assert.ThrowsAsync<TimeoutException>(() => Launch());
        Assert.True(environment.IsCancellationRequested);
        Assert.Equal(0, server.Launches);
    }

    [Fact]
    public async Task A_rules_read_cannot_outlive_the_opening_deadline()
    {
        var reading = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Reading = token =>
        {
            reading.TrySetResult(token);
            return Task.Delay(Timeout.Infinite, token);
        };
        var opening = Launch();
        var token = await reading.Task.WaitAsync(ct);
        clock.Now = clock.Now.AddMinutes(1);
        await Ended(await opening, "opening timed out");
        Assert.True(token.IsCancellationRequested);
    }

    [Fact]
    public async Task A_rules_result_at_the_deadline_cannot_start_a_thread_ahead_of_the_timer_callback()
    {
        var due = clock.Now.AddMinutes(1);
        server.Reading = _ => { clock.Now = due; return Task.CompletedTask; };
        var run = await Server.Driver(new QueuedTimers(clock)).Open(Start, this, server.Machine, ct).WaitAsync(ct);
        await Ended(run, "opening timed out");
        Assert.Empty(server.Doors);
    }

    // Time passes while due callbacks are still waiting to run.
    sealed class QueuedTimers(FakeClock time) : TimeProvider
    {
        readonly FakeClock timers = new();
        public override long TimestampFrequency => time.TimestampFrequency;
        public override long GetTimestamp() => time.GetTimestamp();
        public override DateTimeOffset GetUtcNow() => time.GetUtcNow();
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period) =>
            timers.CreateTimer(callback, state, due, period);
    }

    [Fact]
    public async Task A_rule_past_what_the_role_allows_stops_the_launch_before_thread_start()
    {
        var folder = FilePath.Parse("/system/rules");
        await server.Files.CreateFolderAsync(folder);
        await server.Files.WriteWholeAsync(folder / "policy.rules", "prefix_rule(pattern=['a'], decision='allow')"u8.ToArray());
        await Ended(await Launch(Start with { ReadOnly = true }), "a command rule of Codex allows what this role may not do unasked");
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
        await Ended(await opening, "opening timed out");
    }
}
