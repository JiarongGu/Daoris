using System.Text.Json;
using Daoris.Admission;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

public sealed class RecoveryTests
{
    static readonly Policy Policy = new(Rig.Ending, Retries: 2);

    [Fact]
    public async Task A_stalled_first_look_queues_the_session_and_its_ticket_wakes_it_when_the_machine_can_be_read()
    {
        await using var rig = await Rig.Open(drivers: WaitFixture.Held());
        // A rolled-back Hal read stays parked until the kernel's retry.
        rig.Store.FailOnce(changes => changes.Taken.Any(t => rig.Store.Get(t.Seq)?.Message.Kind == HalProtocol.Load),
            new Rig.Recorded.Busy());
        var (id, _) = await rig.Start("build");
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var retry = rig.Clock.Now + FakeClock.Retry;
        await rig.Clock.UntilWaiting(retry, bound.Token);
        await rig.Clock.UntilWaiting(rig.Clock.Now + Scheduler.Beat, bound.Token);
        var ticket = Assert.IsType<Ticket>(rig.Service.LifeOf(id)!.Place);
        rig.Clock.Now += Scheduler.Beat;
        await rig.Until(Rig.Became(id, SessionState.Queued)).WaitAsync(bound.Token);
        Assert.False(ticket.FirstLook.IsCompleted);
        // What is said meanwhile is read at once.
        Assert.Equal(Queued, (await rig.Call(Say, id, "and test it").WaitAsync(bound.Token)).Reply?.Message.Kind);
        rig.Clock.Now = retry;
        await rig.Ran(id, 1).WaitAsync(bound.Token);
        Assert.Same(ticket, rig.Service.LifeOf(id)!.Place);
    }

    [Fact]
    public async Task A_cancelled_grant_wakes_the_queued_attempt_with_a_failure()
    {
        await using var rig = await Rig.Open();
        rig.Load.MemoryAvailable = 0;
        using var queued = new Life(default);
        Task<Ticket> Ask(string id) => AdmissionService.AskAsync(rig.RuntimeHandle, new("session", "p", "r", id),
            rig.Clock.Now + Rig.Ending, Patience.Token);
        using var first = await Ask("first");
        queued.Place = await Ask("queued");
        await queued.Place.FirstLook.WaitAsync(Patience.Token);
        Assert.False(queued.Admission().Given);
        queued.Place.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.Place.Granted.WaitAsync(Patience.Token));
        Assert.IsType<Input.Failed>(await queued.Next().WaitAsync(TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public async Task The_replacement_keeps_the_queued_ticket_and_its_inbox_wakes_on_the_grant()
    {
        await using var rig = await Rig.Open(drivers: WaitFixture.Held());
        rig.Load.MemoryAvailable = 0;
        using var first = await AdmissionService.AskAsync(rig.RuntimeHandle, new("session", "p", "r", "first"),
            rig.Clock.Now + Rig.Ending, Patience.Token);
        await first.Granted.WaitAsync(Patience.Token);
        var (id, _) = await rig.Start("queued", until: SessionState.Queued);
        var old = rig.Service.LifeOf(id)!;
        var ticket = Assert.IsType<Ticket>(old.Place);
        var queued = rig.Record().Last(Rig.Became(id, SessionState.Queued));
        old.Cancel();
        await rig.Until(Rig.Written(Opened, id), queued.Seq);
        await rig.Service.AttemptAsync(id).WaitAsync(Patience.Token);
        var replacement = rig.Service.LifeOf(id)!;
        Assert.NotSame(old, replacement);
        Assert.Null(old.Place);
        Assert.Same(ticket, replacement.Place);
        Assert.False(ticket.Granted.IsCompleted);
        first.Dispose();
        await rig.Ran(id, 1).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.True(ticket.Granted.IsCompletedSuccessfully);
        Assert.Same(replacement, rig.Service.LifeOf(id));
        Assert.Single(rig.Record(), Rig.Written(AdmissionService.Ask, id).Invoke);
    }

    [Theory]
    [InlineData(0, "another")]
    [InlineData(1, "change")]
    public void A_limit_stop_requires_both_the_sequence_and_key(int offset, string key)
    {
        var request = new Stored(7, 1, default, new Message(ChangeLimit, "s") { Key = "change" });
        var stop = new SessionFact.Became("s", SessionState.Stopped, StopKey: key) { Re = request.Seq + offset };
        var session = Session.Fold(new Session("s"), SessionFact.Read(stop.ToMessage()));
        Assert.False(session.Accepted(request));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Recovery_settles_a_recorded_door_reply_even_when_no_run_will_resume(bool died)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var first = await Rig.Open(Policy with { Retries = 0 }, driver);
        var (id, _) = await first.Start("build");
        var door = await first.Build(driver, id);
        if (died) driver.Current.Report(new Report.RunEnded("failed"));
        else await first.Call(Stop, id);
        await first.Until(Rig.Became(id, SessionState.Stopped));
        await first.FinishBuildAndDrop(door);

        var settled = new TaskCompletionSource<Stored>(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Store.Wrote = m => { if (m.Message.Kind is ActOutcome or ActCutOff) settled.TrySetResult(m); };
        await using var again = await first.Restart();
        var outcome = await settled.Task.WaitAsync(Patience.Token);
        Assert.Equal((ActOutcome, door.Message.Seq), (outcome.Message.Kind, outcome.Message.Re));
        Assert.Equal("built", Rig.Body(outcome)["result"]!["text"]!.GetValue<string>());
        await again.Stop();
        Assert.Single(driver.Starts);
        Assert.True(Rig.Became(id, SessionState.Stopped)(again.Record().Last(Rig.Written(Became, id))));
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

    [Theory, ClassData(typeof(Both))]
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
            Assert.Contains($"[call 1/1/a build]\nbuild it\n[cutoff 1/1/a]\n{SessionFact.CutOff.Unknown}", start.Plain);
        }
        else
        {
            Assert.Equal("mark", start.Mark);
            var note = Assert.Single(start.Window);
            Assert.Equal((Assert.Single(driver.Happened), "Run it"), (note.Act, note.Call?.Input));
        }
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Restart_tells_an_act_the_person_never_allowed_from_one_that_may_have_run(bool allowed)
    {
        var driver = new Scripted(Rig.Provider, breaks: Scripted.Unfinished, acts: [ActClass.Run], resumes: true);
        await using var first = await Rig.Open(Rig.Machine(doors: (ActClass.Run, "ask")), drivers: driver);
        var (id, _) = await first.Start("build it");
        var card = await first.Asked();
        if (allowed)
        {
            await first.Answer(card, "once");
            await driver.Unsettled.Task.WaitAsync(Patience.Token);
        }

        await using var again = await first.Restart();
        var cut = Rig.Body((await again.Until(Rig.Written(ActCutOff, id)))[^1]);
        Assert.Equal(!allowed, cut["unstarted"]?.GetValue<bool>() == true);
        Assert.Equal(allowed ? SessionFact.CutOff.Unknown : Machine.UnstartedNote, cut["note"]!["text"]!.GetValue<string>());
        Assert.Equal(allowed ? 1 : 0, driver.Happened.Count);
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
    public async Task A_different_provider_after_recovery_uses_its_own_costs()
    {
        await using var first = await Rig.Open(drivers: WaitFixture.Held());
        var id = await first.Running();
        const string other = "another";
        await using var again = await first.Restart(new Scripted(other), Rig.Machine().Replace(Rig.Provider, other));
        await again.Until(Rig.Written(Closed, id));
        Assert.Equal(Kernel.Value.Of(other), again.Record().Last(Rig.Written(AdmissionService.Ask, id)).Message.Attrs["key"]);
    }

    [Fact]
    public async Task A_conversation_whose_driver_is_gone_stops_with_the_reason_and_goes_on_once_it_is_back()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var first = await Rig.Open(drivers: driver);
        var (id, _) = await first.Start("build it", until: SessionState.WaitingOnPerson);
        await using var without = await first.Restart(new Scripted("another"));
        var said = await without.Call(Say, id, "test it");
        Assert.Equal(Queued, said.Reply?.Message.Kind);
        Assert.Equal(said.Seq, said.Reply!.Message.Re);
        async Task<string?> Stops(long after) =>
            Rig.Body((await without.Until(Rig.Became(id, SessionState.Stopped), after))[^1])["why"]?.GetValue<string>();
        Assert.Equal("scripted has no driver here", await Stops(said.Seq));
        Assert.Equal("scripted has no driver here", await Stops((await without.Call(Resume, id)).Seq));
        Assert.DoesNotContain(without.Record(), Rig.Written(Closed, id).Invoke);

        await using var again = await without.Restart(driver);
        var resumed = await again.Call(Resume, id);
        Assert.Equal(CarriedOut, resumed.Reply?.Message.Kind);
        await again.Until(Rig.Became(id, SessionState.WaitingOnPerson), resumed.Seq);
        Assert.Equal(["build it", "test it"], driver.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task A_stalled_recovery_launch_holds_its_place_but_neither_requests_nor_shutdown()
    {
        var policy = new Policy(Rig.Ending);
        await using var first = await Rig.Open(policy, new Scripted(Rig.Provider, new TaskCompletionSource().Task));
        first.Load.MemoryAvailable = 0;
        var (id, _) = await first.Start("first");
        await first.Until(Rig.Written(TurnRan, id));
        var (second, _) = await first.Start("second", until: SessionState.Queued);
        var launching = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new Scripted(Rig.Provider, opened: (_, _) => launching.TrySetResult(), launch: new TaskCompletionSource().Task);
        await using var again = await first.Restart(driver);

        await launching.Task.WaitAsync(Patience.Token);
        var reasked = again.Record().Last(Rig.Written(AdmissionService.Ask, second));
        Assert.Equal(Kernel.Value.Of(Rig.Provider), reasked.Message.Attrs["key"]);
        var (third, _) = await again.Start("third", until: SessionState.Queued);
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
        var (id, _) = await first.Start("build it", until: SessionState.WaitingOnPerson);
        await using var again = await first.Restart(driver);

        var answer = await again.Call(Say, id, "test it");

        Assert.Equal(Queued, answer.Reply?.Message.Kind);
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
        Assert.Equal([("partial", "still working"), (Entry.CutOff, SessionFact.CutOff.Unknown)], driver.Starts.Last().Window.TakeLast(2).Select(e => (e.Kind, e.Text)));
        Assert.Equal("continue", driver.Turns.Last().Input.Kind);
    }

    [Fact]
    public async Task A_start_whose_folder_answers_late_holds_up_no_other_session_and_what_it_is_told_meanwhile_comes_after_it()
    {
        var (asleep, reached) = (new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously), new TaskCompletionSource());
        await using var rig = await Rig.Open(drivers: WaitFixture.Held());
        var id = await rig.Running();
        rig.Finding = (folder, until) =>
        {
            if (folder != "/asleep") return Task.FromResult<string?>(null);
            reached.TrySetResult();
            return asleep.Task.WaitAsync(until);
        };
        var slow = rig.Window.CallAsync(rig.Starting("later", folder: "/asleep"));
        await reached.Task.WaitAsync(Patience.Token);

        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        var (other, _) = await rig.Start("at once", until: SessionState.Working);

        var late = rig.Record().Single(m => m.Message.Kind == Start && m.Message.Body == "later").Seq.ToString();
        // This message is withdrawn while it waits its turn. The next one must still wait for the start.
        using var cancel = new CancellationTokenSource();
        var withdrawn = rig.Window.CallAsync(new Kernel.Message(Say, late) { Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = "ignore this" }, cancel: cancel.Token);
        await rig.Call(RuntimeProtocol.Context, other);
        cancel.Cancel();
        Assert.Equal(Kernel.Kinds.Ended, (await withdrawn.WaitAsync(Patience.Token)).Word);
        await rig.Call(RuntimeProtocol.Context, other);
        var said = rig.Call(Say, late, "and test it");
        Assert.Equal(CarriedOut, (await rig.Call(Stop, other)).Reply?.Message.Kind);
        Assert.False(slow.IsCompleted || said.IsCompleted);
        asleep.SetResult(null);
        Assert.Equal(Started, (await slow.WaitAsync(Patience.Token)).Reply?.Message.Kind);
        Assert.Equal(Queued, (await said).Reply?.Message.Kind);
    }

    [Fact]
    public async Task Folders_that_never_answer_hold_up_no_conversation_without_a_project()
    {
        var (awake, reached) = (new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new TaskCompletionSource());
        string[] asleep = ["//server/share/work", "//wsl.localhost/Garden/work"];
        await using var rig = await Rig.Open(drivers: WaitFixture.Held());
        rig.Waking = path =>
        {
            if (!asleep.Contains(path)) return Task.CompletedTask;
            reached.TrySetResult();
            return awake.Task;
        };
        var slow = asleep.Select(folder => rig.Window.CallAsync(rig.Starting("later", folder: folder))).ToArray();
        try
        {
            await reached.Task.WaitAsync(Patience.Token);

            // The sleeping folder has the only place Hal gives to files here, and the other start waits behind it.
            var request = rig.Starting("just talk") with { Attrs = Kernel.Attrs.None.With("role", "builder") };
            var started = await rig.Window.CallAsync(request).WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(Started, started.Reply?.Message.Kind);
            var own = Assert.IsType<Kernel.Value.Text>(started.Reply!.Message.Attrs["session"]).V;
            await rig.Until(Rig.Became(own, SessionState.Working)).WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal($"{Rig.Home}/{RuntimeService.Conversations}/{own}", Rig.Body(rig.Record().Single(Rig.Written(Requested, own).Invoke))["folder"]!.GetValue<string>());
            Assert.DoesNotContain(slow, start => start.IsCompleted);
        }
        finally { awake.SetResult(); }
        Assert.All(await Task.WhenAll(slow).WaitAsync(Patience.Token), start => Assert.Equal(Started, start.Reply?.Message.Kind));
    }

    [Fact]
    public async Task A_start_still_waiting_for_its_folder_keeps_no_process_from_ending_and_the_next_one_opens_it()
    {
        var reached = new TaskCompletionSource();
        await using var first = await Rig.Open(drivers: WaitFixture.Held());
        first.Finding = async (_, until) =>
        {
            reached.TrySetResult();
            await Task.Delay(Timeout.Infinite, until);
            return null;
        };
        var start = await first.Window.SendAdmittedAsync(first.Starting("build it") with { Key = "start" });
        await reached.Task.WaitAsync(Patience.Token);

        await using var again = await first.Restart(WaitFixture.Held());
        await again.Ran(start.Seq.ToString(), 1);
        Assert.Single(again.Record(), Rig.Written(Requested, start.Seq.ToString()).Invoke);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Repeated_deaths_stop_the_session_with_the_last_reason_and_a_resume_goes_on_with_the_same_turn(bool beforeReady)
    {
        var last = Policy.Retries + 1;
        Report.RunEnded Fell(int run) => new($"{Scripted.Fell} in run {run}", 1);
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, opened: (start, sink) =>
        {
            if (beforeReady && start.Run is > 1 && start.Run <= last) sink.Report(Fell(start.Run));
        });
        await using var rig = await Rig.Open(Policy, driver);
        var dying = true;
        rig.Store.Wrote = m =>
        {
            if (dying && m.Message.Kind == TurnRan) driver.Current.Report(Fell(Rig.Body(m)["run"]!.GetValue<int>()));
        };
        var (id, _) = await rig.Start("build it");

        for (var run = 1; run < last; run++)
        {
            var read = await rig.Until(m => m.Message.Kind == Closed || m.Message.Kind == RunClosed && Rig.Body(m)["run"]!.GetValue<int>() == run);
            Assert.Equal(Fell(run).Reason, Rig.Body(read[^1])["reason"]?.GetValue<string>() ?? Rig.Body(read[^1])["failed"]!.GetValue<string>());
            await rig.Advance(Policy.Backoff);
        }
        var stopped = await rig.Until(Rig.Became(id, SessionState.Stopped));
        Assert.Contains(Fell(last).Reason, Rig.Body(stopped[^1])["why"]?.GetValue<string>());

        dying = false;
        var resumed = await rig.Call(Resume, id);
        Assert.Equal(CarriedOut, resumed.Reply?.Message.Kind);
        await rig.Until(m => m.Seq > resumed.Seq && Rig.Written(TurnRan, id)(m));
        Assert.Equal(Entry.Continue, driver.Turns.Last().Input.Kind);
        Assert.Contains(driver.Starts.Last().Window, e => e.Text == "build it");
    }

    [Theory]
    [InlineData("the write fails")]
    [InlineData("the run cannot open")]
    public async Task A_fault_under_a_conversation_with_history_stops_it_and_a_resume_goes_on_from_there(string fault)
    {
        var broken = false;
        var driver = new Scripted(Rig.Provider, handsBack: false, opened: (_, _) => { if (broken) throw new IOException("the site is not up"); });
        await using var rig = await Rig.Open(Policy with { Retries = 0 }, driver);
        var (id, _) = await rig.Start("build it", until: SessionState.WaitingOnPerson);
        if (fault == "the write fails")
            rig.Store.FailOnce(c => c.Messages.Any(Rig.Written(TurnStarted, id)), new InvalidOperationException("the disk is full"));
        else
        {
            await WaitFixture.Park(rig, id);
            broken = true;
        }
        await rig.Call(Say, id, "and test it");
        var stopped = (await rig.Until(m => Rig.Became(id, SessionState.Stopped)(m) || Rig.Written(Closed, id)(m)))[^1];
        Assert.Equal(Became, stopped.Message.Kind);
        Assert.Contains(broken ? "the site is not up" : "the disk is full", Rig.Body(stopped)["why"]!.GetValue<string>());
        Assert.DoesNotContain(rig.Record(), Rig.Became(id, SessionState.Failed).Invoke);

        broken = false;
        var resumed = await rig.Call(Resume, id);
        Assert.Equal(CarriedOut, resumed.Reply?.Message.Kind);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson), resumed.Seq);
        // What was said is heard once, and the finished turn is not run again.
        Assert.Equal(["build it", "and test it"], driver.Turns.Select(t => t.Input.Text));
    }
}
