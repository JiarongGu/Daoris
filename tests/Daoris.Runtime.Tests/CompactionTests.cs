using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Kernel;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class CompactionTests
{
    static readonly Policy Budget = new(1, Rig.Ending) { Reserve = 32_000 - 500 };
    static Scripted Held(bool plain = false) => new(Rig.Provider, new TaskCompletionSource().Task, resumes: true, plain: plain);

    static async Task<List<Stored>> Next(Rig rig, string id, long after = 0) =>
        await rig.Until(m => m.Seq > after && (Rig.Written(TurnRan, id)(m) || Rig.Written(Closed, id)(m)));

    static async Task<string> Begin(Rig rig)
    {
        var (id, _) = await rig.Start("build", new Cast(Rig.Provider, "asked"));
        var first = (await Next(rig, id))[^1];
        Assert.True(first.Message.Kind == TurnRan, first.Message.Body);
        return id;
    }

    static async Task<List<Stored>> Queue(Rig rig, string id, Scripted driver, string input)
    {
        var say = await rig.Call(Say, id, input);
        driver.Current.Report(new Report.TurnEnded("yielded"));
        return await Next(rig, id, say.Reply!.Seq);
    }

    static async Task<JsonNode> View(Rig rig, string id) => Rig.Body((await rig.Call(Context, id)).Reply!);

    static readonly WindowBudget WindowLimit = new(500, Seeding.Native, 80, 1, Budget.Head, new(Rig.Provider));
    static readonly Report.Ran Ran = new(Rig.Provider, null, "asked", null);

    static Session Fold(Session session, params SessionFact[] facts) =>
        facts.Aggregate(session, (s, f) => Session.Fold(s, f));

    static Session WithOldResult(string result, int thoughtTokens = 0)
    {
        var act = new ActId(1, 1, "a");
        return Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build")),
            new SessionFact.TurnStarted("s", 1, 1, 1),
            new SessionFact.ActIntended("s", act, ActClass.Other, null, "read", Catch.Seen),
            new SessionFact.ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, result)),
            new SessionFact.Entered("s", new(3, Entry.Thought, "idea", Tokens: thoughtTokens)),
            new SessionFact.TurnEnded("s", 1, 1, Ran, "yielded"),
            new SessionFact.Entered("s", new(4, Entry.Message, "next")),
            new SessionFact.TurnStarted("s", 1, 2, 4));
    }

    [Theory]
    [InlineData(Seeding.Plain, "道衍道衍道", true)]
    [InlineData(Seeding.Plain, "12345678901", false)]
    [InlineData(Seeding.Native, "12345678901", true)]
    public void A_head_and_its_reference_must_save_tokens_in_the_seed(Seeding seeding, string tail, bool shorter)
    {
        var budget = WindowLimit with { Seeding = seeding, Head = 2 };
        var session = Session.Fold(WithOldResult("ab" + tail), new SessionFact.Filled("s", 1, new(450, 32_000)));
        var end = Machine.On(session, null, new Input.FromRun(1, new SessionFact.TurnEnded("s", 1, 2, Ran, "yielded")), budget: budget);
        Assert.Equal(shorter, end.Written.OfType<SessionFact.Trimmed>().Any(t => t.Step == "heads"));
    }

    [Fact]
    public void A_small_offer_cannot_hide_pressure_from_a_larger_missed_message()
    {
        var session = Fold(WithOldResult(new string('r', 1200)),
            new SessionFact.Entered("s", new(5, Entry.Message, "small"), 2),
            new SessionFact.Entered("s", new(6, Entry.Message, new string('m', 900)), 2),
            new SessionFact.Deferred("s", 6));
        var end = Machine.On(session, null, new Input.FromRun(1, new SessionFact.TurnEnded("s", 1, 2, Ran, "yielded")), budget: WindowLimit);
        Assert.Equal(225, Assert.Single(end.Written.OfType<SessionFact.Trimmed>()).Why.Next);
        Assert.Equal([5, 6], Fold(session, [.. end.Written]).Waiting);
    }

    [Fact]
    public void A_close_returns_an_offer_that_needs_both_heads_and_thoughts_to_fit()
    {
        var offer = new Entry(5, Entry.Message, new string('m', 800));
        var session = Session.Fold(WithOldResult(new string('r', 600), 250), new SessionFact.Entered("s", offer, 2));
        var end = Machine.On(session, null, new Input.FromRun(1, new SessionFact.TurnEnded("s", 1, 2, Ran, "yielded")), budget: WindowLimit);

        var trims = end.Written.OfType<SessionFact.Trimmed>();
        Assert.Equal(["heads", "thoughts"], trims.Select(t => t.Step));
        Assert.Equal([0L, 200L], trims.Select(t => t.Why.Next));
        var closed = Fold(session, [.. end.Written]);
        Assert.Equal(offer.N, Assert.Single(closed.Waiting));
        Assert.True(closed.Assemble().Fill + 200 <= WindowLimit.Limit);
        Assert.Null(Assert.Single(end.Then.OfType<Do.Open>()).Summary);
    }

    [Theory]
    [InlineData("heads")]
    [InlineData("thoughts")]
    [InlineData("summary")]
    public void Compaction_stops_at_the_gap_left_by_a_door_that_missed_its_run(string step)
    {
        var act = new ActId(1, 1, "late");
        var result = step == "heads" ? new string('x', 600) : "late result";
        var session = Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build")),
            new SessionFact.TurnStarted("s", 1, 1, 1),
            new SessionFact.ActIntended("s", act, ActClass.Door, "inspect", "read", Catch.Decided),
            new SessionFact.TurnEnded("s", 1, 1, Ran, "cut"),
            new SessionFact.RunClosed("s", 1, "lost"),
            new SessionFact.RunOpened("s", 2, new(Rig.Provider), null, Opening.Cold, Seeding.Native, [new(1, 1)], 500, 2),
            new SessionFact.Entered("s", new(2, Entry.Continue, "continue")),
            new SessionFact.TurnStarted("s", 2, 2, 2),
            new SessionFact.ActEnded("s", act, ActEnd.Done, new(3, Entry.ActResult, result)),
            new SessionFact.Entered("s", new(4, step == "thoughts" ? Entry.Thought : Entry.Said, "later")),
            new SessionFact.TurnEnded("s", 2, 2, Ran, "yielded"),
            new SessionFact.Entered("s", new(5, Entry.Message, "more")),
            new SessionFact.TurnStarted("s", 2, 3, 5),
            new SessionFact.Filled("s", 2, new(450, 32_000)));

        var end = Machine.On(session, null, new Input.FromRun(2, new SessionFact.TurnEnded("s", 2, 3, Ran, "yielded")), budget: WindowLimit);

        Assert.Empty(end.Written.OfType<SessionFact.Trimmed>());
        var summary = Assert.Single(end.Then.OfType<Do.Open>());
        Assert.Equal(new EntrySpan(2, 2), Assert.Single(summary.Source));
    }

    [Fact]
    public async Task A_protected_window_refuses_input_that_would_overflow_the_live_fill()
    {
        var driver = Held();
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Fill(490, 32_000));
        var next = (await Queue(rig, id, driver, new string('m', 120)))[^1];

        Assert.Equal(Closed, next.Message.Kind);
        Assert.Contains("limit", Rig.Body(next)["failed"]!.GetValue<string>());
        Assert.Single(driver.Turns);
    }

    [Fact]
    public async Task An_old_result_pays_for_the_next_turn_without_losing_the_call_or_the_thought_and_only_the_new_mark_resumes()
    {
        var driver = Held();
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        var act = new ActId(1, 1, "read");
        var output = new string('x', 1600);
        driver.Current.Report(new Report.ActProposed(act, ActClass.Other, null, "inspect"));
        driver.Current.Report(new Report.ActDone(act, output));
        driver.Current.Report(new Report.Thought("idea"));
        await Queue(rig, id, driver, "second");
        await Queue(rig, id, driver, "third");
        Assert.Single(driver.Starts);
        var read = await Queue(rig, id, driver, "fourth");

        var fresh = Assert.Single(driver.Starts.Skip(1));
        Assert.Null(fresh.Mark);
        var original = Rig.Body(read.Single(Rig.Written(ActOutcome, id)))["result"]!;
        Assert.Equal(output, original["text"]!.GetValue<string>());
        var head = fresh.Window.Single(e => e.Act == act);
        Assert.Equal("inspect", head.Call!.Input);
        Assert.InRange(head.Text.Length, 1, output.Length - 1);
        Assert.StartsWith(head.Text, output);
        Assert.Contains(fresh.Window, e => e.Text == "idea");
        var view = await View(rig, id);
        var drop = Assert.Single(view["compactions"]!.AsArray())!["dropped"]![0]!;
        Assert.Equal(original["n"]!.GetValue<int>(), drop["first"]!.GetValue<int>());
        Assert.Equal(head.N, drop["replacement"]!.GetValue<int>());
        await rig.Call(Stop, id);
        await using var again = await rig.Restart();
        await again.Call(Resume, id);
        await again.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        Assert.NotNull(driver.Starts.Last().Mark);
        Assert.Empty(driver.Starts.Last().Window);
        Assert.True(JsonNode.DeepEquals(view["compactions"], (await View(again, id))["compactions"]));
    }

    [Fact]
    public async Task A_reopen_drops_only_old_thoughts_to_fit_the_next_input()
    {
        var driver = Held();
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Thought("old", 370));
        await Queue(rig, id, driver, "second");
        driver.Current.Report(new Report.Thought("recent"));
        await Queue(rig, id, driver, "third");
        driver.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await using var again = await rig.Restart();

        await again.Call(Say, id, new string('y', 600));
        var next = (await Next(again, id))[^1];
        Assert.True(next.Message.Kind == TurnRan, next.Message.Body);
        Assert.Equal(["", "build", "second", "recent", "third"], driver.Starts.Last().Window.Select(e => e.Text));
    }

    [Fact]
    public async Task A_plain_summary_has_one_turn_and_its_own_cast_and_never_consumes_the_queued_message_or_a_cutoff()
    {
        var driver = Held(plain: true);
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        var old = new string('a', 1250);
        driver.Current.Report(new Report.Text(old));
        driver.Current.Report(new Report.ActProposed(new(1, 1, "lost"), ActClass.Other, null, "inspect"));
        await Queue(rig, id, driver, "second");
        await Queue(rig, id, driver, "third");
        var queued = new string('z', 800);
        var summary = (await Queue(rig, id, driver, queued))[^1];

        var start = Assert.Single(driver.Starts.Skip(1));
        Assert.Equal(driver.Starts.First().Cast, start.Cast);
        Assert.Empty(start.Doors);
        Assert.Equal($"[text]\n{old}", start.Plain);
        driver.Current.Report(driver.Ran with { Model = "actual" });
        driver.Current.Report(new Report.Text("recap"));
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var resumed = await Next(rig, id, (await rig.Until(m => m.Seq > summary.Seq && Rig.Written(TurnEnded, id)(m)))[^1].Seq);

        var next = driver.Starts.Last();
        Assert.Null(next.Mark);
        Assert.Contains("[summary]\nrecap", next.Plain);
        Assert.DoesNotContain(old, next.Plain);
        Assert.Contains(Machine.CutOffNote, next.Plain);
        Assert.Equal(queued, driver.Turns.Last().Input.Text);
        var end = Assert.Single(resumed, m => Rig.Written(TurnEnded, id)(m) && Rig.Body(m)["run"]!.GetValue<int>() == start.Run);
        Assert.Equal("actual", Rig.Body(end)["ran"]!["model"]!.GetValue<string>());
        Assert.Equal("actual", (await View(rig, id))["compactions"]![0]!["ran"]!["model"]!.GetValue<string>());

        driver.Current.Report(new Report.Fill(450, 32_000));
        await Queue(rig, id, driver, "fifth");
        Assert.Equal("[message]\nsecond", driver.Starts.Last().Plain);
    }

    [Fact]
    public async Task A_hand_back_still_open_at_yield_closes_the_session_before_any_summary()
    {
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["defaults"]!["doors"]![Session.HandBack] = "ask";
        var driver = Held();
        await using var rig = await Rig.Open(settings.ToJsonString(), Budget, driver);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 380));
        await Queue(rig, id, driver, "second");
        await Queue(rig, id, driver, "third");
        driver.Current.Report(new Report.ActProposed(new(1, 3, "done"), ActClass.Door, Session.HandBack, "built"));
        var ask = await rig.Asked();
        driver.Current.Report(new Report.Fill(450, 32_000));
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var next = (await rig.Until(m => m.Seq > ask.Message.Seq && Rig.Written(Became, id)(m)))[^1];
        Assert.True(Rig.Became(id, SessionState.WaitingOnPerson)(next), next.Message.Body);
        await rig.Answer(ask, "once");
        var closed = (await rig.Until(Rig.Written(Closed, id)))[^1];
        Assert.Equal("built", Rig.Body(closed)["result"]!.GetValue<string>());
        Assert.Single(driver.Starts);
    }

    [Theory]
    [InlineData("interrupt", "interrupted")]
    [InlineData("timeout", "timed out")]
    [InlineData("yield", "did not shorten")]
    public async Task An_unsuccessful_summary_keeps_the_source_and_runs_the_waiting_input(string end, string why)
    {
        var driver = Held();
        await using var rig = await Rig.Open(Budget, driver);
        var (id, summary) = await StartSummary(rig, driver);
        driver.Current.Report(new Report.Text("longer than the original"));
        if (end == "interrupt") Assert.Equal(CarriedOut, (await rig.Call(Interrupt, id)).Reply?.Message.Kind);
        else if (end == "timeout") await rig.Advance(Budget.SummaryTimeout);
        else driver.Current.Report(new Report.TurnEnded("yielded"));

        var read = await Next(rig, id, summary);
        var trim = Rig.Body(Assert.Single(read, Rig.Written(Trimmed, id).Invoke));
        Assert.Contains(why, trim["failed"]?.GetValue<string>());
        Assert.Empty(trim["dropped"]!.AsArray());
        Assert.Contains(driver.Starts.Last().Window, e => e.Text == "old");
        Assert.Equal("waiting", driver.Turns.Last().Input.Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stopped_summary_closes_before_reply_and_preserves_resume_even_at_the_deadline(bool deadline)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, deadline ? Scripted.Deaf : null);
        await using var rig = await Rig.Open(Budget, driver);
        var (id, summary) = await StartSummary(rig, driver);
        var remaining = Rig.Ending / 2;
        if (deadline) rig.Clock.Now += Budget.SummaryTimeout - remaining;
        var stop = rig.Call(Stop, id);
        await driver.Interrupted.WaitAsync(Patience.Token);
        if (deadline) await rig.Advance(remaining);

        var reply = (await stop).Reply!;
        Assert.Equal(CarriedOut, reply.Message.Kind);
        var closed = (await rig.Until(m => m.Seq > summary && Rig.Written(RunClosed, id)(m)))[^1];
        Assert.True(closed.Seq < reply.Seq);
        Assert.True(Rig.Body(closed)["summary"]!.GetValue<bool>());
        Assert.Equal(CarriedOut, (await rig.Call(Resume, id)).Reply?.Message.Kind);
        await Next(rig, id, reply.Seq);
        Assert.Equal("waiting", driver.Turns.Last().Input.Text);
    }

    static async Task<(string Id, long Ran)> StartSummary(Rig rig, Scripted driver)
    {
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old"));
        await Queue(rig, id, driver, "second");
        await Queue(rig, id, driver, "third");
        driver.Current.Report(new Report.Fill(450, 32_000));
        var summary = (await Queue(rig, id, driver, "waiting"))[^1];
        Assert.Equal(Entry.Summarise, driver.Turns.Last().Input.Kind);
        return (id, summary.Seq);
    }

    [Fact]
    public async Task A_stalled_summary_open_releases_its_place_for_the_original_input()
    {
        var driver = Held();
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var recap = new Scripted("recap", launch: new TaskCompletionSource().Task, opened: (_, _) => opening.SetResult());
        var budget = Budget with { CompactionCast = new("recap"), Retain = 1 };
        await using var rig = await Rig.Open(budget, driver, recap);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 380));
        await Queue(rig, id, driver, "second");
        var input = new string('z', 100);
        var say = await rig.Call(Say, id, input);
        driver.Current.Report(new Report.TurnEnded("yielded"));
        await opening.Task.WaitAsync(Patience.Token);
        await rig.Advance(budget.SummaryTimeout);
        await Next(rig, id, say.Reply!.Seq);
        Assert.True(recap.Opening.IsCancellationRequested);
        Assert.Equal(input, driver.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_question_withdrawn_during_compaction_never_reaches_the_next_work_turn()
    {
        var driver = Held();
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 380));
        await Queue(rig, id, driver, "second");
        await Queue(rig, id, driver, "third");
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var read = await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var ask = await rig.Window.SendAdmittedAsync(new Message(WorkAsk, id)
        {
            About = Rig.Body(read.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>(),
            Request = true, Deadline = rig.Clock.Now.AddHours(1), Body = new string('?', 100),
        });
        var summary = (await Next(rig, id, ask.Seq))[^1];
        await rig.Call(Say, id, "keep");
        await rig.Window.SendAdmittedAsync(new Message(Kinds.Withdraw, id) { Body = JsonSerializer.Serialize(new { seq = ask.Seq }) });
        await Next(rig, id, summary.Seq);
        Assert.Equal("keep", driver.Turns.Last().Input.Text);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(600, false)]
    [InlineData(600, true)]
    public async Task Losing_a_summary_replays_the_waiting_input_without_continuing_the_summary_as_work(int length, bool trimFirst)
    {
        var driver = Held();
        await using var first = await Rig.Open(Budget, driver);
        var id = await Begin(first);
        driver.Current.Report(new Report.Text("old", 380));
        if (trimFirst) driver.Current.Report(new Report.Thought("idea"));
        await Queue(first, id, driver, "second");
        await Queue(first, id, driver, "third");
        var input = new string('z', length);
        await Queue(first, id, driver, input);
        driver.Current.Report(new Report.Text("unfinished"));
        await first.Until(m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["text"]!.GetValue<string>() == "unfinished");

        var fresh = new Scripted(Rig.Provider, handsBack: false);
        await using var again = await first.Restart(fresh);
        var next = (await again.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) || Rig.Written(Closed, id)(m)))[^1];
        Assert.True(Rig.Became(id, SessionState.WaitingOnPerson)(next), next.Message.Body);
        Assert.Equal([input], fresh.Turns.Where(t => t.Input.Kind != "summarise").Select(t => t.Input.Text));
        Assert.DoesNotContain(fresh.Starts.SelectMany(s => s.Window), e => e.Text == "unfinished");
    }

    [Fact]
    public async Task A_smaller_summary_cast_takes_the_prefix_it_can_fit_and_its_own_act_stays_out_of_the_work()
    {
        var driver = Held();
        var recap = new Scripted("recap", acts: [ActClass.Read]);
        var budget = Budget with { Reserve = 15_500, CompactionCast = new("recap", "model-asked") };
        await using var rig = await Rig.Open(budget, driver, recap);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 300));
        driver.Current.Report(new Report.Text("later", 250));
        await Queue(rig, id, driver, "second");
        await Queue(rig, id, driver, "third");
        driver.Current.Report(new Report.Fill(15_000, 32_000));
        driver.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        Assert.Equal("old", Assert.Single(Assert.Single(recap.Starts).Window).Text);
        Assert.Single(recap.Happened);
        Assert.Equal(["", "build", Scripted.Said, "later", "second", "third"], driver.Starts.Last().Window.Select(e => e.Text));
    }

    [Fact]
    public async Task A_live_fill_at_yield_leaves_an_open_helper_and_question_out_of_the_summary()
    {
        var settings = """
            { "version": 1, "doors": {
                "helper.start": { "kind": "act.helper.start@1", "is": "tool" },
                "open": { "kind": "kernel.consumer.open", "is": "own" },
                "ask": { "kind": "act.ask@1", "is": "tool" } },
              "queues": { "reviews": "work.ask.reviewer@1" } }
            """;
        var driver = Held();
        await using var rig = await Rig.Open(settings, Budget, driver);
        var id = await Begin(rig);
        driver.Current.Report(new Report.ActProposed(new(1, 1, "h"), ActClass.Door, Session.HelperStart, """{"brief":"review"}"""));
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var say = await rig.Call(Say, id, "ask");
        await Next(rig, id, say.Reply!.Seq);
        var ask = JsonSerializer.Serialize(new { text = "ready?", role = "reviewer", deadline = rig.Clock.Now.AddHours(1) });
        driver.Current.Report(new Report.ActProposed(new(1, 2, "q"), ActClass.Door, Session.Ask, ask));
        var outcome = (await rig.Until(Rig.Written(ActOutcome, id)))[^1];
        await rig.Until(m => m.Seq > outcome.Seq && Rig.Became(id, SessionState.WaitingOnPerson)(m));
        say = await rig.Call(Say, id, "third");
        await Next(rig, id, say.Reply!.Seq);
        var fourth = (await Queue(rig, id, driver, "fourth"))[^1];
        driver.Current.Report(new Report.Fill(450, 32_000));
        driver.Current.Report(new Report.TurnEnded("yielded"));

        var next = (await rig.Until(m => m.Seq > fourth.Seq && (Rig.Written(TurnRan, id)(m) || Rig.Became(id, SessionState.WaitingOnPerson)(m))))[^1];
        Assert.Equal(TurnRan, next.Message.Kind);
        Assert.Equal("ask", Assert.Single(driver.Starts.Last().Window).Text);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(1200)]
    public async Task A_failed_summary_keeps_the_span_and_continues_only_if_it_fits(int length)
    {
        var driver = Held();
        var summary = new Scripted("recap", breaks: Scripted.Throws);
        var settings = """
            { "version": 1, "defaults": { "cast": { "provider": "scripted" }, "compaction": { "threshold": 60, "retain": 1 } },
              "roles": { "builder": { "compaction": { "cast": { "provider": "recap" } } } } }
            """;
        await using var rig = await Rig.Open(settings, Budget, driver, summary);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 240));
        await Queue(rig, id, driver, "second");
        var input = new string('y', length);
        var read = await Queue(rig, id, driver, input);
        Assert.Contains(read, m => Rig.Written(RunOpened, id)(m) && Rig.Body(m)["provider"]!.GetValue<string>() == "recap");
        var view = await View(rig, id);
        Assert.Contains(Scripted.Fell, Assert.Single(view["compactions"]!.AsArray())!["failed"]!.GetValue<string>());
        Assert.Contains(view["entries"]!.AsArray(), e => e!["text"]!.GetValue<string>() == "old");
        if (length == 300) Assert.Equal(input, driver.Turns.Last().Input.Text);
        else Assert.Contains("limit", Rig.Body(read[^1])["failed"]!.GetValue<string>());
    }
}
