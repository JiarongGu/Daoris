using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Configuration.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

public sealed class QuestionTests
{
    readonly Scripted builder = Held(), reviewer = Held("second");

    async Task<(string Id, long Question)> Ask(Rig rig, DateTimeOffset deadline, string? session = null)
    {
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        const string text = "what changed?";
        var body = session is null ? JsonSerializer.Serialize(new { text, role = "reviewer", deadline }) : JsonSerializer.Serialize(new { text, session, deadline });
        builder.Current.Report(new Report.ActProposed(new(1, 1, "q"), ActClass.Door, "ask", body));
        var outcome = Rig.Body((await rig.Until(Rig.Written(ActOutcome, id)))[^1]);
        Assert.Equal("done", outcome["end"]!.GetValue<string>());
        await rig.Until(Rig.Written(TurnEnded, id));
        return (id, long.Parse(outcome["result"]!["text"]!.GetValue<string>(), CultureInfo.InvariantCulture));
    }

    static readonly string ResumeApproval = Settings.Replace("\"doors\": {", """ "doors": { "resume": { "kind": "kernel.take.resume", "is": "own" },""")
        .Replace("\"defaults\": {", """ "defaults": { "doors": { "resume": "ask" },""");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_direct_question_survives_loss_during_give_back_at_a_limit(bool restart)
    {
        var policy = new Policy(2, Rig.Ending) { Park = TimeSpan.FromHours(2) };
        if (!restart) policy = policy with { Backoff = FakeClock.Lease - Rig.Ending };
        await using var rig = await Rig.Open(restart ? ResumeApproval : Settings, policy, builder, reviewer);
        var (_, question, target) = await Reviewing(rig, Direct);
        Limit(reviewer, rig.Clock.Now + policy.Park);
        await Decision(rig, target, Waiting);
        rig.Store.FailOnce(c => c.GivenBack.Count != 0, new Rig.Recorded.Busy());
        var later = await rig.Window.SendAdmittedAsync(new Message(Direct, target)
            { About = Consumer(rig, target), Request = true, Key = "later", Deadline = rig.Clock.Now + policy.Park, Body = "later" });
        await rig.Clock.UntilWaiting(rig.Clock.Now + policy.Backoff, Patience.Token);
        await using var again = restart ? await rig.Restart(quit: true) : null;
        if (again is null)
        {
            await rig.PastLease(target, Rig.DirectLease);
            rig.Service.LifeOf(target)!.Cancel();
        }
        else
        {
            var retry = await ResumeAfterWithdrawal(again, target);
            await again.Answer(await again.Asked(retry).WaitAsync(TimeSpan.FromSeconds(10)), "once");
        }
        var live = again ?? rig;
        await live.Until(m => Rig.Written(Opened, target)(m) && Rig.Body(m)["attempt"]!.GetValue<int>() == 2);
        await live.Service.AttemptAsync(target).WaitAsync(Patience.Token);
        Assert.Equal(question, live.Service.LifeOf(target)!.Work?.Message.Message.Re);
        Assert.Contains(live.Store.Load().Requests, r => r.Seq == later.Seq && !r.Taken);
    }

    static async Task<long> ResumeAfterWithdrawal(Rig rig, string target)
    {
        var approval = await rig.Asked();
        var life = rig.Service.LifeOf(target)!;
        await rig.WithdrawStop(target);
        await approval.Closed.WaitAsync(Patience.Token);
        var retry = await rig.Asked(approval.Message.Seq).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Same(life, rig.Service.LifeOf(target));
        Assert.Null(life.Reading);
        await rig.Answer(retry, "once");
        return retry.Message.Seq;
    }

    static async Task<(Message Ask, long Seq)> BeforeEntry(Rig rig, string id, string? subject = null)
    {
        rig.Store.FailOnce(Entered, new Rig.Recorded.Busy());
        var ask = new Message(Direct, subject ?? id) { About = Consumer(rig, id), Request = true, Key = "review",
            Deadline = rig.Clock.Now + Rig.Ending, Body = "check" };
        var sent = await rig.Window.SendAdmittedAsync(ask);
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        return (ask, sent.Seq);
    }

    [Fact]
    public async Task Quit_before_a_direct_question_entry_resumes_the_keyed_take_on_restart()
    {
        await using var rig = await Rig.Open(Settings, drivers: reviewer);
        var id = await Reviewer(rig, subscribe: false);
        var (ask, seq) = await BeforeEntry(rig, id, "unrelated");
        rig.Store.FailOnce(Opened, new Rig.Recorded.Busy());
        await using var middle = await rig.Restart(quit: true);
        await middle.Clock.UntilWaiting(middle.Clock.Now + middle.Backoff, Patience.Token).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotEqual(ask.About, Assert.Single(middle.Store.Load().Takes, t => t.Seq == seq).Taker);
        await using var again = await middle.Restart(quit: true);
        await again.Ran(id, 2).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("check", reviewer.Turns.Last().Input.Text);
        Checked();
        var answer = await again.Window.CallAsync(ask).WaitAsync(Patience.Token);
        Assert.Equal((seq, "checked"), (answer.Seq, answer.Reply?.Message.Body));
    }

    [Fact]
    public async Task A_stop_during_direct_approval_still_retires_the_take_on_the_next_restart()
    {
        await using var rig = await Rig.Open(ResumeApproval, drivers: reviewer);
        var id = await Reviewer(rig, subscribe: false);
        var work = await rig.Window.SendAdmittedAsync(new Message(Direct, id) { Request = true, Key = "old",
            About = Consumer(rig, id), Deadline = rig.Clock.Now + Rig.DirectLease, Body = "old" });
        await rig.Ran(id, 2);
        await using var middle = await rig.Restart(quit: true);
        var approval = await middle.Asked();
        Assert.Equal(CarriedOut, (await middle.Call(Stop, id)).Reply?.Message.Kind);
        await approval.Closed.WaitAsync(Patience.Token);
        var before = middle.Store.Load().LastSeq;
        await using var again = await middle.Restart(machine: Settings, quit: true);
        Assert.Equal(CarriedOut, (await again.Call(Resume, id)).Reply?.Message.Kind);
        Assert.DoesNotContain(again.Record(), m => m.Seq > before && m.Message.Kind == Kinds.TakeResume &&
            Rig.Body(m)["seq"]!.GetValue<long>() == work.Seq);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Unentered_direct_takes_follow_their_take_order_across_stop_and_resume(bool stop, bool resumed)
    {
        await using var rig = await Rig.Open(stop ? ResumeApproval : Settings, drivers: reviewer);
        var id = await Reviewer(rig, subscribe: false);
        var (ask, firstSeq) = await BeforeEntry(rig, id);
        var agent = rig.Service.LifeOf(id)!.Agent!;
        await rig.Window.SendAdmittedAsync(ask with { Body = "second", Key = "second" });
        if (resumed)
        {
            await rig.RuntimeHandle.SendAdmittedAsync(new SessionFact.Became(id, SessionState.Stopped).ToMessage());
            await rig.RuntimeHandle.SendAdmittedAsync(new SessionFact.Became(id, SessionState.WaitingOnPerson).ToMessage());
        }
        var deferred = await agent.ReadAsync().WaitAsync(Patience.Token);
        await rig.Window.SendAdmittedAsync(ask with { Body = "third", Key = "third" });
        await agent.ReadAsync().WaitAsync(Patience.Token);
        await agent.GiveBack(deferred!.Receipt, rig.Clock.Now);
        await agent.ReadAsync().WaitAsync(Patience.Token);
        await using var again = await rig.Restart(quit: true);
        if (stop)
        {
            var first = await again.Asked();
            await again.Answer(first, "once");
            var second = await again.Asked(first.Message.Seq).WaitAsync(Patience.Token);
            Assert.Equal(CarriedOut, (await again.Call(Stop, id)).Reply?.Message.Kind);
            await second.Closed.WaitAsync(Patience.Token);
            Assert.DoesNotContain(again.Record(), m => Rig.Written(Entered, id)(m) && Rig.Body(m)["work"] is not null);
            return;
        }
        await again.Ran(id, 2).WaitAsync(TimeSpan.FromSeconds(10));
        var old = again.Store.Load().Takes.Where(t => t.Taker == agent.Consumer);
        Assert.Equal(resumed ? [firstSeq] : Array.Empty<long>(), old.Select(t => t.Seq));
        string[] expected = resumed ? ["third", "second"] : ["check", "third", "second"];
        for (int turn = 3; turn <= expected.Length + 1; turn++)
        {
            Checked();
            await again.Ran(id, turn);
        }
        Assert.Equal(expected, reviewer.Turns.Skip(1).Select(t => t.Input.Text));
    }

    [Fact]
    public async Task A_stop_already_in_the_inbox_precedes_a_successfully_resumed_direct_read()
    {
        await using var rig = await Rig.Open(Settings, drivers: reviewer);
        var id = await Reviewer(rig, subscribe: false);
        var (_, seq) = await BeforeEntry(rig, id);
        using var release = new ManualResetEventSlim();
        await using var again = await rig.Restart(quit: true, attached: _ => release.Wait(Patience.Token));
        var stop = again.Call(Stop, id);
        try { await again.Call(Context, id); }
        finally { release.Set(); }
        Assert.Equal(CarriedOut, (await stop.WaitAsync(TimeSpan.FromSeconds(10))).Reply?.Message.Kind);
        Assert.True(again.Store.Commits.Count(c => c.Taken.Any(t => t.Seq == seq)) > 1);
        Assert.DoesNotContain(again.Record(), m => Rig.Written(Entered, id)(m) && Rig.Body(m)["work"] is not null);
    }

    [Fact]
    public async Task A_replacement_life_retries_the_direct_resume_still_waiting_for_approval()
    {
        await using var rig = await Rig.Open(ResumeApproval, drivers: reviewer);
        var id = await Reviewer(rig, subscribe: false);
        await BeforeEntry(rig, id);
        await using var again = await rig.Restart(quit: true);
        var first = await again.Asked();
        again.Service.LifeOf(id)!.Cancel();
        await first.Closed.WaitAsync(Patience.Token);
        var retry = await again.Asked(first.Message.Seq).WaitAsync(TimeSpan.FromSeconds(10));
        await again.Answer(retry, "once");
        await again.Ran(id, 2);
        Assert.Equal(Entry.Question, reviewer.Turns.Last().Input.Kind);
    }

    [Fact]
    public async Task A_move_to_the_next_agent_keeps_the_started_question()
    {
        var settings = Accounts.Replace("\"provider\": \"second\"", """
            "provider":"second","next":[{"provider":"third","model":"asked"}]
            """);
        var third = Held("third");
        await using var rig = await Rig.Open(settings, null, builder, reviewer, third);
        var (id, q, target) = await Reviewing(rig);
        var consumer = Consumer(rig, target);
        Limit(reviewer, rig.Clock.Now.AddHours(1));
        Assert.Equal("agent", Rig.Body(await Decision(rig, target, Moved))["why"]!.ToString());
        await rig.Ran(target, 3);
        Assert.Equal(consumer, Consumer(rig, target));
        Assert.Equal(Value.Of("third"), rig.Store.Load().Consumers.Single(c => c.Id == consumer).Attrs["provider"]);
        Assert.Contains(Assert.Single(third.Starts).Window, e => e.Kind == Entry.Question);
        await rig.PastLease(target, Rig.QueueLease);
        third.Current.Text("checked");
        third.Current.End("yielded");
        await AnsweredOnce(rig, id, q);
    }

    async Task<string> Reviewer(Rig rig, bool subscribe = true)
    {
        var (id, _) = subscribe ? await rig.Start("review", role: "reviewer") : await rig.Start("review", new("second"));
        await rig.Ran(id, 1);
        reviewer.Current.End("yielded");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        return id;
    }

    [Fact]
    public async Task Losing_the_reader_at_commit_keeps_direct_work_until_its_answer()
    {
        await using var rig = await Rig.Open(Settings, drivers: reviewer);
        var id = await Reviewer(rig);
        var consumer = Consumer(rig, id);
        var old = rig.Service.LifeOf(id)!;
        rig.Store.Taken = t =>
        {
            if (t.Taker != consumer || !t.Request) return;
            rig.Store.Taken = null;
            old.Cancel();
        };
        var work = rig.Window.CallAsync(new Message(Direct, id)
            { Request = true, About = consumer, Deadline = rig.Clock.Now.AddHours(1), Body = "review" });
        await rig.Until(m => Rig.Written(Opened, id)(m) && Rig.Body(m)["attempt"]!.GetValue<int>() == 2);
        await rig.PastLease(id, Rig.DirectLease);
        var ran = rig.Ran(id, 2);
        Assert.Same(ran, await Task.WhenAny(ran, work).WaitAsync(Patience.Token));
        Assert.Equal("review", reviewer.Turns.Last().Input.Text);
        Checked();
        Assert.Equal("checked", (await work.WaitAsync(Patience.Token)).Reply?.Message.Body);
    }

    async Task<(string Id, long Question, string Target)> Reviewing(Rig rig, string kind = Role)
    {
        var target = await Reviewer(rig);
        var (id, q) = await Ask(rig, rig.Clock.Now + Rig.Ending, kind == Direct ? target : null);
        await rig.Ran(target, 2);
        return (id, q, target);
    }

    async Task AnsweredOnce(Rig rig, string id, long q, string kind = Role, bool alreadyReplied = false)
    {
        await rig.Ran(id, 2);
        Assert.Equal(["build", $"Answer to {q}\nchecked"], builder.Turns.Select(t => t.Input.Text));
        Assert.Single(reviewer.Turns, t => t.Input.Kind == Entry.Question);
        var record = rig.Record();
        Assert.Equal(q, Assert.Single(record, Rig.Written(Answered, id).Invoke).Message.Re);
        var call = Assert.Single(record, m => m.Message.Kind == kind && m.Message.Re == q);
        var answer = Assert.Single(record, m => m.Message.Kind == WorkAnswer);
        Assert.Equal(call.Seq, answer.Message.Re);
        Assert.Equal(alreadyReplied ? call.From : Consumer(rig, id), answer.Message.About);
        var commit = Assert.Single(rig.Store.Commits, c => c.Messages.Contains(call));
        var asked = Assert.Single(commit.Messages, Rig.Written(QuestionSent, id).Invoke);
        Assert.Equal(q, asked.Message.Re);
        Assert.True(asked.Seq < call.Seq);
        Assert.NotNull(call.Message.Key);
    }

    void Checked()
    {
        reviewer.Current.Text("checked");
        reviewer.Current.End("yielded");
    }

    static async Task Withdraw(Rig rig, string id)
    {
        var work = Assert.Single(rig.Record(), m => m.Message.Kind == Role);
        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        var stop = Assert.Single(rig.Store.Commits, c => c.Messages.Any(Rig.Became(id, SessionState.Stopped)));
        Assert.Equal(Kinds.Ended, stop.Closed.GetValueOrDefault(work.Seq)?.Word);
        Assert.Equal(work.From, Assert.Single(stop.Messages, m => m.Message.Kind == Kinds.Withdraw).From);
    }

    [Fact]
    public void The_ask_door_requires_exactly_one_target_and_an_absolute_deadline()
    {
        var door = RunDoor.Of(Session.Ask, new(RuntimeProtocol.Ask, DoorIs.Tool, Cell.Allow));
        var deadline = DateTimeOffset.UnixEpoch;
        const string text = "check?", session = "1";
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline, role = "r", session })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline, role = (string?)null, session })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline = "2030-01-01T12:00:00", session })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text, deadline = "2030-01-01", session })));
    }

    [Fact]
    public async Task A_pending_ask_door_still_matches_its_intent_after_prepare_replaces_the_sender()
    {
        await using var rig = await Rig.Open(Settings, drivers: builder);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        var returned = new TaskCompletionSource<Task<Sent>>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Taken = take =>
        {
            if (take.Taker != rig.Runtime || !take.Request) return;
            rig.Store.Taken = null;
            returned.SetResult(rig.Return(take, Rig.Ending));
        };
        var body = JsonSerializer.Serialize(new { text = "review?", role = "reviewer", deadline = rig.Clock.Now + FakeClock.Lease });
        builder.Current.Report(new Report.ActProposed(new(1, 1, "q"), ActClass.Door, Session.Ask, body));
        Assert.Equal(Verdict.Admitted, (await returned.Task.Unwrap().WaitAsync(Patience.Token)).Verdict);
        var door = Assert.Single(rig.Record(), Rig.Written(RuntimeProtocol.Ask, id).Invoke);
        await using var again = await rig.Restart();
        await again.Until(m => Rig.Written(Opened, id)(m) && Rig.Body(m)["attempt"]!.GetValue<int>() == 2);
        again.Clock.Now += Rig.Ending;
        var outcome = (await again.Until(Rig.Written(ActOutcome, id)))[^1];
        Assert.Equal("done", Rig.Body(outcome)["end"]!.GetValue<string>());
        Assert.Equal(door.Seq, (await again.Until(Rig.Written(QuestionSent, id)))[^1].Message.Re);
    }

    [Fact]
    public async Task A_malformed_ask_is_refused_before_the_outcome_and_the_session_can_continue()
    {
        var driver = Held();
        await using var rig = await Rig.Open(Settings, drivers: driver);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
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
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var (review, _) = await rig.Start("review", role: "reviewer");
        await rig.Ran(review, 1);
        var (id, q) = await Ask(rig, rig.Clock.Now + Rig.Ending, direct ? review : null);
        await rig.Call(Say, id, "keep building");
        await rig.Ran(id, 2);
        reviewer.Current.End("yielded");
        await rig.Ran(review, 2);
        var work = rig.Record().Single(m => m.Message.Kind == (direct ? Direct : Role));
        Assert.Equal((Consumer(rig, id), q), (work.From, work.Message.Re));
        Assert.Equal("what changed?", reviewer.Turns.Last().Input.Text);
        await rig.PastLease(review, direct ? Rig.DirectLease : Rig.QueueLease);
        reviewer.Current.Text("draft");
        reviewer.Current.Text("a new test");
        reviewer.Current.Thought("private");
        reviewer.Current.End("yielded");
        var answer = (await rig.Until(Rig.Written(Answered, id)))[^1];
        Assert.Equal(q, answer.Message.Re);
        builder.Current.End("yielded");
        await rig.Ran(id, 3);
        Assert.Equal(["build", "keep building", $"Answer to {q}\na new test"], builder.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task A_say_wins_the_idle_read_and_work_about_that_session_times_out_while_it_is_busy()
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var target = await Reviewer(rig);
        await rig.Call(Say, target, "other work");
        await rig.Ran(target, 2);
        var ready = rig.Record().Single(Rig.Written(WorkReady, target)).Message;
        Assert.Equal((Consumer(rig, target), Attrs.None), (ready.About, ready.Attrs));
        var deadline = rig.Clock.Now + Rig.Ending;
        var (id, q) = await Ask(rig, deadline, target);
        await rig.Advance(Rig.Ending);
        await rig.Ran(id, 2);
        var work = rig.Record().Single(m => m.Message.Kind == Direct);
        Assert.Equal((Consumer(rig, target), deadline, q), (work.Message.About, work.Message.Deadline, work.Message.Re));
        Assert.Equal($"Answer to {q}\n{Kinds.TimedOut}", builder.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task The_gate_can_deny_the_work_even_when_the_door_is_allowed()
    {
        const string kind = "work.inspect@1";
        var settings = Settings.Replace(Role, kind).Replace("\"defaults\": {", "\"defaults\": { \"doors\": { \"review\": false },");
        await using var rig = await Rig.Open(settings, drivers: builder);
        var (id, q) = await Ask(rig, rig.Clock.Now + FakeClock.Lease);
        await rig.Ran(id, 2);
        var record = rig.Record();
        Assert.Equal(q, record.Single(Rig.Written(Answered, id)).Message.Re);
        Assert.Contains(Kinds.Refused, builder.Turns.Last().Input.Text);
        Assert.Equal(Consumer(rig, id), record.Single(m => m.Message.Kind == kind).From);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_refused_resend_settles_once_and_stop_withdraws_the_original(bool rehome, bool reopenIdle)
    {
        var store = new Rig.Recorded { Deny = rehome ? Kinds.RequestRehome : null };
        await using var rig = await Rig.Open(store, Settings, null, [builder]);
        var (id, q) = await Ask(rig, rig.Clock.Now + FakeClock.Lease);
        await rig.Until(m => m.Message.Kind == Role);
        var machine = rehome ? Settings : Settings.Replace("\"defaults\": {", "\"defaults\": { \"doors\": { \"review\": false },");
        await using var again = await rig.Restart(machine: machine);
        var ran = await again.Ran(id, 2);
        var work = Assert.Single(again.Record(), m => m.Message.Kind == Role);
        Assert.Equal(q, work.Message.Re);
        Assert.NotEqual(Consumer(again, id), work.From);
        Assert.Contains(Kinds.Refused, builder.Turns.Last().Input.Text);
        if (reopenIdle)
        {
            builder.Current.End("yielded");
            await again.Until(m => m.Seq > ran.Seq && Rig.Became(id, SessionState.WaitingOnPerson)(m));
        }
        await using var idle = reopenIdle ? await again.Restart() : null;

        await Withdraw(idle ?? again, id);
    }

    [Theory]
    [InlineData(Direct)]
    [InlineData(Role)]
    public async Task Stopping_a_started_question_commits_its_interruption_with_the_turn_end(string kind)
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var target = await Reviewer(rig);
        await Park(rig, target);
        var (id, q) = await Ask(rig, rig.Clock.Now + FakeClock.Lease, kind == Direct ? target : null);
        await rig.Ran(target, 2);
        Assert.Equal("what changed?", reviewer.Turns.Last().Input.Text);
        await rig.Call(Stop, target);
        var interrupted = Assert.Single(rig.Store.Commits, c => c.Messages.Any(m => m.Message.Kind == WorkInterrupted));
        Assert.Contains(interrupted.Messages, Rig.Written(TurnEnded, target).Invoke);
        await rig.Ran(id, 2);
        Assert.Equal(q, rig.Record().Single(Rig.Written(Answered, id)).Message.Re);
        Assert.Equal($"Answer to {q}\n{Kinds.Interrupted}", builder.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_death_during_a_question_spends_one_retry_and_only_the_next_message_runs_after_backoff()
    {
        var policy = new Policy(2, Rig.Ending, Retries: 1);
        await using var rig = await Rig.Open(Settings, policy, builder, reviewer);
        var (id, q, target) = await Reviewing(rig);
        await rig.Call(Say, target, "next");
        reviewer.Current.Report(new Report.RunEnded("fell"));
        await rig.Ran(id, 2);
        Assert.Equal($"Answer to {q}\n{Kinds.Interrupted}", builder.Turns.Last().Input.Text);
        var due = rig.Clock.Now + policy.Backoff;
        await rig.Advance(policy.Backoff);
        Assert.Equal(due, (await rig.Ran(target, 3)).At);
        Assert.Equal(["review", "what changed?", "next"], reviewer.Turns.Select(t => t.Input.Text));
        reviewer.Current.Report(new Report.RunEnded("again"));
        await rig.Until(Rig.Became(target, SessionState.Failed));
    }

    [Fact]
    public async Task Shutdown_overtaking_a_question_death_leaves_the_question_for_one_continuation()
    {
        await using var rig = await Rig.Open(Settings, new Policy(2, Rig.Ending, Retries: 0), builder, reviewer);
        var (id, q, target) = await Reviewing(rig);
        rig.Store.FailOnce(RunClosed, new Rig.Recorded.Busy());
        reviewer.Current.Report(new Report.RunEnded("death"));
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        await rig.Stop();
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is RunClosed or Closed or WorkInterrupted);
        await using var again = await rig.Restart();
        await again.Ran(target, 3);
        Assert.Equal(Entry.Continue, reviewer.Turns.Last().Input.Kind);
        await again.Until(Rig.Written(Opened, id));
        Checked();
        await AnsweredOnce(again, id, q);
    }

    [Fact]
    public async Task An_answerer_that_cannot_record_its_failure_continues_the_same_take()
    {
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = Closed }, Settings, null, [builder, reviewer]);
        var (id, q, target) = await Reviewing(rig);
        reviewer.Current.Report(new Report.ActDone(new(1, 2, "unknown"), "no such act"));
        var next = (await rig.Until(m => m.Message.Kind is Kinds.ConsumerEnded or WorkInterrupted ||
            Rig.Written(TurnRan, target)(m) && Rig.Body(m)["turn"]!.ToString() == "3"))[^1];
        Assert.Equal(TurnRan, next.Message.Kind);
        await rig.PastLease(target, Rig.QueueLease);
        Checked();
        await AnsweredOnce(rig, id, q);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_limited_question_keeps_its_lease_across_park_and_answers_after_reset(bool restart)
    {
        var policy = new Policy(4, Rig.Ending);
        await using var rig = await Rig.Open(Settings, policy, builder, reviewer);
        var (id, q, target) = await Reviewing(rig);
        Limit(reviewer, rig.Clock.Now + rig.Park + 3 * Rig.QueueLease);
        await rig.Until(m => Rig.Written(TurnEnded, target)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == WorkInterrupted);
        await rig.Window.SendAdmittedAsync(new Message(Direct, target)
        {
            About = Consumer(rig, target), Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = "next question",
        });
        await rig.Advance(rig.Park);
        await rig.Until(Rig.Written(RunClosed, target));
        var due = rig.Record().Single(Rig.Written(Reset, target)).Message.Due!.Value;
        if (restart)
        {
            await rig.Stop();
            var fresh = await rig.Window.SendAdmittedAsync(new Message(Role, "reviewer") { Request = true, Deadline = rig.Clock.Now + Rig.Ending });
            await rig.Window.SendAdmittedAsync(new Message("tick", target));
            await rig.Window.SendAdmittedAsync(new Message("tick", target));
            Assert.DoesNotContain(rig.Store.Load().Takes, t => t.Seq == fresh.Seq);
        }
        else
        {
            // The older offer went back to let the park through. Wait for the next pause.
            rig.Clock.Now += policy.Backoff;
            await rig.Clock.UntilWaiting(due, Patience.Token);
        }
        await rig.PastLease(target, Rig.QueueLease);
        var work = rig.Record().Single(m => m.Message.Kind == Role && m.Message.Re == q);
        Assert.Null(rig.Store.Ending(work.Seq));
        Assert.Contains(rig.Store.Load().Takes, t => t.Seq == work.Seq && t.Started);

        await using var again = restart ? await rig.Restart() : null;
        if (again is not null)
        {
            await again.Until(Rig.Written(Opened, target));
            await again.Until(Rig.Written(Opened, id));
        }
        var active = again ?? rig;
        await active.PastLease(target, Rig.QueueLease);
        active.Clock.Now = due;
        await active.Ran(target, 3);
        Assert.Equal(Entry.Reset, reviewer.Turns.Last().Input.Kind);
        Checked();
        await AnsweredOnce(active, id, q);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_message_before_or_during_the_wait_can_answer_the_question_after_the_limited_run_closes(bool duringWait)
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var (id, q, target) = await Reviewing(rig);
        if (!duringWait) await rig.Call(Say, target, "continue now");
        reviewer.Current.End("limited");
        if (duringWait)
        {
            await rig.Until(Rig.Written(Waiting, target));
            await rig.Call(Say, target, "continue now");
        }
        var ran = await rig.Ran(target, 3);
        var before = rig.Record().Where(m => m.Seq < ran.Seq);
        var closed = Assert.Single(before, Rig.Written(RunClosed, target).Invoke);
        Assert.True(closed.Seq < before.Last(Rig.Written(TurnStarted, target)).Seq);
        Assert.Equal("continue now", reviewer.Turns.Last().Input.Text);
        Checked();
        await AnsweredOnce(rig, id, q);
    }

    [Fact]
    public void An_offer_only_shortens_the_pause_for_the_current_park()
    {
        var now = DateTimeOffset.UnixEpoch;
        var offer = new Do.ReturnOffer(now.AddMinutes(15));
        var s = new Session("s") { State = SessionState.WaitingOnPerson, Run = 1, Turn = 2, Resident = true };
        Assert.Equal(offer.Wake, offer.NextPull(s, null, now));
        Assert.Equal(offer.Wake, offer.NextPull(s, (new(1, 1), now), now));
        Assert.Equal(now.AddMinutes(5), offer.NextPull(s, (new(1, 2), now.AddMinutes(5)), now));
        Assert.Equal(now, offer.NextPull(s, (new(1, 2), now), now));
    }

    [Fact]
    public async Task An_offer_waits_behind_the_person_and_the_old_reset_cannot_start_another_turn()
    {
        await using var rig = await Rig.Open(Settings, drivers: reviewer);
        var (id, _) = await rig.Start("review", role: "reviewer");
        await rig.Ran(id, 1);
        reviewer.Current.End("limited");
        await rig.Until(Rig.Written(TurnEnded, id));
        var timer = Assert.Single(rig.Record(), Rig.Written(Reset, id).Invoke);
        var taken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Taken = t => { if (t.Group == "queue/reviews") taken.TrySetResult(); };
        var offer = rig.Call(Role, "reviewer", "queued");
        await taken.Task.WaitAsync(Patience.Token);
        await rig.Call(Say, id, "now");
        await rig.Ran(id, 2);
        Assert.Equal("now", reviewer.Turns.Last().Input.Text);
        reviewer.Current.End("yielded");
        await rig.Ran(id, 3);
        Assert.Equal("queued", reviewer.Turns.Last().Input.Text);
        Checked();
        Assert.Equal("checked", (await offer).Reply?.Message.Body);
        rig.Clock.Now = timer.Message.Due!.Value;
        await rig.Call(Say, id, "last");
        await rig.Ran(id, 4);
        Assert.Equal("last", reviewer.Turns.Last().Input.Text);
    }

    [Theory]
    [InlineData(false, Direct)]
    [InlineData(true, Role)]
    public async Task The_asker_rejoins_past_take_by_on_either_side_of_the_reply_and_folds_one_answer(bool replied, string kind)
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var (id, q, target) = await Reviewing(rig, kind);
        reviewer.Current.Report(new Report.Partial(2, "progress"));
        await rig.Until(Rig.Written(Streamed, target));
        rig.Clock.Now += Rig.Ending * 2;
        if (replied)
        {
            rig.Store.Wrote = m => { if (m.Message.Kind == WorkAnswer) _ = rig.DropRuntime(); };
            Checked();
            await rig.RuntimeEnded;
            Assert.Contains(rig.Store.Commits, c => c.Messages.Any(Rig.Written(TurnEnded, target)) && c.Messages.Any(m => m.Message.Kind == WorkAnswer));
            Assert.DoesNotContain(rig.Record(), Rig.Written(Answered, id).Invoke);
        }
        await using var again = await rig.Restart();
        if (!replied)
        {
            Assert.Equal(Entry.Continue, Rig.Body(again.Record().Last(Rig.Written(Entered, target)))["entry"]!["kind"]!.GetValue<string>());
            await again.Ran(target, 3);
            Assert.Equal(Entry.Continue, reviewer.Turns.Last().Input.Kind);
            Assert.Contains(reviewer.Starts.Last().Window, e => e is { Kind: Entry.Partial, Text: "progress" });
            await again.Until(Rig.Written(Opened, id)); // The new maker rejoins in the opening unit.
            await again.PastLease(target, kind == Direct ? Rig.DirectLease : Rig.QueueLease);
            Checked();
        }
        else Assert.Equal(Answered, (await again.Until(m => m.Message.Kind == kind || m.Message.Kind == Answered))[^1].Message.Kind);
        await AnsweredOnce(again, id, q, kind, replied);
    }

    [Theory]
    [InlineData(Direct)]
    [InlineData(Role)]
    public async Task Withdrawing_stop_restores_approval_and_continues_the_question_in_the_same_life(string kind)
    {
        await using var rig = await Rig.Open(ResumeApproval, null, builder, reviewer);
        var target = kind == Direct ? await Reviewer(rig, subscribe: false) : (await Reviewing(rig)).Target;
        if (kind == Direct) await BeforeEntry(rig, target);
        await using var again = await rig.Restart(quit: true);
        await ResumeAfterWithdrawal(again, target);
        await again.Ran(target, kind == Direct ? 2 : 3);
        Assert.Equal(kind == Direct ? Entry.Question : Entry.Continue, reviewer.Turns.Last().Input.Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stop_withdraws_a_resume_waiting_for_approval_and_shutdown_preserves_the_take(bool shutdown)
    {
        await using var rig = await Rig.Open(ResumeApproval, null, builder, reviewer);
        var (_, _, target) = await Reviewing(rig);
        if (shutdown)
        {
            Limit(reviewer, rig.Clock.Now.AddHours(1));
            await rig.Until(Rig.Written(Waiting, target));
        }
        await using var again = await rig.Restart();
        var approval = await again.Asked();
        var joins = again.Record().Where(m => m.Message.Kind == Kinds.GroupJoin);
        var window = joins.Single(m => m.From == again.Window.Consumer && m.Message.Subject == "window.asks");
        Assert.True(window.Seq < joins.First(m => m.From == again.Runtime).Seq);
        Assert.Equal(Kinds.TakeResume, Rig.Body(approval.Message)["kind"]!.GetValue<string>());
        if (shutdown)
        {
            await again.Stop();
            Assert.Single(again.Record(), Rig.Written(Opened, target).Invoke);
        }
        else Assert.Equal(CarriedOut, (await again.Call(Stop, target)).Reply?.Message.Kind);
        await approval.Closed.WaitAsync(Patience.Token);
        Assert.Equal(2, reviewer.Turns.Count);
    }

    [Fact]
    public async Task A_refused_resume_drops_the_continuation_and_the_asker_learns_of_expiry_after_one_lease()
    {
        var store = new Rig.Recorded { Deny = Kinds.TakeResume };
        await using var rig = await Rig.Open(store, Settings, null, [builder, reviewer]);
        var (id, q, target) = await Reviewing(rig);
        await using var again = await rig.Restart();
        await again.Until(Rig.Written(Opened, id));
        await again.Until(Rig.Became(target, SessionState.WaitingOnPerson));
        var context = (await again.Call(Context, target)).Reply!;
        Assert.Empty(Rig.Body(context)["waiting"]!.AsArray());
        Assert.DoesNotContain(again.Record(), Rig.Written(Answered, id).Invoke);
        again.Clock.Now += Rig.QueueLease;
        await again.Ran(id, 2);
        Assert.Equal($"Answer to {q}\n{Kinds.Interrupted}", builder.Turns.Last().Input.Text);
        Assert.Single(again.Record(), m => m.Message.Kind == Role);
        Assert.Equal(2, reviewer.Turns.Count);
    }

    [Fact]
    public async Task The_answerer_resumes_its_role_take_beside_another_reader_before_the_asker_rejoins()
    {
        var other = new Scripted("other", handsBack: false);
        await using var rig = await Rig.Open(Settings, null, reviewer, other);
        var target = await Reviewer(rig);
        var work = new Message(Role, "reviewer") { Key = "external", Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = "review it" };
        var original = await rig.Window.SendAdmittedAsync(work).WaitAsync(Patience.Token);
        await rig.Ran(target, 2);
        var (second, _) = await rig.Start("listen", new("other"), role: "reviewer");
        await rig.Until(Rig.Became(second, SessionState.WaitingOnPerson));

        await using var again = await rig.Restart();
        await again.Ran(target, 3);
        Assert.Equal(Entry.Continue, reviewer.Turns.Last().Input.Kind);
        await again.Until(Rig.Written(Opened, second));
        Checked();
        await again.Until(Rig.Written(TurnEnded, target));
        var answer = await again.Window.CallAsync(work).WaitAsync(Patience.Token);
        Assert.Equal((original.Seq, "checked"), (answer.Seq, answer.Reply?.Message.Body));
        Assert.Single(other.Turns);
    }

    [Fact]
    public async Task A_cut_turn_write_leaves_the_question_for_the_next_runtime()
    {
        var driver = new Scripted("second", handsBack: false, probe: true);
        await using var rig = await Rig.Open(Settings, drivers: driver);
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        rig.Processes.Register("probe", (_, _) => Task.FromResult(0));
        var (id, _) = await rig.Start("review", role: "reviewer");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(Rig.Written(TurnStarted, id))) return;
            _ = rig.DropRuntime();
            throw new IOException("turn cut");
        };
        var answer = rig.Call(Role, "reviewer", "check");
        await rig.RuntimeEnded;
        await rig.Window.SendAdmittedAsync(new Message("tick", id)).WaitAsync(Patience.Token);
        var previous = Consumer(rig, id);
        Assert.DoesNotContain(rig.Store.Load().Takes, t => t.Taker == previous && t.Request);
        await rig.RestartRuntime();
        Assert.Equal(WorkAnswer, (await answer).Reply?.Message.Kind);
        Assert.Equal(["review", "check"], driver.Turns.Select(t => t.Input.Text));
        Assert.Single(rig.Store.Commits, c => c.Started.Count == 1 && c.Messages.Any(Rig.Written(TurnStarted, id)));
        Assert.Single(rig.Record(), m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["kind"]!.GetValue<string>() == Entry.Question);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_restricted_session_can_stop_with_an_open_role_question(bool askForWithdrawal)
    {
        var settings = Settings.Replace("\"defaults\": {", """ "defaults": { "harness": "restricted",""");
        if (askForWithdrawal)
            settings = settings.Replace("\"doors\": {", """ "doors": { "withdraw": { "kind": "kernel.withdraw", "is": "own" },""")
                .Replace("\"defaults\": {", """ "defaults": { "doors": { "withdraw": "ask" },""");
        await using var rig = await Rig.Open(settings, drivers: builder);
        var (id, _) = await Ask(rig, rig.Clock.Now + FakeClock.Lease);
        await rig.Until(m => m.Message.Kind == Role);
        await Withdraw(rig, id);
    }

    [Theory]
    [InlineData(SessionState.Stopped)]
    [InlineData(SessionState.Done)]
    [InlineData(SessionState.Failed)]
    public async Task A_refused_withdrawal_still_commits_the_askers_terminal_step(SessionState end)
    {
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = Kinds.Withdraw }, Settings, null, [builder]);
        var (id, _) = await Ask(rig, rig.Clock.Now + FakeClock.Lease);
        await rig.Until(m => m.Message.Kind == Role);
        if (end == SessionState.Stopped) Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        else if (end == SessionState.Failed) builder.Current.Report(new Report.RunEnded(Scripted.Fell));
        else
        {
            await rig.Call(Say, id, "finish");
            await rig.Ran(id, 2);
            builder.Current.Report(new Report.ActProposed(new(1, 2, "finish"), ActClass.Door, Session.HandBack, "built"));
        }
        await builder.Disposed.Task.WaitAsync(Patience.Token);
        await rig.Until(Rig.Became(id, end));
        var terminal = Assert.Single(rig.Store.Commits, c => c.Messages.Any(Rig.Became(id, end)));
        Assert.DoesNotContain(terminal.Messages, m => m.Message.Kind == Kinds.Withdraw);
        if (end != SessionState.Stopped) Assert.Single(terminal.Messages, Rig.Written(Closed, id).Invoke);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stopping_the_asker_interrupts_the_turn_and_resume_observes_that_ending(bool exits)
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var (id, q, target) = await Reviewing(rig);
        if (exits) reviewer.Interrupting = () => reviewer.Current.Report(new Report.RunEnded("withdrawn"));
        await Withdraw(rig, id);
        await rig.Call(Resume, id);
        await reviewer.Interrupted.WaitAsync(Patience.Token);
        var prior = (await rig.Until(m => Rig.Written(TurnEnded, target)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2))[^1];
        Assert.Equal("interrupted", Rig.Body(prior)["reason"]!.GetValue<string>());
        if (exits) Assert.Equal("runtime", Rig.Body((await rig.Until(Rig.Written(RunClosed, target)))[^1])["cause"]!.ToString());
        var successor = Consumer(rig, id);
        await rig.Until(m => Rig.Written(Answered, id)(m) || m.Message.Kind == Role && m.From == successor);
        Assert.Equal(q, Assert.Single(rig.Record(), m => m.Message.Kind == Role).Message.Re);
        await rig.Ran(id, 2);
        Assert.Equal($"Answer to {q}\n{Kinds.Interrupted}", builder.Turns.Last().Input.Text);
    }

    async Task<(string Target, string Busy)> ParkAndFill(Rig rig)
    {
        var target = await Reviewer(rig);
        await Park(rig, target);
        var (busy, _) = await rig.Start("busy", new(Rig.Provider), role: "reviewer");
        await rig.Ran(busy, 1);
        return (target, busy);
    }

    [Fact]
    public async Task Stop_retries_when_withdrawal_wins_the_queued_question_reply()
    {
        await using var rig = await Rig.Open(Settings, new Policy(1, Rig.Ending), builder, reviewer);
        var (target, _) = await ParkAndFill(rig);
        var consumer = Consumer(rig, target);
        using var withdraw = new CancellationTokenSource();
        var ask = rig.Window.CallAsync(new Message(Direct, target)
        {
            About = consumer, Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = "discard",
        }, cancel: withdraw.Token);
        await rig.Until(Rig.Became(target, SessionState.Queued));
        // Delay the withdrawal signal until the stop's reply loses the write.
        var receipt = Assert.Single(rig.Store.Load().Takes, t => t.Taker == consumer && t.Request).Receipt;
        rig.Store.Writing = changes =>
        {
            changes.Fired.Remove(receipt);
            if (changes.Untaken.Any(t => t.Receipt == receipt)) changes.Fired.Add(receipt);
        };
        withdraw.Cancel();
        await ask.WaitAsync(Patience.Token);
        Assert.Equal(CarriedOut, (await rig.Call(Stop, target)).Reply?.Message.Kind);
        var late = Assert.Single(rig.Record(), Rig.Written(WorkInterrupted, target).Invoke);
        Assert.Contains(rig.Store.Commits, c => c.Decisions.Any(d => d.Seq == late.Seq && d.Outcome == "late"));
        Assert.Single(rig.Record(), Rig.Became(target, SessionState.Stopped).Invoke);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_parked_reader_without_a_place_returns_the_request_for_another_member_or_timeout(bool available)
    {
        var policy = new Policy(1, Rig.Ending);
        await using var rig = await Rig.Open(Settings, policy, builder, reviewer);
        var (target, busy) = await ParkAndFill(rig);
        var request = rig.Window.CallAsync(new Message(Role, "reviewer")
        {
            Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = "check",
        }).WaitAsync(Patience.Token);
        await rig.Clock.UntilWaiting(rig.Clock.Now + policy.Backoff, Patience.Token);
        if (available)
        {
            builder.Current.End("yielded");
            await rig.Ran(busy, 2);
            builder.Current.End("yielded");
            Assert.Equal(Consumer(rig, busy), (await request).Reply?.From);
        }
        else
        {
            rig.Clock.Now += Rig.Ending;
            Assert.Equal(Kinds.TimedOut, (await request).Word);
        }
        Assert.DoesNotContain(rig.Record(), Rig.Became(target, SessionState.Queued).Invoke);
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
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var target = await Reviewer(rig, subscribe: false);
        await using var again = await rig.Restart();
        var (id, q) = await Ask(again, again.Clock.Now + FakeClock.Lease, target);
        await again.Ran(target, 2);
        await Park(again, id);
        Checked();
        await AnsweredOnce(again, id, q, Direct);
        var work = again.Record().Single(m => m.Message.Kind == Direct);
        Assert.Equal((Consumer(again, target), q), (work.Message.About, work.Message.Re));
        Assert.Equal(["review", "what changed?"], reviewer.Turns.Select(t => t.Input.Text));
        Assert.Equal(2, builder.Starts.Count);
    }

    [Fact]
    public async Task An_untaken_role_question_keeps_its_deadline_and_wakes_the_restarted_asker_once()
    {
        await using var first = await Rig.Open(Settings, drivers: builder);
        var deadline = first.Clock.Now + FakeClock.Lease;
        var (id, q) = await Ask(first, deadline);
        await first.Until(m => m.Message.Kind == Role);
        await Park(first, id);
        await using var again = await first.Restart(builder);
        await again.Until(Rig.Written(Opened, id));
        var work = Assert.Single(again.Record(), m => m.Message.Kind == Role);
        Assert.Equal((q, deadline), (work.Message.Re, work.Message.Deadline));
        again.Clock.Now = deadline;
        await again.Ran(id, 2);
        Assert.Equal(["build", $"Answer to {q}\n{Kinds.TimedOut}"], builder.Turns.Select(t => t.Input.Text));
        await using var last = await again.Restart(new Scripted(Rig.Provider), Rig.Machine());
        await last.Until(Rig.Became(id, SessionState.Done));
        Assert.Single(last.Record(), m => m.Message.Kind == Role);
        Assert.Single(last.Record(), Rig.Written(ConfigurationService.Explain, id).Invoke);
    }
}
