using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class RecoveryTests
{
    static readonly Policy Policy = new(4, Rig.Ending, Retries: 2);

    [Theory]
    [InlineData(0, "change", CarriedOut)]
    [InlineData(0, "another", Refused)]
    [InlineData(1, "change", Refused)]
    public async Task Replay_matches_a_limit_stop_by_request_sequence_and_key_alone(int offset, string key, string expected)
    {
        await using var first = await Rig.Open();
        await first.DropRuntime();
        await first.RuntimeEnded;
        // Commit only the evidence replay needs, without consulting a live limit policy.
        var until = Patience.Token;
        var runtime = first.ReattachRuntime();
        await runtime.SendAdmittedAsync(new Message(Kinds.GroupJoin, Requests)
            { Body = JsonSerializer.Serialize(new { group = Requests, consumer = runtime.Consumer }) }).WaitAsync(until);
        var request = new Message(ChangeLimit, "s") { Request = true, Key = "change", Deadline = first.Clock.Now + Rig.Ending,
            Attrs = Attrs.None.With("onLimit", Value.List("account", "stop")) };
        var sent = await first.Window.SendAdmittedAsync(request).WaitAsync(until);
        Read? read;
        while ((read = await runtime.ReadAsync().WaitAsync(until)) is { Request: false }) await runtime.Acknowledge(read.Receipt).WaitAsync(until);
        Assert.Equal(sent.Seq, read?.Message.Seq);
        using var unit = runtime.BeginUnit();
        unit.Start(read!.Receipt);
        unit.Send(new SessionFact.Requested("s", "builder", new(), "build", null).ToMessage());
        unit.Send(new SessionFact.Became("s", SessionState.Stopped, StopKey: key) { Re = sent.Seq + offset }.ToMessage());
        var results = await unit.CommitAsync().WaitAsync(until);
        Assert.DoesNotContain(results, r => r.Verdict is Verdict.Denied or Verdict.Unread);
        await using var again = await first.Restart();
        Assert.Equal(expected, again.Store.Ending(sent.Seq)?.Reply?.Message.Kind);
    }

    [Theory]
    [InlineData(SessionState.Stopped)]
    [InlineData(SessionState.Failed)]
    public async Task Recovery_settles_a_recorded_door_reply_even_when_no_run_will_resume(SessionState state)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var first = await Rig.Open(Policy with { Retries = 0 }, driver);
        var (id, _) = await first.Start("build");
        var door = await first.Build(driver, id);
        if (state == SessionState.Stopped) await first.Call(Stop, id);
        else driver.Current.Report(new Report.RunEnded("failed"));
        await first.Until(Rig.Became(id, state));
        await first.FinishBuildAndDrop(door);

        var settled = new TaskCompletionSource<Stored>(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Store.Wrote = m => { if (m.Message.Kind is ActOutcome or ActCutOff) settled.TrySetResult(m); };
        await using var again = await first.Restart();
        var outcome = await settled.Task.WaitAsync(Patience.Token);
        Assert.Equal((ActOutcome, door.Message.Seq), (outcome.Message.Kind, outcome.Message.Re));
        Assert.Equal("built", Rig.Body(outcome)["result"]!["text"]!.GetValue<string>());
        await again.Stop();
        Assert.Single(driver.Starts);
        Assert.True(Rig.Became(id, state)(again.Record().Last(Rig.Written(Became, id))));
    }

    [Theory]
    [InlineData(Done)]
    [InlineData(ActOutcome)]
    public async Task A_warm_restart_on_either_side_of_the_outcome_write_includes_the_door_result_once(string crash)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, resumes: true);
        await using var first = await Rig.Open(drivers: driver);
        var (id, _) = await first.Start("build it");
        var door = await first.Build(driver, id);
        await first.FinishBuildAndDrop(door, crash);

        var resumed = new TaskCompletionSource<RunStart>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var again = await first.Restart(new Scripted(Rig.Provider, resumes: true, opened: (start, _) => resumed.SetResult(start)));
        var start = await resumed.Task.WaitAsync(Patience.Token);
        Assert.Equal("mark", start.Mark);
        Assert.Equal("built", Assert.Single(start.Window).Text);
        Assert.NotNull(Assert.Single(again.Record(), Rig.Written(Act("build"), id).Invoke).Message.Key);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restart_cuts_off_an_open_act_and_continues_the_work_without_repeating_it(bool door)
    {
        var driver = new Scripted(Rig.Provider, door ? new TaskCompletionSource().Task : null, Scripted.Unfinished, acts: [ActClass.Run], resumes: true);
        await using var first = await Rig.Open(drivers: driver);
        var (id, _) = await first.Start("build it");
        if (door) await first.Build(driver, id);
        else await driver.Unsettled.Task.WaitAsync(Patience.Token);
        driver.Current.Report(new Report.Partial(1, "unfinished"));
        await first.Until(m => Rig.Written(Streamed, id)(m) && Rig.Body(m)["text"]!.GetValue<string>() == "unfinished");

        var next = door ? new Scripted(Rig.Provider, handsBack: false, plain: true) : driver;
        await using var again = await first.Restart(next);

        var lost = again.Record().Single(Rig.Written(RunClosed, id));
        Assert.Equal("lost", Rig.Body(lost)["reason"]!.GetValue<string>());
        var cut = again.Record().Single(m => Rig.Written(TurnEnded, id)(m) && m.Seq < lost.Seq);
        Assert.Equal(("cut", driver.Ran), (Rig.Body(cut)["reason"]!.GetValue<string>(), Rig.Body(cut)["ran"].Deserialize<Report.Ran>(JsonSerializerOptions.Web)));
        Assert.Equal("unfinished", Rig.Body(again.Record().Last(m => Rig.Written(Entered, id)(m) && m.Seq < cut.Seq))["entry"]!["text"]!.GetValue<string>());
        await again.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var record = again.Record();
        var intent = record.Single(Rig.Written(ActIntent, id));
        Assert.Equal(Rig.Body(intent)["act"]!.ToJsonString(), Rig.Body(record.Single(Rig.Written(ActCutOff, id)))["act"]!.ToJsonString());
        Assert.DoesNotContain(record, Rig.Written(ActOutcome, id).Invoke);
        Assert.Equal([1, 2], record.Where(Rig.Written(Opened, id)).Select(m => Rig.Body(m)["attempt"]!.GetValue<int>()));
        Assert.Equal("continue", next.Turns.Last().Input.Kind);
        var start = next.Starts.Last();
        if (door)
        {
            Assert.Single(record, Rig.Written(Act("build"), id).Invoke);
            Assert.Contains($"[call 1/1/a build]\nbuild it\n[cutoff 1/1/a]\n{Machine.CutOffNote}", start.Plain);
        }
        else
        {
            Assert.Equal("mark", start.Mark);
            var note = Assert.Single(start.Window);
            Assert.Equal((Assert.Single(driver.Happened), "Run it"), (note.Act, note.Call?.Input));
        }
    }

    [Fact]
    public async Task Runtime_shutdown_leaves_a_door_call_for_recovery()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var first = await Rig.Open(drivers: driver);
        var (id, _) = await first.Start("build");
        var door = await first.Build(driver, id);
        await first.Stop();
        Assert.Null(first.Store.Ending(door.Message.Seq));
        await first.Window.Acknowledge(door.Receipt, new Message(Done, id) { Text = "built" });
        await using var again = await first.Restart();
        await again.Ran(id, 2);
        Assert.Equal("built", Assert.Single(driver.Starts.Last().Window, e => e.Kind == Entry.ActResult).Text);
    }

    [Fact]
    public async Task Restart_closes_the_opening_stopped_before_launch_registration()
    {
        var opening = new TaskCompletionSource<RunStart>(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new Scripted(Rig.Provider, opened: (start, _) => opening.SetResult(start), launch: new TaskCompletionSource().Task);
        await using var first = await Rig.Open(drivers: driver);
        var (id, _) = await first.Start("build");
        var run = await opening.Task.WaitAsync(Patience.Token);
        first.Store.Wrote = m => { if (Rig.Became(id, SessionState.Stopping)(m)) _ = first.DropRuntime(); };
        await first.Window.SendAdmittedAsync(new Message(Stop, id) { Request = true, Deadline = first.Clock.Now + Rig.Ending }).WaitAsync(Patience.Token);
        await first.RuntimeEnded;
        await using var again = await first.Restart();
        var record = again.Record();
        var stopped = record.Single(Rig.Became(id, SessionState.Stopped));
        var close = Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.Equal((run.Run, "lost"), (Rig.Body(close)["run"]!.GetValue<int>(), Rig.Body(close)["cause"]!.ToString()));
        Assert.True(close.Seq < stopped.Seq);
    }

    [Fact]
    public async Task Stopping_during_prepare_leaves_the_start_for_recovery()
    {
        await using var first = await Rig.Open();
        await first.DropConfiguration();
        var preparing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Store.Wrote = m => { if (m.Message.Kind == ConfigurationService.Prepare) preparing.TrySetResult(); };
        var (id, _) = await first.Start("build it");
        await preparing.Task.WaitAsync(Patience.Token);
        await first.Stop();

        Assert.DoesNotContain(first.Record(), Rig.Written(Closed, id).Invoke);
        await using var again = await first.Restart(new Scripted(Rig.Provider));
        await again.Until(Rig.Became(id, SessionState.Done));
    }

    [Fact]
    public async Task A_stalled_recovery_launch_holds_its_place_but_neither_requests_nor_shutdown()
    {
        var policy = new Policy(1, Rig.Ending);
        await using var first = await Rig.Open(policy, new Scripted(Rig.Provider, new TaskCompletionSource().Task));
        var (id, _) = await first.Start("first");
        await first.Until(Rig.Written(TurnRan, id));
        var (second, _) = await first.Start("second");
        await first.Until(Rig.Became(second, SessionState.Queued));
        var launching = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new Scripted(Rig.Provider, opened: (_, _) => launching.TrySetResult(), launch: new TaskCompletionSource().Task);
        await using var again = await first.Restart(driver);

        await launching.Task.WaitAsync(Patience.Token);
        var (third, _) = await again.Start("third");
        await again.Until(Rig.Became(third, SessionState.Queued));
        await again.Stop();
        Assert.Empty(driver.Turns);

        var resumed = new Scripted(Rig.Provider);
        await using var last = await again.Restart(resumed);
        await last.Until(Rig.Became(third, SessionState.Done));
        Assert.Equal(["continue", "second", "third"], resumed.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task A_session_waiting_on_the_person_wakes_at_the_next_say_without_replaying_its_marked_turn()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, resumes: true);
        await using var first = await Rig.Open(drivers: driver);
        var (id, _) = await first.Start("build it");
        await first.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await using var again = await first.Restart(driver);

        var answer = await again.Call(Say, id, "test it");

        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        await again.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) && m.Seq > answer.Seq);
        var prepare = again.Record().Last(m => m.Message.Kind == ConfigurationService.Prepare);
        Assert.True(prepare.Seq > answer.Seq);
        Assert.Equal("mark", driver.Starts.Last().Mark);
        Assert.Empty(driver.Starts.Last().Window);
        Assert.Equal(["build it", "test it"], driver.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task A_dead_run_leaves_its_partial_text_and_its_own_acts_note_in_the_next_runs_window_after_backoff()
    {
        var driver = new Scripted(Rig.Provider, breaks: Scripted.Unfinished, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(Policy, driver);
        var (id, _) = await rig.Start("build it");
        await driver.Unsettled.Task.WaitAsync(Patience.Token);
        var run = driver.Current;
        run.Report(new Report.Partial(1, "still "));
        run.Report(new Report.Partial(1, "working"));
        run.Report(new Report.RunEnded(Scripted.Fell, 1));

        var read = await rig.Until(Rig.Written(RunClosed, id));
        Assert.Equal("cut", Rig.Body(read.Single(Rig.Written(TurnEnded, id)))["reason"]!.GetValue<string>());
        await rig.Advance(Policy.Backoff);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        Assert.Equal([("partial", "still working"), (Entry.CutOff, Machine.CutOffNote)], driver.Starts.Last().Window.TakeLast(2).Select(e => (e.Kind, e.Text)));
        Assert.Equal("continue", driver.Turns.Last().Input.Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Repeated_deaths_fail_the_session_with_the_last_reason_after_the_allowed_retries(bool beforeReady)
    {
        var last = Policy.Retries + 1;
        Report.RunEnded Fell(int run) => new($"{Scripted.Fell} in run {run}", 1);
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, opened: (start, sink) =>
        {
            if (beforeReady && start.Run > 1) sink.Report(Fell(start.Run));
        });
        await using var rig = await Rig.Open(Policy, driver);
        rig.Store.Wrote = m =>
        {
            if (m.Message.Kind == TurnRan) driver.Current.Report(Fell(Rig.Body(m)["run"]!.GetValue<int>()));
        };
        var (id, _) = await rig.Start("build it");

        for (var run = 1; run < last; run++)
        {
            var read = await rig.Until(m => m.Message.Kind == Closed || m.Message.Kind == RunClosed && Rig.Body(m)["run"]!.GetValue<int>() == run);
            Assert.Equal(Fell(run).Reason, Rig.Body(read[^1])["reason"]?.GetValue<string>() ?? Rig.Body(read[^1])["failed"]!.GetValue<string>());
            await rig.Advance(Policy.Backoff);
        }
        var failed = await rig.Until(Rig.Became(id, SessionState.Failed));
        Assert.Contains(Fell(last).Reason, Rig.Body(failed[^1])["why"]?.GetValue<string>());
    }
}
