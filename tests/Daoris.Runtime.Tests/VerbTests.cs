using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class VerbTests
{
    [Theory]
    [InlineData(TurnEnded, false)]
    [InlineData(RunClosed, false)]
    [InlineData(RunClosed, true)]
    public async Task A_life_unable_to_record_a_turn_or_run_end_releases_the_attempt_and_place(string kind, bool transientFirst)
    {
        var hold = new TaskCompletionSource();
        var driver = new Scripted(Rig.Provider, hold.Task);
        var policy = new Policy(1, Rig.Ending);
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = kind }, Rig.Machine(), policy, [driver]);
        var (id, _) = await rig.Start("first");
        await rig.Until(Rig.Written(TurnRan, id));
        var (next, _) = await rig.Start("next");
        await rig.Until(Rig.Became(next, SessionState.Queued));

        if (transientFirst) rig.Store.FailOnce(RunClosed, new IOException("busy"));
        if (kind == RunClosed) hold.SetResult();
        else Assert.Equal(Refused, (await rig.Call(Interrupt, id)).Reply?.Message.Kind);
        var admitted = rig.Until(Rig.Written(TurnStarted, next));
        if (transientFirst) await rig.Advance(policy.Backoff, admitted);
        await admitted;
        if (transientFirst) Assert.Single(rig.Record(), Rig.Written(RunClosed, id).Invoke);
        var consumer = Rig.Body(rig.Record().Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>();
        await rig.Until(m => m.Message.Kind == Kinds.ConsumerEnded && m.Message.Attrs["consumer"] == Value.Of(consumer));
        Assert.DoesNotContain(rig.Record(), Rig.Written(Closed, id).Invoke);
        Assert.True(driver.Disposed.Task.IsCompleted);
        Assert.Equal(Refused, (await rig.Call(Say, id, "again")).Reply?.Message.Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Shutdown_leaves_a_start_for_the_next_runtime_while_still_routing_process_exits(bool stopAtTake)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, probe: true);
        await using var rig = await Rig.Open(drivers: driver);
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("probe", (_, ct) => exit.Task.WaitAsync(ct).WaitAsync(Patience.Token));
        var (id, _) = await rig.Start("first");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        if (stopAtTake) rig.Store.Taken = take => { if (take.Taker == rig.Runtime && take.Request) rig.RequestStop(); };
        else
        {
            rig.RequestStop();
            await driver.Closing.Task.WaitAsync(Patience.Token);
        }
        var start = await rig.Window.SendAdmittedAsync(rig.Starting("next"));
        if (stopAtTake) await driver.Closing.Task.WaitAsync(Patience.Token);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Hal.Protocol.HalProtocol.EndGroup);
        exit.SetResult(17);
        await rig.Stop();

        Assert.True(driver.Disposed.Task.IsCompleted);
        Assert.Contains(rig.Record(), m => m.Message.Kind == Hal.Protocol.HalProtocol.EndGroup);
        Assert.Null(Rig.Body(rig.Record().Single(Rig.Written(RunClosed, id)))["exit"]);
        Assert.Contains(rig.Store.Load().Requests, r => r.Seq == start.Seq && !r.Taken);
    }

    [Fact]
    public async Task Shutdown_forces_the_group_once_the_graceful_close_bound_expires()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, probe: true);
        await using var rig = await Rig.Open(drivers: driver);
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        rig.Processes.Register("probe", (_, killed) => new TaskCompletionSource<int>().Task.WaitAsync(killed).WaitAsync(Patience.Token));
        var (id, _) = await rig.Start("build");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var stopping = rig.Stop();
        await driver.Closing.Task.WaitAsync(Patience.Token);
        Assert.Equal(1, rig.Processes.Alive);
        await rig.Advance(Rig.Ending);
        await stopping;
        Assert.Equal(0, rig.Processes.Alive);
        Assert.Single(rig.Record(), Rig.Written(RunClosed, id).Invoke);
    }

    readonly Scripted deaf = new(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf);

    async Task<(string Id, Task<Answer> Pending)> Holding(Rig rig, string verb)
    {
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnRan, id));
        var pending = rig.Call(verb, id);
        await deaf.Interrupted.WaitAsync(Patience.Token);
        var request = rig.Record().Single(Rig.Written(verb, id));
        Assert.True(Assert.Single(rig.Store.Load().Takes, t => t.Seq == request.Seq).Started);
        return (id, pending);
    }

    [Fact]
    public async Task A_denied_stop_fact_fails_the_session_and_refuses_the_stop()
    {
        var clock = new FakeClock();
        var at = clock.Now + Rig.Ending;
        var store = new Rig.Recorded { Deny = Became, DenyWhen = [new("now", Op.Eq, Value.Of(at.ToUnixTimeMilliseconds()))] };
        await using var rig = await Rig.Open(store, Rig.Machine(), null, [deaf], clock: clock);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        clock.Now = at;
        store.Wrote = m => { if (Rig.Became(id, SessionState.Stopping)(m)) clock.Now += Rig.Ending; };

        Assert.Equal(Refused, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        var failed = Assert.Single(rig.Record(), Rig.Written(Closed, id).Invoke);
        Assert.Contains(Became, Rig.Body(failed)["failed"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_refusal_cannot_credit_a_second_stop_with_the_first_stop(bool settling)
    {
        var settings = Rig.Machine().Replace("\"defaults\":{", """ "defaults":{"onLimit":["stop"],""");
        await using var rig = await Rig.Open(settings, drivers: deaf);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        if (settling) rig.Store.FailOnce(RunClosed, new Rig.Recorded.Busy());
        deaf.Current.End("limited");
        if (settling) await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        else await rig.Until(Rig.Became(id, SessionState.Stopped));
        rig.Store.FailOnce(Refused, new InvalidOperationException("permanent"));
        Assert.Equal(Refused, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        if (settling) rig.Clock.Now += rig.Backoff;
        Assert.Equal(CarriedOut, (await rig.Call(Resume, id)).Reply?.Message.Kind);
    }

    [Fact]
    public async Task A_direct_keyed_stop_is_refused_before_it_can_change_the_session()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var (id, _) = await rig.Start("build");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var stop = new Message(Stop, id) { About = rig.Runtime, Key = "stop", Request = true, Deadline = rig.Clock.Now + Rig.Ending };

        var answer = await rig.Window.CallAsync(stop).WaitAsync(Patience.Token);

        Assert.Equal(Refused, answer.Reply?.Message.Kind);
        Assert.DoesNotContain(rig.Record(), Rig.Became(id, SessionState.Stopped).Invoke);
    }

    [Theory]
    [InlineData(Stop, CarriedOut, false)]
    [InlineData(ChangeLimit, CarriedOut, false)]
    [InlineData(Interrupt, Refused, false)]
    [InlineData(Stop, CarriedOut, true)]
    [InlineData(ChangeLimit, CarriedOut, true)]
    public async Task Recovery_answers_a_started_verb_from_the_committed_session_before_the_lease_expires(string kind, string expected, bool shutdown)
    {
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, _) = await rig.Start("build");
        await rig.Until(Rig.Written(TurnRan, id));
        var verb = new Message(kind, id) { Key = "verb", Request = true, Deadline = rig.Clock.Now + Rig.Ending };
        if (kind == ChangeLimit)
        {
            deaf.Current.End("limited");
            await rig.Until(Rig.Written(Waiting, id));
            verb = verb with { Attrs = Attrs.None.With("onLimit", Value.List("stop")) };
            rig.Store.FailOnce(RunClosed, new Rig.Recorded.Busy());
        }
        var sent = await rig.Window.SendAdmittedAsync(verb);
        if (kind == ChangeLimit) await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        else await deaf.Interrupted.WaitAsync(Patience.Token);
        if (shutdown)
        {
            await rig.Stop();
            Assert.Null(rig.Store.Ending(sent.Seq));
        }
        await using var again = await rig.Restart();
        if (kind != Interrupt)
        {
            var start = Assert.Single(rig.Store.Commits, c => c.Decisions.Any(d => d.Seq == sent.Seq && d.Outcome == "started"));
            var stop = start.Messages.Single(Rig.Became(id, SessionState.Stopping));
            Assert.Equal((sent.Seq, verb.Key), (stop.Message.Re, Rig.Body(stop)["stopKey"]?.ToString()));
        }
        Assert.Equal(expected, rig.Store.Ending(sent.Seq)?.Reply?.Message.Kind);
        var replay = await again.Window.CallAsync(verb).WaitAsync(Patience.Token);
        Assert.Equal((sent.Seq, expected), (replay.Seq, replay.Reply?.Message.Kind));
    }

    [Fact]
    public async Task Shutdown_refuses_a_say_behind_an_interrupt_because_the_runtime_is_stopping()
    {
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, _) = await Holding(rig, Interrupt);
        var left = rig.Call(Say, id, "again");
        await rig.Call(Context, id);

        await rig.Stop();

        var reply = (await left).Reply!.Message;
        Assert.Equal(Refused, reply.Kind);
        Assert.Contains("the runtime is stopping", reply.Text);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task A_message_said_is_one_entry_and_becomes_the_next_input_unless_taken_mid_turn(bool midTurn, bool missed)
    {
        var hold = new TaskCompletionSource();
        var driver = new Scripted(Rig.Provider, hold.Task, missed ? Scripted.Missed : null, handsBack: false, midTurn: midTurn);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));

        var answer = await rig.Call(Say, id, "and test it");
        if (midTurn) await rig.Until(Rig.Written(missed ? Deferred : Taken, id));
        hold.SetResult();

        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var said = rig.Record().Single(m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["kind"]!.GetValue<string>() == Entry.Message);
        Assert.Equal((CarriedOut, true), (answer.Reply?.Message.Kind, said.Seq < answer.Reply!.Seq));
        var taken = midTurn && !missed;
        string[] inputs = taken ? ["build it"] : ["build it", "and test it"], heard = taken ? ["and test it"] : [];
        Assert.Equal(inputs, driver.Turns.Select(t => t.Input.Text));
        Assert.Equal(heard, driver.Heard.Select(e => e.Text));
        var entries = Rig.Body((await rig.Call(Context, id)).Reply!)["entries"]!.AsArray();
        Assert.Single(entries, e => e!["text"]!.GetValue<string>() == "and test it");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stop_cancels_an_open_in_the_same_life_and_gives_its_place_to_the_queue(bool late)
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new Scripted("held", breaks: late ? Scripted.Late : null, opened: (_, _) => opening.SetResult(), launch: launch.Task);
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending), driver, new Scripted(Rig.Provider));
        var (id, _) = await rig.Start("first", new Cast("held"));
        await opening.Task.WaitAsync(Patience.Token);
        var (next, _) = await rig.Start("next");
        await rig.Until(Rig.Became(next, SessionState.Queued));

        var stopping = rig.Call(Stop, id);
        try
        {
            if (late) await rig.Advance(Rig.Ending);
            Assert.Equal(CarriedOut, (await stopping).Reply?.Message.Kind);
            await rig.Until(Rig.Became(next, SessionState.Done));
        }
        finally { launch.TrySetResult(); }

        if (late) await driver.Disposed.Task.WaitAsync(Patience.Token);
        Assert.DoesNotContain(rig.Record(), Rig.Written(RunOpened, id).Invoke);
        Assert.True(driver.Opening.IsCancellationRequested);
    }

    [Fact]
    public async Task A_stop_closes_the_run_at_its_bound_even_while_the_driver_blocks_in_interrupt()
    {
        var release = new TaskCompletionSource();
        deaf.Interrupting = () => release.Task.Wait(Patience.Token);
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, stopping) = await Holding(rig, Stop);

        Answer answer;
        try
        {
            Assert.Equal(rig.Clock.Now + Rig.Ending, rig.Clock.NextDue);
            rig.Clock.Now += Rig.Ending;
            answer = await stopping.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { release.TrySetResult(); }
        await rig.Call(Interrupt, id);
        var record = rig.Record();
        var ended = record.Single(Rig.Written(TurnEnded, id));
        Stored[] order = [ended, record.Single(Rig.Written(RunClosed, id)), record.Single(Rig.Became(id, SessionState.Stopped)),
            answer.Reply!, record.Single(m => m.Message.Kind == ConfigurationService.Released)];
        Assert.Equal((CarriedOut, "interrupted"), (answer.Reply?.Message.Kind, Rig.Body(ended)["reason"]!.GetValue<string>()));
        Assert.Equal(order.Select(m => m.Seq).Order(), order.Select(m => m.Seq));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_overdue_or_refused_interrupt_closes_only_the_run_and_the_next_message_opens_another(bool refused)
    {
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, interrupt) = await Holding(rig, Interrupt);

        if (refused) deaf.Current.Report(new Report.RunEnded("cannot interrupt", 1));
        else
        {
            foreach (var part in Scripted.Parts) deaf.Current.Report(new Report.Partial(1, part));
            await rig.Advance(Rig.Ending);
        }

        var answer = await interrupt;
        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        await deaf.Disposed.Task.WaitAsync(Patience.Token);
        var record = rig.Record();
        var ended = record.Single(Rig.Written(TurnEnded, id));
        Assert.Equal("interrupted", Rig.Body(ended)["reason"]!.GetValue<string>());
        Assert.True(ended.Seq < answer.Reply!.Seq);
        var closed = Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.Equal(refused ? 1 : 0, Rig.Body(closed)["exit"]?.GetValue<int>());
        Assert.Contains(record, Rig.Became(id, SessionState.WaitingOnPerson).Invoke);
        Assert.DoesNotContain(record, Rig.Became(id, SessionState.Stopped).Invoke);

        Assert.Equal(CarriedOut, (await rig.Call(Say, id, "go on")).Reply?.Message.Kind);
        await rig.Until(m => Rig.Written(TurnRan, id)(m) && m.Seq > answer.Reply.Seq);
        Assert.Equal(2, deaf.Starts.Count);
        Assert.Equal("go on", deaf.Turns.Last().Input.Text);
        if (!refused) Assert.Equal(Scripted.Said, Assert.Single(deaf.Starts.Last().Window, e => e.Kind == Entry.Partial).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stop_waits_behind_the_interrupt_and_both_keep_their_takes(bool pastLease)
    {
        await using var rig = await Rig.Open(new Policy(1, pastLease ? FakeClock.Lease * 2 : Rig.Ending), deaf);
        var (id, interrupt) = await Holding(rig, Interrupt);
        var stop = rig.Call(Stop, id);
        await rig.Call(Context, id);
        if (pastLease)
        {
            await rig.PastLease(id, FakeClock.Lease);
            deaf.Current.End("interrupted");
        }
        else await rig.Advance(Rig.Ending);

        var (first, second) = (await interrupt, await stop);
        Assert.Equal((CarriedOut, CarriedOut), (first.Reply?.Message.Kind, second.Reply?.Message.Kind));
        var stopped = rig.Record().Single(Rig.Became(id, SessionState.Stopped));
        Assert.True(first.Reply!.Seq < stopped.Seq && stopped.Seq < second.Reply!.Seq);
    }

    [Fact]
    public async Task Two_interrupts_answered_in_time_keep_the_same_run()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnRan, id));
        await rig.Call(Say, id, "go on");
        var answer = await rig.Call(Interrupt, id);
        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        await rig.Ran(id, 2);

        Assert.Equal(CarriedOut, (await rig.Call(Interrupt, id)).Reply?.Message.Kind);
        Assert.Single(driver.Starts);
        Assert.DoesNotContain(rig.Record(), Rig.Written(RunClosed, id).Invoke);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_throwing_close_preserves_the_stop_or_park_and_releases_the_place(bool park)
    {
        var driver = new Scripted("held", breaks: Scripted.CloseThrows, handsBack: false);
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending), driver, new Scripted(Rig.Provider));
        var (id, _) = await rig.Start("first", new Cast("held"));
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var (next, _) = await rig.Start("next");
        await rig.Until(Rig.Became(next, SessionState.Queued));

        if (park)
        {
            await rig.Call(Interrupt, id);
            rig.Clock.Now = rig.Record().Single(Rig.Written(Park, id)).Message.Due!.Value;
        }
        else Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        var read = await rig.Until(Rig.Became(next, SessionState.Done));
        Assert.Contains(read, Rig.Became(id, park ? SessionState.WaitingOnPerson : SessionState.Stopped).Invoke);
        Assert.Single(read, Rig.Written(RunClosed, id).Invoke);
        Assert.DoesNotContain(read, Rig.Written(Closed, id).Invoke);
    }

    [Fact]
    public async Task A_say_whose_call_throws_is_answered_and_its_session_fails()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, new TaskCompletionSource().Task, Scripted.SayThrows, midTurn: true));
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));

        var answer = await rig.Call(Say, id, "and test it");

        Assert.NotNull(answer.Reply);
        Assert.Contains(Scripted.Fell, Rig.Body((await rig.Until(Rig.Became(id, SessionState.Failed)))[^1])["why"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_verb_held_while_it_is_carried_out_holds_up_no_other_sessions_request()
    {
        var hold = new TaskCompletionSource();
        await using var rig = await Rig.Open(null, deaf, new Scripted("other", hold.Task));
        var (first, _) = await rig.Start("first");
        await rig.Until(Rig.Written(TurnStarted, first));
        var (second, _) = await rig.Start("second", new Cast("other"));
        await rig.Until(Rig.Written(TurnStarted, second));
        var interrupting = rig.Call(Interrupt, first);
        await deaf.Interrupted.WaitAsync(Patience.Token);

        hold.SetResult();

        await rig.Until(Rig.Written(Closed, second));
        Assert.False(interrupting.IsCompleted);
    }

    [Fact]
    public async Task A_resume_opens_the_next_attempt_from_the_entries_kept_waits_on_the_person_and_ignores_the_previous_run()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Stop, id);
        var old = driver.Current;
        old.Report(new Report.ActProposed(new(1, 1, "late"), ActClass.Run, null, "old"));

        var answer = await rig.Call(Resume, id);

        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        var read = await rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) && m.Seq > answer.Reply!.Seq);
        Assert.Equal([Value.Of(1), Value.Of(2)], rig.Record().Where(m => m.Message.Kind == ConfigurationService.Prepare).Select(m => m.Message.Attrs["attempt"]));
        Assert.Equal(2, Rig.Body(read.Last(Rig.Written(Opened, id)))["attempt"]!.GetValue<int>());
        Assert.Equal(read.Where(Rig.Written(Entered, id)).Select(m => Rig.Body(m)["entry"]!["n"]!.GetValue<int>()), driver.Starts.Last().Window.Select(e => e.N));
        Assert.Single(read, Rig.Written(TurnStarted, id).Invoke);
        Assert.DoesNotContain(read, Rig.Written(ActIntent, id).Invoke);

        old.Report(new Report.TurnEnded(1, "late"));
        await rig.Call(Say, id, "go on");
        var next = await rig.Until(m => Rig.Written(TurnStarted, id)(m) && m.Seq > answer.Reply!.Seq);
        Assert.DoesNotContain(next, m => Rig.Written(TurnEnded, id)(m) && Rig.Body(m)["reason"]!.GetValue<string>() == "late");
    }

    [Fact]
    public async Task A_queued_session_stopped_leaves_the_queue_and_resumed_queues_again()
    {
        var hold = new TaskCompletionSource();
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending), new Scripted("held", hold.Task), new Scripted(Rig.Provider));
        var (first, _) = await rig.Start("first", new Cast("held"));
        await rig.Until(Rig.Written(TurnStarted, first));
        var (second, _) = await rig.Start("second");
        await rig.Until(Rig.Became(second, SessionState.Queued));
        await rig.Call(Stop, second);
        var resumed = await rig.Call(Resume, second);
        await rig.Until(m => Rig.Became(second, SessionState.Queued)(m) && m.Seq > resumed.Reply!.Seq);

        hold.SetResult();

        await rig.Until(Rig.Became(second, SessionState.Done));
        var record = rig.Record();
        Assert.Equal([Value.Of(1), Value.Of(2)], record.Where(m => m.Message.Kind == ConfigurationService.Prepare && m.Message.Subject == second)
            .Select(m => m.Message.Attrs["attempt"]));
        Assert.True(record.Single(Rig.Written(RunClosed, first)).Seq < record.Single(Rig.Written(RunOpened, second)).Seq);
    }

    [Theory]
    [InlineData("its session's life", Interrupt, "no turn of it is running")]
    [InlineData("no life", Context, "it names no session")]
    public async Task An_invalid_request_is_refused_with_the_sentence_why_even_after_backoff(string route, string kind, string why)
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        rig.Store.FailOnce(Refused, new Rig.Recorded.Busy());
        var pending = rig.Call(kind, route == "no life" ? "nobody" : id);
        await rig.Advance(rig.Backoff, Task.WhenAny(pending, rig.RuntimeEnded));
        var answer = await pending;

        Assert.Equal(Refused, answer.Reply?.Message.Kind);
        Assert.Contains(why, answer.Reply!.Message.Text);
    }
}
