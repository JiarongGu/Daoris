using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class WaitTests
{
    const string Role = "work.ask.reviewer@1", Direct = "work.ask@1", Answered = "session.answered@1";
    const string Settings = """
        {
          "version": 1,
          "doors": { "ask": { "kind": "act.ask@1", "is": "tool" }, "review": { "kind": "work.ask.reviewer@1", "is": "own" } },
          "queues": { "reviews": "work.ask.reviewer@1" },
          "defaults": { "cast": { "provider": "scripted" } },
          "roles": { "reviewer": { "queues": { "reviews": true }, "cast": { "provider": "second" } } }
        }
        """;

    static Scripted Held(string provider = Rig.Provider) => new(provider, new TaskCompletionSource().Task, handsBack: false);

    static async Task<Stored> Ran(Rig rig, string id, int turn) =>
        (await rig.Until(m => Rig.Written(TurnRan, id)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == turn))[^1];

    static async Task<long> Ask(Rig rig, Scripted driver, string id, DateTimeOffset deadline, string? session = null)
    {
        await Ran(rig, id, 1);
        const string text = "what changed?";
        var body = session is null ? JsonSerializer.Serialize(new { text, role = "reviewer", deadline }) : JsonSerializer.Serialize(new { text, session, deadline });
        driver.Current.Report(new Report.ActProposed(new(1, 1, "q"), ActClass.Door, "ask", body));
        var outcome = Rig.Body((await rig.Until(Rig.Written(ActOutcome, id)))[^1]);
        Assert.Equal("done", outcome["end"]!.GetValue<string>());
        var question = long.Parse(outcome["result"]!["text"]!.GetValue<string>(), CultureInfo.InvariantCulture);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        return question;
    }

    static long Consumer(Rig rig, string id) => Rig.Body(rig.Record().Last(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>();

    [Fact]
    public void The_ask_door_requires_exactly_one_target_and_an_absolute_deadline()
    {
        var door = RunDoor.Of(Session.Ask, new(RuntimeService.Ask, DoorIs.Tool, Cell.Allow));
        var deadline = DateTimeOffset.UnixEpoch;
        const string text = "check?", session = "1";
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline, role = "r", session })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline, role = (string?)null, session })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline = "2030-01-01T12:00:00", session })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline = "2030-01-01", session })));
    }

    [Fact]
    public async Task A_malformed_ask_is_refused_before_the_outcome_and_the_session_can_continue()
    {
        var driver = Held();
        await using var rig = await Rig.Open(Settings, drivers: driver);
        var (id, _) = await rig.Start("build");
        await Ran(rig, id, 1);
        driver.Current.Report(new Report.ActProposed(new(1, 1, "q"), ActClass.Door, Session.Ask, "{}"));
        var outcome = (await rig.Until(m => Rig.Written(ActOutcome, id)(m) || Rig.Written(Closed, id)(m)))[^1];
        Assert.Equal("refused", Rig.Body(outcome)["end"]?.GetValue<string>());
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        Assert.Contains("deadline", driver.Refusal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_first_free_reader_renews_on_its_own_lease_and_its_last_text_waits_for_the_askers_next_turn(bool direct)
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (review, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, review, 1);
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + Rig.Ending, direct ? review : null);
        await rig.Call(Say, id, "keep building");
        await Ran(rig, id, 2);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Ran(rig, review, 2);
        var work = rig.Record().Single(m => m.Message.Kind == (direct ? Direct : Role));
        Assert.Equal((Consumer(rig, id), q), (work.From, work.Message.Re));
        Assert.Equal("what changed?", second.Turns.Last().Input.Text);
        for (var i = 0; i < 3; i++)
        {
            rig.Clock.Now += (direct ? Rig.DirectLease : Rig.QueueLease) / 2;
            await rig.Call(Context, review);
        }
        second.Current.Report(new Report.Text("draft"));
        second.Current.Report(new Report.Text("a new test"));
        second.Current.Report(new Report.Thought("private"));
        second.Current.Report(new Report.TurnEnded("yielded"));
        var answer = (await rig.Until(Rig.Written(Answered, id)))[^1];
        Assert.Equal(q, answer.Message.Re);
        first.Current.Report(new Report.TurnEnded("yielded"));
        await Ran(rig, id, 3);
        Assert.Equal(["build", "keep building", $"Answer to {q}\na new test"], first.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task A_say_wins_the_idle_read_and_work_about_that_session_times_out_while_it_is_busy()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("help", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(target, SessionState.WaitingOnPerson));
        await rig.Call(Say, target, "other work");
        await Ran(rig, target, 2);
        var ready = rig.Record().Single(Rig.Written(WorkReady, target)).Message;
        Assert.Equal((Consumer(rig, target), Attrs.None), (ready.About, ready.Attrs));
        var (id, _) = await rig.Start("build");
        var deadline = rig.Clock.Now + Rig.Ending;
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Wrote = m => { if (m.Message.Kind == Direct) sent.TrySetResult(); };
        var q = await Ask(rig, first, id, deadline, target);
        await sent.Task.WaitAsync(Patience.Token);
        await rig.Advance(Rig.Ending);
        await Ran(rig, id, 2);
        var work = rig.Record().Single(m => m.Message.Kind == Direct);
        Assert.Equal((Consumer(rig, target), deadline, q), (work.Message.About, work.Message.Deadline, work.Message.Re));
        Assert.Equal($"Answer to {q}\n{Kinds.TimedOut}", first.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task The_gate_can_deny_the_work_even_when_the_door_is_allowed()
    {
        var first = Held();
        const string kind = "work.inspect@1";
        var settings = Settings.Replace(Role, kind).Replace("\"defaults\": {", "\"defaults\": { \"doors\": { \"review\": false },");
        await using var rig = await Rig.Open(settings, drivers: first);
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + FakeClock.Lease);
        await Ran(rig, id, 2);
        var record = rig.Record();
        Assert.Equal(q, record.Single(Rig.Written(Answered, id)).Message.Re);
        Assert.Contains(Kinds.Refused, first.Turns.Last().Input.Text);
        Assert.Equal(Consumer(rig, id), record.Single(m => m.Message.Kind == kind).From);
    }

    [Fact]
    public async Task A_parked_target_takes_its_own_question_and_stopping_the_taker_interrupts_the_asker()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Park(rig, target);
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + FakeClock.Lease, target);
        await Ran(rig, target, 2);
        Assert.Equal("what changed?", second.Turns.Last().Input.Text);
        await rig.Call(Stop, target);
        await Ran(rig, id, 2);
        Assert.Equal(q, rig.Record().Single(Rig.Written(Answered, id)).Message.Re);
        Assert.Equal($"Answer to {q}\n{Kinds.Interrupted}", first.Turns.Last().Input.Text);
    }

    static async Task Park(Rig rig, string id, DateTimeOffset? expected = null)
    {
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Interrupt, id);
        if (expected is { } due) Assert.Equal(due, rig.Clock.NextDue);
        rig.Clock.Now += rig.Park;
        await rig.Until(Rig.Written(RunClosed, id));
    }

    [Theory]
    [InlineData("limited")]
    [InlineData("overflow")]
    [InlineData("providerFailed")]
    [InlineData("interrupted")]
    public async Task Every_unsuccessful_turn_end_parks_the_idle_run_before_a_later_reset(string reason)
    {
        var driver = Held();
        var policy = new Policy(1, Rig.Ending) { Park = Rig.Ending / 2 };
        await using var rig = await Rig.Open(policy, driver);
        var (id, _) = await rig.Start("build");
        await Ran(rig, id, 1);
        var consumer = Rig.Body((await rig.Until(Rig.Written(Opened, id)))[^1])["consumer"]!.GetValue<long>();
        if (reason == "interrupted") await rig.Call(Interrupt, id);
        else driver.Current.Report(new Report.TurnEnded(reason));
        await Park(rig, id, rig.Clock.Now + policy.Park);
        await rig.Window.SendAdmittedAsync(new Message(Reset, id) { About = consumer, Body = "ready" });
        await Ran(rig, id, 2);
        Assert.Equal(2, driver.Starts.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Parking_gives_the_place_to_the_next_session_and_a_message_or_reset_reopens_from_the_mark(bool reset)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, resumes: true);
        var policy = new Policy(1, Rig.Ending) { Park = Rig.Ending * 3 };
        await using var rig = await Rig.Open(policy, driver, new Scripted("short"));
        var (id, _) = await rig.Start("build");
        var idle = await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var (other, _) = await rig.Start("short", new("short"));
        await rig.Until(Rig.Became(other, SessionState.Queued));
        await Park(rig, id, rig.Clock.Now + policy.Park);
        await rig.Until(Rig.Became(other, SessionState.Done));
        Assert.True(driver.Disposed.Task.IsCompleted);
        if (reset)
        {
            var consumer = Rig.Body(idle.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>();
            await rig.Window.SendAsync(new Message(Reset, id) { About = consumer, Due = rig.Clock.Now + Rig.Ending, Body = "ready" });
            await rig.Advance(Rig.Ending);
        }
        else await rig.Call(Say, id, "ready");
        var ran = await Ran(rig, id, 2);
        Assert.Equal("mark", driver.Starts.Last().Mark);
        Assert.Equal("ready", driver.Turns.Last().Input.Text);
        Assert.Single(await rig.Until(m => m.Seq == ran.Seq), Rig.Written(Opened, id).Invoke);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restart_reuses_a_recorded_reply_and_reissues_only_unfinished_work(bool replied)
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + FakeClock.Lease);
        await Ran(rig, target, 2);
        if (replied)
        {
            var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            rig.Store.Wrote = m => { if (m.Message.Kind == WorkAnswer) { _ = rig.DropRuntime(); sent.SetResult(); } };
            second.Current.Report(new Report.Text("checked"));
            second.Current.Report(new Report.TurnEnded("yielded"));
            await sent.Task.WaitAsync(Patience.Token);
            Assert.DoesNotContain(rig.Record(), Rig.Written(Answered, id).Invoke);
        }
        await using var again = await rig.Restart();
        if (!replied)
        {
            await Ran(again, target, 3);
            Assert.Equal("what changed?", second.Turns.Last().Input.Text);
            second.Current.Report(new Report.Text("checked"));
            second.Current.Report(new Report.TurnEnded("yielded"));
        }
        else Assert.Equal(Answered, (await again.Until(m => m.Message.Kind is Role or Answered))[^1].Message.Kind);
        Assert.Equal(q, (await again.Until(Rig.Written(Answered, id)))[^1].Message.Re);
        await Ran(again, id, 2);
        Assert.Equal($"Answer to {q}\nchecked", first.Turns.Last().Input.Text);
        Assert.Equal(replied ? 1 : 2, again.Record().Count(m => m.Message.Kind == Role));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Losing_the_runtime_at_take_or_during_the_turn_write_returns_the_same_work_once(bool cut)
    {
        var driver = new Scripted("second", handsBack: false);
        await using var rig = await Rig.Open(Settings, drivers: driver);
        var (id, _) = await rig.Start("review", role: "reviewer");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Crash()
        {
            rig.Store.Taken = null;
            rig.Store.Writing = null;
            _ = rig.DropRuntime();
            lost.SetResult();
        }
        if (cut) rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(Rig.Written(TurnStarted, id))) return;
            Crash();
            throw new IOException("turn cut");
        };
        else rig.Store.Taken = t => { if (t.Group == "queue/reviews") Crash(); };
        var answer = rig.Call(Role, "reviewer", "check");
        await lost.Task.WaitAsync(Patience.Token);
        await rig.RestartRuntime();
        Assert.Equal(WorkAnswer, (await answer).Reply?.Message.Kind);
        Assert.Equal(["review", "check"], driver.Turns.Select(t => t.Input.Text));
        Assert.Single(rig.Record(), m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["kind"]!.GetValue<string>() == Entry.Question);
    }

    [Fact]
    public async Task Stopping_the_asker_interrupts_the_turn_before_a_resumed_question_is_taken_again()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + FakeClock.Lease);
        await Ran(rig, target, 2);
        await rig.Call(Stop, id);
        await rig.Call(Resume, id);
        await second.Interrupted.WaitAsync(Patience.Token);
        var next = await Ran(rig, target, 3);
        var prior = rig.Record().Last(m => m.Seq < next.Seq && Rig.Written(TurnEnded, target)(m));
        Assert.Equal("interrupted", Rig.Body(prior)["reason"]!.GetValue<string>());
        Assert.Equal([q, q], rig.Record().Where(m => m.Message.Kind == Role).Select(m => m.Message.Re!.Value));
    }

    [Fact]
    public async Task Work_withdrawn_as_its_turn_starts_never_reaches_the_driver()
    {
        var driver = Held();
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build");
        await Ran(rig, id, 1);
        var consumer = Rig.Body((await rig.Until(Rig.Written(Opened, id)))[^1])["consumer"]!.GetValue<long>();
        var work = await rig.Window.SendAdmittedAsync(new Message(Direct, id)
        {
            About = consumer, Request = true, Deadline = rig.Clock.Now + Rig.DirectLease, Body = "discard",
        });
        var due = rig.Clock.Now + Rig.Ending;
        var withdrawal = new Message(Kinds.Withdraw, id) { Due = due, Body = JsonSerializer.Serialize(new { seq = work.Seq }) };
        Assert.Equal(Verdict.Scheduled, (await rig.Window.SendAsync(withdrawal)).Verdict);
        // The kernel fires the withdrawal before committing the working state that follows turn.started.
        rig.Store.Wrote = m => { if (Rig.Written(TurnStarted, id)(m)) rig.Clock.Now = due; };
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var start = (await rig.Until(m => m.Seq > work.Seq && Rig.Written(TurnStarted, id)(m)))[^1];
        var end = (await rig.Until(m => m.Seq > start.Seq && Rig.Written(TurnEnded, id)(m)))[^1];
        Assert.Single(driver.Turns);
        Assert.Equal("withdrawal", Rig.Body(end)["interruptedBy"]!.GetValue<string>());
    }

    [Fact]
    public async Task Withdrawing_a_direct_question_in_the_admission_queue_keeps_only_the_other_input()
    {
        var second = new Scripted("second", handsBack: false);
        await using var rig = await Rig.Open(Settings, new Policy(1, Rig.Ending), Held(), second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Park(rig, target);
        var (busy, _) = await rig.Start("busy");
        await Ran(rig, busy, 1);
        var consumer = Rig.Body((await rig.Until(Rig.Written(Opened, target)))[^1])["consumer"]!.GetValue<long>();
        using var withdraw = new CancellationTokenSource();
        var ask = rig.Window.CallAsync(new Message(Direct, target)
        {
            About = consumer, Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = "discard",
        }, cancel: withdraw.Token);
        var queued = (await rig.Until(Rig.Became(target, SessionState.Queued)))[^1];
        await rig.Call(Say, target, "keep");
        withdraw.Cancel();
        await ask.WaitAsync(Patience.Token);
        await rig.Until(m => m.Seq > queued.Seq && Rig.Became(target, SessionState.WaitingOnPerson)(m));
        await rig.Call(Stop, busy);
        await Ran(rig, target, 2);
        Assert.Equal("keep", second.Turns.ElementAt(1).Input.Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_parked_reader_without_a_place_returns_the_request_for_another_member_or_timeout(bool available)
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, new Policy(1, Rig.Ending), first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Park(rig, target);
        var (busy, _) = await rig.Start("busy", new(Rig.Provider), role: "reviewer");
        await Ran(rig, busy, 1);
        var taken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumer = Consumer(rig, target);
        rig.Store.Taken = t => { if (t.Request && t.Taker == consumer) taken.TrySetResult(); };
        var request = rig.Window.CallAsync(new Message(Role, "reviewer")
        {
            Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = "check",
        }).WaitAsync(Patience.Token);
        await taken.Task.WaitAsync(Patience.Token);
        if (available)
        {
            first.Current.Report(new Report.TurnEnded("yielded"));
            await Ran(rig, busy, 2);
            first.Current.Report(new Report.TurnEnded("yielded"));
            Assert.Equal(Consumer(rig, busy), (await request).Reply?.From);
        }
        else
        {
            rig.Clock.Now += Rig.Ending;
            Assert.Equal(Kinds.TimedOut, (await request).Word);
        }
        Assert.DoesNotContain(rig.Record(), Rig.Became(target, SessionState.Queued).Invoke);
        Assert.Single(second.Turns);
    }

    [Fact]
    public async Task A_role_request_racing_a_parked_readers_stop_is_still_available_after_stop()
    {
        await using var rig = await Rig.Open(Settings, drivers: new Scripted("second", handsBack: false));
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Park(rig, target);
        using var resume = new ManualResetEventSlim();
        await using var again = await rig.Restart(attached: _ => resume.Wait(Patience.Token));
        var stop = again.Call(Stop, target);
        Task<Answer> work;
        try
        {
            await again.Call(Context, target);
            work = again.Call(Role, "reviewer", "check");
            await again.Until(m => m.Message.Kind == Role);
        }
        finally { resume.Set(); }
        Assert.Equal(CarriedOut, (await stop).Reply?.Message.Kind);
        await again.Call(Resume, target);
        Assert.Equal(WorkAnswer, (await work).Reply?.Message.Kind);
        Assert.Equal(CarriedOut, (await again.Call(Stop, target)).Reply?.Message.Kind);
    }

    [Fact]
    public async Task A_question_about_one_session_wakes_its_new_consumer_after_a_restart_with_no_role_subscription()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("help", new("second"));
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(target, SessionState.WaitingOnPerson));
        await using var again = await rig.Restart();
        var (id, _) = await again.Start("build");
        var q = await Ask(again, first, id, again.Clock.Now + FakeClock.Lease, target);
        await Ran(again, target, 2);
        await Park(again, id);
        second.Current.Report(new Report.Text("checked"));
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Ran(again, id, 2);
        var work = again.Record().Single(m => m.Message.Kind == Direct);
        Assert.Equal((Consumer(again, target), q), (work.Message.About, work.Message.Re));
        Assert.Equal(["help", "what changed?"], second.Turns.Select(t => t.Input.Text));
        Assert.Equal($"Answer to {q}\nchecked", first.Turns.Last().Input.Text);
        Assert.Equal(2, first.Starts.Count);
    }

    [Fact]
    public async Task An_open_question_is_reissued_from_a_new_consumer_with_only_the_time_left_and_a_timeout_wakes_the_asker_once()
    {
        var driver = Held();
        await using var first = await Rig.Open(Settings, drivers: driver);
        var deadline = first.Clock.Now + FakeClock.Lease;
        var (id, _) = await first.Start("build");
        var q = await Ask(first, driver, id, deadline);
        await first.Until(m => m.Message.Kind == Role);
        await Park(first, id);
        await using var again = await first.Restart(driver);
        await again.Until(m => m.Message.Kind == Role);
        var work = again.Record().Where(m => m.Message.Kind == Role).ToList();
        Assert.Equal(2, work.Select(m => m.From).Distinct().Count());
        Assert.All(work, m => Assert.Equal((q, deadline), (m.Message.Re, m.Message.Deadline)));
        again.Clock.Now = deadline;
        await Ran(again, id, 2);
        Assert.Equal(["build", $"Answer to {q}\n{Kinds.TimedOut}"], driver.Turns.Select(t => t.Input.Text));
        await using var last = await again.Restart(new Scripted(Rig.Provider), Rig.Machine());
        await last.Until(Rig.Became(id, SessionState.Done));
        Assert.Equal(2, last.Record().Count(m => m.Message.Kind == Role));
    }
}
