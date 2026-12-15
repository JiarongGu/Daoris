using System.Text;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Hal;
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

    [Theory]
    [InlineData(Rig.Provider, "day", "/day", null)]
    [InlineData("second", "night", null, "/night")]
    [InlineData("second", "off", null, null, true)]
    [InlineData(null, "spare", null, null)]
    public async Task A_summary_uses_its_providers_home_and_records_the_account_or_refuses_a_different_pin(
        string? provider, string account, string? work, string? other, bool spent = false)
    {
        var driver = Held();
        var second = new Scripted("second", new TaskCompletionSource().Task);
        var cast = provider is null ? "" : $", \"cast\": {{ \"provider\": \"{provider}\" }}";
        var settings = $$"""
            { "version": 1, "accounts": {{Rig.Accounts}}, "defaults": { "compaction": { "threshold": 60, "retain": 1 {{cast}} } } }
            """;
        var policy = provider is null ? Budget with { CompactionCast = new(Rig.Provider, Account: account) } : Budget;
        if (spent)
        {
            var configured = JsonNode.Parse(settings)!;
            configured["accounts"]!["second"]![0]!["enabled"] = true;
            configured["defaults"]!["onLimit"] = new JsonArray("stop");
            settings = configured.ToJsonString();
        }
        await using var rig = await Rig.Open(settings, policy, driver, second);
        if (spent)
        {
            var (otherId, _) = await rig.Start("other", new("second"));
            await rig.Ran(otherId, 1);
            second.Current.Report(new Report.TurnEnded("limited"));
            await rig.Until(Rig.Became(otherId, SessionState.Stopped));
        }
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 240));
        await Queue(rig, id, driver, "second");
        var read = await Queue(rig, id, driver, new string('y', 300));
        if (provider is null)
        {
            Assert.DoesNotContain(driver.Turns, t => t.Input.Kind == Entry.Summarise);
            Assert.Contains("account", Rig.Body(read.Single(Rig.Written(Trimmed, id)))["failed"]?.GetValue<string>());
            return;
        }

        var summary = provider == Rig.Provider ? driver : second;
        Assert.Equal(Entry.Summarise, summary.Turns.Last().Input.Kind);
        var start = summary.Starts.Last();
        Assert.Equal((account, work, other), (start.Cast.Account, start.Env.GetValueOrDefault("WORK_HOME"), start.Env.GetValueOrDefault("OTHER_HOME")));
        Assert.Equal(account, Rig.Body(read.Last(Rig.Written(RunOpened, id)))["cast"]!["account"]?.GetValue<string>());
    }

    [Fact]
    public async Task A_refused_summary_tries_again_when_an_account_becomes_ready_in_the_same_attempt()
    {
        var driver = Held();
        var second = new Scripted("second", new TaskCompletionSource().Task);
        var settings = $$"""{"version":1,"accounts":{{Rig.Accounts}} }""";
        var disabled = JsonNode.Parse(settings)!;
        disabled["accounts"]!["second"]![1]!["enabled"] = false;
        await using var rig = await Rig.Open(disabled.ToJsonString(), Budget with { CompactionCast = new("second"), Retain = 1 }, driver, second);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 380));
        await Queue(rig, id, driver, "second");
        driver.Current.Report(new Report.Fill(450, 32_000));
        var failed = await Queue(rig, id, driver, "third");
        Assert.Contains("no account ready", Rig.Body(failed.Single(Rig.Written(Trimmed, id)))["failed"]?.GetValue<string>());

        await rig.Window.DeclareAndJoinAsync("reload", [ConfigurationService.Changed], fromStart: false);
        await rig.Files.WriteWholeAsync(FilePath.Parse(Rig.Home) / Scope.Machine.File(grants: false), Encoding.UTF8.GetBytes(settings));
        await rig.Until(m => m.Message.Kind == ConfigurationService.Changed);
        driver.Current.Report(new Report.Fill(450, 32_000));
        var summary = (await Queue(rig, id, driver, "fourth"))[^1];
        Assert.Equal("night", Assert.Single(second.Starts).Cast.Account);

        second.Current.Report(new Report.TurnEnded("providerFailed", Scripted.Fell));
        await Next(rig, id, summary.Seq);
        driver.Current.Report(new Report.Fill(450, 32_000));
        await Queue(rig, id, driver, "fifth");
        Assert.Equal(2, second.Starts.Count);
        Assert.Equal(2, rig.Record().Count(Rig.Written(ConfigurationService.Explain, id)));
    }

    static readonly WindowBudget WindowLimit = new(500, Seeding.Native, 80, 1, Budget.Head);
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

    [Theory]
    [InlineData(Session.HelperStart)]
    [InlineData(Session.Ask)]
    public void Open_helpers_and_questions_protect_their_results_from_a_summary(string door)
    {
        var act = new ActId(1, 1, "a");
        const string ask = """{"text":"ready?","role":"reviewer","deadline":"2030-01-01T00:00:00Z"}""";
        var s = Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build")),
            new SessionFact.TurnStarted("s", 1, 1, 1),
            new SessionFact.ActIntended("s", act, ActClass.Door, door, ask, Catch.Decided),
            door == Session.Ask ? new SessionFact.ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, "9"), 9)
                : new SessionFact.Requested("child", "builder", new(), "review", null, new("s", act)),
            new SessionFact.Entered("s", new(3, Entry.Said, "old")),
            new SessionFact.TurnEnded("s", 1, 1, Ran, "yielded"),
            new SessionFact.Entered("s", new(4, Entry.Message, "next")),
            new SessionFact.TurnStarted("s", 1, 2, 4),
            new SessionFact.Filled("s", 1, new(450, 32_000)));
        var end = Machine.On(s, null, new Input.FromRun(1, new SessionFact.TurnEnded("s", 1, 2, Ran, "yielded")), budget: WindowLimit);
        Assert.Equal(new EntrySpan(3, 3), Assert.Single(Assert.Single(end.Then.OfType<Do.Open>()).Source));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_live_overflow_fails_work_but_waits_for_an_open_hand_back(bool handingBack)
    {
        var session = Fold(WithOldResult("small"), new SessionFact.Filled("s", 1, new(490, 32_000)),
            new SessionFact.Entered("s", new(5, Entry.Message, new string('m', 120))));
        if (handingBack) session = Session.Fold(session, new SessionFact.ActIntended("s", new(1, 2, "done"), ActClass.Door, Session.HandBack, "built", Catch.Decided));
        var step = Machine.On(session, null, new Input.FromRun(1, new SessionFact.TurnEnded("s", 1, 2, Ran, "yielded")),
            budget: handingBack ? WindowLimit : WindowLimit with { Retain = 2 });
        if (handingBack) Assert.Empty(step.Then);
        else Assert.Contains("limit", Assert.Single(step.Written.OfType<SessionFact.Closed>()).Failed);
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

    static Session Summarising(Session work, string text) => Fold(work,
        new SessionFact.TurnEnded("s", 1, 2, Ran, "yielded"), new SessionFact.RunClosed("s", 1, "compaction"),
        new SessionFact.RunOpened("s", 2, new("recap"), null, Opening.Cold, Seeding.Native, [new(2, 2)], 500, 5) { Summary = new(450, 0, 400, null) },
        new SessionFact.Entered("s", new(5, Entry.Summarise, "summarise")),
        new SessionFact.TurnStarted("s", 2, 3, 5), new SessionFact.Entered("s", new(6, Entry.Summary, text)));

    [Theory]
    [InlineData("work", null, 1)]
    [InlineData("work", "day", 1)]
    [InlineData("recap", null, 2)]
    public void A_summary_limit_counts_only_on_its_provider_and_account(string provider, string? account, int attempts)
    {
        var s = Summarising(WithOldResult("original result"), "brief");
        s = Session.Fold(s, new SessionFact.Limited("s", 2, account, null));
        var after = Machine.On(s, null, new Input.FromRun(2, s.EndTurn("limited")), budget: WindowLimit).After(s);
        Assert.Null(after.Wait);
        Assert.Equal(("recap", true), (after.Limit!.Provider, after.Limit.Summary));
        var opening = new SessionFact.RunOpened("s", 3, new(provider, Account: account), null, Opening.Cold, Seeding.Native, [], 500, 5);
        var work = Limit.From(after.Limit, null, opening).End(false);
        Assert.Equal((attempts, provider, false), (work.Attempts, work.Provider, work.Summary));
    }

    static Session HelperWithSettledDoor()
    {
        var act = new ActId(1, 2, "inspect");
        var work = WithOldResult("original result") with { Parent = new("parent", act) };
        var session = Summarising(Session.Fold(work, new SessionFact.ActIntended("s", act, ActClass.Door, "inspect", "read", Catch.Decided)), "brief");
        var settled = Machine.On(session, null, new Input.Published(act, new(7, null, Kinds.Refused, "denied", null)));
        return Fold(session, [.. settled.Written]);
    }

    [Fact]
    public void A_door_settled_during_a_summary_lets_the_helper_hand_back_instead_of_reopening_work()
    {
        var session = HelperWithSettledDoor();
        var end = Machine.On(session, null, new Input.FromRun(2, new SessionFact.TurnEnded("s", 2, 3, Ran, "yielded")), budget: WindowLimit);
        Assert.Equal("", Assert.Single(end.Written.OfType<SessionFact.Closed>()).Result);
        Assert.DoesNotContain(end.Then, action => action is Do.Open);
        Assert.Contains(end.Then, action => action is Do.Release);
    }

    [Fact]
    public void Interrupting_the_summary_holds_the_helper_after_its_door_settles()
    {
        var session = HelperWithSettledDoor();
        var report = new Input.FromRun(2, new SessionFact.TurnEnded("s", 2, 3, Ran, "interrupted"));
        var end = Machine.On(session, new Verb.Interrupt(), report, budget: WindowLimit);
        var last = Assert.Single(end.Written.OfType<SessionFact.TurnEnded>());
        Assert.DoesNotContain(end.Written, fact => fact is SessionFact.Closed);
        Assert.Equal(InterruptSource.Person, last.InterruptedBy);
    }

    [Theory]
    [InlineData("interrupted", "brief", true, "interrupted")]
    [InlineData("providerFailed", "brief", true, "providerFailed")]
    [InlineData("yielded", "brief", false, "no confirmed summary")]
    [InlineData("yielded", " ", true, "no confirmed summary")]
    [InlineData("yielded", "longer than the original result", true, "did not shorten")]
    [InlineData("yielded", "brief", true, null)]
    public void Only_a_shorter_confirmed_yield_replaces_the_source(string reason, string text, bool confirmed, string? failure)
    {
        var session = Summarising(WithOldResult("original result"), text);
        var interrupt = reason == "interrupted" ? new Verb.Interrupt() : null;
        var step = Machine.On(session, interrupt, new Input.FromRun(2, new SessionFact.TurnEnded("s", 2, 3, confirmed ? Ran : null, reason)), budget: WindowLimit);
        if (interrupt is not null) Assert.IsType<Do.Answer>(step.Then[0]);
        var trim = Assert.Single(step.Written.OfType<SessionFact.Trimmed>());
        if (failure is null) Assert.Null(trim.Failed);
        else Assert.Contains(failure, trim.Failed);
        Assert.Equal(failure is null ? [new EntrySpan(2, 2, 6)] : Array.Empty<EntrySpan>(), trim.Dropped);
        Assert.Null(Assert.Single(step.Then.OfType<Do.Open>()).Summary);
        var replay = step.After(session);
        var admitted = Machine.On(replay, null, new Input.Admission(replay.Attempt, true), budget: WindowLimit with { Threshold = 1 });
        Assert.Null(Assert.Single(admitted.Then.OfType<Do.Open>()).Summary);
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
    public async Task Stop_withdraws_a_pending_summary_explain_before_releasing_the_attempt()
    {
        var driver = Held();
        await using var rig = await Rig.Open(Budget with { CompactionCast = new("second"), Retain = 1 }, driver);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 380));
        await Queue(rig, id, driver, "second");
        await rig.DropConfiguration();
        await rig.Window.DeclareAndJoinAsync("held", [ConfigurationService.Explain, ConfigurationService.Release], 1, Rig.QueueLease);
        driver.Current.Report(new Report.Fill(450, 32_000));
        await rig.Call(Say, id, "waiting");
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var explain = await rig.Asked(kind: ConfigurationService.Explain);

        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        Assert.True(explain.Ended.IsCancellationRequested);
        await rig.Window.Acknowledge(explain.Receipt);
        var release = await rig.Asked(kind: ConfigurationService.Release);
        await rig.Window.Acknowledge(release.Receipt, new Message(ConfigurationService.Released, id));
        Assert.DoesNotContain(rig.Record(), Rig.Written(Trimmed, id).Invoke);
        Assert.Single(driver.Starts);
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

    [Theory]
    [InlineData("timed out", false)]
    [InlineData("limited", false)]
    [InlineData("interrupted", true)]
    [InlineData(Scripted.Fell, true)]
    public async Task A_failed_summary_on_the_configured_cast_keeps_the_source_and_runs_only_input_that_fits(string failure, bool overflow)
    {
        var driver = Held();
        var recap = new Scripted("recap", new TaskCompletionSource().Task);
        var settings = """
            { "version": 1, "defaults": { "cast": { "provider": "scripted" }, "compaction": { "threshold": 60, "retain": 1 } },
              "roles": { "builder": { "compaction": { "cast": { "provider": "recap" } } } } }
            """;
        await using var rig = await Rig.Open(settings, Budget, driver, recap);
        var id = await Begin(rig);
        driver.Current.Report(new Report.Text("old", 240));
        await Queue(rig, id, driver, "second");
        var input = new string('y', overflow ? 1200 : 300);
        var summary = (await Queue(rig, id, driver, input))[^1];
        Assert.Equal(Entry.Summarise, Assert.Single(recap.Turns).Input.Kind);
        if (failure == "interrupted") Assert.Equal(CarriedOut, (await rig.Call(Interrupt, id)).Reply?.Message.Kind);
        else if (failure == "limited")
        {
            recap.Current.Report(new Report.TurnEnded("limited"));
            var trimmed = (await rig.Until(Rig.Written(Trimmed, id)))[^1];
            Assert.DoesNotContain(rig.Store.Commits.Single(c => c.Messages.Contains(trimmed)).Messages, m => m.Message.Kind == Waiting);
        }
        else if (overflow) recap.Current.Report(new Report.TurnEnded("providerFailed", Scripted.Fell));
        else await rig.Advance(Budget.SummaryTimeout);
        var read = await Next(rig, id, summary.Seq);
        if (overflow)
        {
            Assert.Equal(Closed, read[^1].Message.Kind);
            Assert.Contains("limit", Rig.Body(read[^1])["failed"]?.GetValue<string>());
            var view = await View(rig, id);
            Assert.Contains(failure, Assert.Single(view["compactions"]!.AsArray())!["failed"]?.GetValue<string>());
            return;
        }
        Assert.Contains(failure, Rig.Body(read.Single(Rig.Written(Trimmed, id)))["failed"]?.GetValue<string>());
        Assert.Contains(driver.Starts.Last().Window, e => e.Text == "old");
        Assert.Equal(input, driver.Turns.Last().Input.Text);
        if (failure == "limited")
        {
            var reset = Assert.IsType<AccountUsage.Reset>(rig.Service.Accounts[("recap", null)].Limit);
            await Queue(rig, id, driver, "next");
            Assert.Single(recap.Turns);
            Assert.Equal("next", driver.Turns.Last().Input.Text);
            rig.Clock.Now = reset.Next;
            await Queue(rig, id, driver, "after reset");
            Assert.Equal(2, recap.Turns.Count);
        }
    }
}
