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
    public async Task A_question_already_on_the_role_queue_is_taken_after_the_brief_and_an_empty_reply_never_repeats_the_briefs_text()
    {
        var driver = Held("second");
        await using var rig = await Rig.Open(Settings, drivers: driver);
        var request = rig.Call(Role, "reviewer", "check");
        await rig.Until(m => m.Message.Kind == Role);
        var (id, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, id, 1);
        driver.Current.Report(new Report.Text("from the brief"));
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var next = Ran(rig, id, 2);
        Assert.Same(next, await Task.WhenAny(next, request));
        Assert.Equal(["review", "check"], driver.Turns.Select(t => t.Input.Text));
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var answer = (await request).Reply!;
        Assert.Equal((Consumer(rig, id), "work.answer@1", ""), (answer.From, answer.Message.Kind, answer.Message.Body));
        Assert.True(rig.Record().First(Rig.Written(TurnEnded, id)).Seq < (await next).Seq);
    }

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

    static async Task Park(Rig rig, string id)
    {
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Interrupt, id);
        var timer = Assert.Single(rig.Record(), Rig.Written("runtime.park@1", id).Invoke);
        rig.Clock.Now = timer.Message.Due!.Value;
        await rig.Until(Rig.Written(RunClosed, id));
    }

    [Theory]
    [InlineData("limited")]
    [InlineData("overflow")]
    [InlineData("providerFailed")]
    [InlineData("interrupted")]
    public async Task Every_turn_end_that_leaves_the_run_idle_starts_parking(string reason)
    {
        var driver = Held();
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build");
        await Ran(rig, id, 1);
        if (reason == "interrupted") await rig.Call(Interrupt, id);
        else driver.Current.Report(new Report.TurnEnded(reason));
        await Park(rig, id);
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
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var (other, _) = await rig.Start("short", new("short"));
        await rig.Until(Rig.Became(other, SessionState.Queued));
        var since = rig.Clock.Now;
        await Park(rig, id);
        Assert.Equal(since + policy.Park, rig.Clock.Now);
        await rig.Until(Rig.Became(other, SessionState.Done));
        Assert.True(driver.Disposed.Task.IsCompleted);
        if (reset)
        {
            await rig.Window.SendAsync(new Message("work.reset@1", id) { About = Consumer(rig, id), Due = rig.Clock.Now + Rig.Ending, Body = "ready" });
            await rig.Advance(Rig.Ending);
        }
        else await rig.Call(Say, id, "ready");
        await Ran(rig, id, 2);
        Assert.Equal("mark", driver.Starts.Last().Mark);
        Assert.Equal("ready", driver.Turns.Last().Input.Text);
        Assert.Single(rig.Record(), Rig.Written(Opened, id).Invoke);
    }

    [Fact]
    public async Task A_second_turn_inside_the_park_window_outlives_the_first_turns_timer()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        var policy = new Policy(1, Rig.Ending) { Park = Rig.Ending * 2 };
        await using var rig = await Rig.Open(policy, driver);
        var (id, _) = await rig.Start("build");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Interrupt, id);
        var due = rig.Record().Single(Rig.Written(RuntimeService.Park, id)).Message.Due!.Value;
        rig.Clock.Now += policy.Park / 2;
        var say = await rig.Call(Say, id, "again");
        await rig.Until(m => m.Seq > say.Seq && Rig.Became(id, SessionState.WaitingOnPerson)(m));
        rig.Clock.Now = due;
        await rig.Window.SendAdmittedAsync(new Message(Reset, id) { About = Consumer(rig, id), Body = "ready" });
        await Ran(rig, id, 3);
        Assert.Single(driver.Starts);
    }

    [Fact]
    public async Task Closing_a_deaf_run_keeps_the_askers_consumer_until_the_question_wakes_it()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf);
        await using var rig = await Rig.Open(Settings, drivers: driver);
        var (id, _) = await rig.Start("build");
        var deadline = rig.Clock.Now + FakeClock.Lease;
        var q = await Ask(rig, driver, id, deadline);
        await rig.Call(Say, id, "still working");
        await Ran(rig, id, 2);
        var interrupt = rig.Call(Interrupt, id);
        await driver.Interrupted.WaitAsync(Patience.Token);
        await rig.Advance(Rig.Ending);
        await interrupt;
        await rig.Call(Interrupt, id);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Configuration.ConfigurationService.Release);
        rig.Clock.Now = deadline;
        await Ran(rig, id, 3);
        Assert.Equal($"Answer to {q}\n{Kinds.TimedOut}", driver.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_crash_after_the_work_answer_commits_recovers_it_without_a_second_request()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + FakeClock.Lease);
        await Ran(rig, target, 2);
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Wrote = m =>
        {
            if (m.Message.Kind != WorkAnswer) return;
            _ = rig.DropRuntime();
            committed.TrySetResult();
        };
        second.Current.Report(new Report.Text("reviewed"));
        second.Current.Report(new Report.TurnEnded("yielded"));
        await committed.Task.WaitAsync(Patience.Token);
        var next = new TaskCompletionSource<Stored>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Wrote = m => { if (m.Message.Kind is Role or Answered) next.TrySetResult(m); };
        await using var again = await rig.Restart();
        var completion = await next.Task.WaitAsync(Patience.Token);
        Assert.Equal((Answered, q), (completion.Message.Kind, completion.Message.Re));
        await Ran(again, id, 2);
        Assert.Equal($"Answer to {q}\nreviewed", first.Turns.Last().Input.Text);
        Assert.Single(again.Record(), m => m.Message.Kind == Role);
    }

    [Fact]
    public async Task A_lost_take_is_replaced_by_the_reissued_question_without_a_second_turn_to_continue_it()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + FakeClock.Lease);
        await Ran(rig, target, 2);
        await using var again = await rig.Restart();
        await Ran(again, target, 3);
        Assert.Equal("what changed?", second.Turns.Last().Input.Text);
        second.Current.Report(new Report.Text("reviewed"));
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Ran(again, id, 2);
        Assert.Equal(q, again.Record().Single(Rig.Written(Answered, id)).Message.Re);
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
    public async Task Withdrawing_a_direct_question_in_the_admission_queue_keeps_only_the_other_input()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, new Policy(1, Rig.Ending), first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Park(rig, target);
        var (busy, _) = await rig.Start("busy");
        await Ran(rig, busy, 1);
        var ask = await rig.Window.SendAdmittedAsync(new Message(Direct, target)
        {
            About = Consumer(rig, target), Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = "discard",
        });
        await rig.Until(Rig.Became(target, SessionState.Queued));
        await rig.Call(Say, target, "keep");
        await rig.Window.SendAdmittedAsync(new Message(Kinds.Withdraw, target) { Body = JsonSerializer.Serialize(new { seq = ask.Seq }) });
        await rig.Call(Stop, busy);
        await Ran(rig, target, 2);
        Assert.Equal("keep", second.Turns.Last().Input.Text);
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
        await using var rig = await Rig.Open(Settings, new Policy(1, Rig.Ending), Held(), new Scripted("second", handsBack: false));
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Park(rig, target);
        var (busy, _) = await rig.Start("busy");
        await Ran(rig, busy, 1);
        Task<Sent>? sent = null;
        rig.Store.Taken = t =>
        {
            if (t.Taker == rig.Runtime && t.Request)
                sent = rig.Window.SendAdmittedAsync(new Message(Role, "reviewer") { Request = true, Deadline = rig.Clock.Now + Rig.Ending });
        };
        await rig.Call(Stop, target);
        var request = await sent!.WaitAsync(Patience.Token);
        Assert.Contains(rig.Store.Load().Requests, r => r.Seq == request.Seq && !r.Taken);
    }

    [Fact]
    public async Task Stopping_a_role_reader_during_open_returns_the_request_for_the_next_member()
    {
        await using var rig = await Rig.Open(Settings, drivers: new Scripted("second", handsBack: false));
        var (target, _) = await rig.Start("review", role: "reviewer");
        await rig.Until(Rig.Became(target, SessionState.WaitingOnPerson));
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new Scripted("second", opened: (_, _) => opening.TrySetResult(), launch: launch.Task, handsBack: false);
        await using var again = await rig.Restart(driver);
        var ask = again.Call(Role, "reviewer", "check");
        await opening.Task.WaitAsync(Patience.Token);
        await again.Call(Stop, target);
        Assert.Contains(again.Store.Load().Requests, r => r.Subject == "reviewer" && !r.Taken);
        launch.SetResult();
        var (other, _) = await again.Start("another", role: "reviewer");
        var reply = (await ask).Reply;
        Assert.Equal(Consumer(again, other), reply?.From);
    }

    [Fact]
    public async Task Stopping_while_a_direct_take_waits_for_admission_does_not_leave_the_question_for_resume()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, new Policy(1, Rig.Ending), first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Park(rig, target);
        var (id, _) = await rig.Start("build");
        await Ran(rig, id, 1);
        var ask = rig.Window.CallAsync(new Message(Direct, target)
        {
            About = Consumer(rig, target), Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = "check",
        }).WaitAsync(Patience.Token);
        await rig.Until(Rig.Became(target, SessionState.Queued));
        await rig.Call(Stop, target);
        Assert.Equal(Kinds.Interrupted, (await ask).Word);
        await rig.Call(Stop, id);
        var resume = await rig.Call(Resume, target);
        var next = (await rig.Until(m => m.Seq > resume.Seq && (Rig.Written(TurnStarted, target)(m)
            || Rig.Became(target, SessionState.WaitingOnPerson)(m))))[^1];
        Assert.Equal(Became, next.Message.Kind);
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
