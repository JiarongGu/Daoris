using System.Text;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

public sealed class CompactionTests
{
    static readonly Policy Budget = new(Rig.Ending) { Reserve = 32_000 - 500 };
    static Scripted Held(bool plain = false) => new(Rig.Provider, new TaskCompletionSource().Task, resumes: true, plain: plain, model: "asked");

    static async Task<List<Stored>> Next(Rig rig, string id, long after = 0) =>
        await rig.Until(m => m.Seq > after && (Rig.Written(TurnRan, id)(m) || Rig.Written(Closed, id)(m)));

    readonly Scripted driver = Held();

    static Task<string> Begin(Rig rig) => rig.Running("build", new Cast(Rig.Provider, "asked"));

    static async Task<string> WithHistory(Rig rig, Scripted driver, int size)
    {
        var id = await Begin(rig);
        driver.Current.Text("old", size);
        await Queue(rig, id, driver, "second");
        return id;
    }

    static async Task<List<Stored>> Queue(Rig rig, string id, Scripted driver, string input)
    {
        var say = await rig.Call(Say, id, input);
        driver.Current.End("yielded");
        return await Next(rig, id, say.Reply!.Seq);
    }

    static async Task<JsonNode> View(Rig rig, string id) => Rig.Body((await rig.Call(Context, id)).Reply!);

    [Theory, ClassData(typeof(Both))]
    public async Task Only_a_successful_summary_teaches_its_own_provider_while_the_work_keeps_its_place(bool success)
    {
        var recap = new Scripted("recap", new TaskCompletionSource().Task, probe: true);
        await using var rig = await Rig.Open(Budget with { CompactionCast = new("recap"), Retain = 1 }, driver, recap);
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        var measured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("probe", (io, _) =>
        {
            io.Commit(100);
            io.Busy(TimeSpan.FromMilliseconds(250));
            measured.SetResult();
            return Task.FromResult(0);
        });
        var id = await WithHistory(rig, driver, 380);
        driver.Current.Fill(450, 32_000);
        var summary = (await Queue(rig, id, driver, "waiting"))[^1];
        Assert.Single(recap.Starts);
        await measured.Task.WaitAsync(Patience.Token);
        rig.Clock.Now += TimeSpan.FromSeconds(1);
        recap.Current.Text("brief", 2);
        recap.Current.End(success ? "yielded" : "providerFailed");
        await Next(rig, id, summary.Seq);
        rig.Load.MemoryAvailable = 0;
        using var probe = await Admission.AdmissionService.AskAsync(rig.RuntimeHandle, new("session", "recap", "r", "probe"),
            rig.Clock.Now + Rig.Ending, Patience.Token);
        await probe.FirstLook.WaitAsync(Patience.Token);
        if (!success)
        {
            Assert.Null(await rig.Files.ReadAsync(FilePath.Parse(Rig.Home + "/admission/costs.json")));
            return;
        }
        Assert.Equal(110, probe.Wait!.Need);
        var history = JsonNode.Parse((await rig.Files.ReadAsync(FilePath.Parse(Rig.Home + "/admission/costs.json")))!)!;
        Assert.Equal(0.25, Assert.Single(history.AsObject()).Value![0]!["Processors"]!.GetValue<double>());
    }

    [Fact]
    public async Task A_confirmation_in_the_inbox_precedes_compaction_and_never_requeues_the_message()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, midTurn: true, model: "asked");
        await using var rig = await Rig.Open(Budget with { Retain = 1 }, driver);
        var id = await Begin(rig);
        driver.Current.Thought("old", 300);
        await rig.Yield(id, driver.Current);
        await rig.SayAndRun(id, "second", 2);
        driver.Current.Fill(450, 32_000);
        var offered = new TaskCompletionSource<Entry>(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.Offering = offered.SetResult;
        await rig.Call(Say, id, "only once");
        var entry = await offered.Task.WaitAsync(Patience.Token);
        rig.Store.Wrote = m =>
        {
            if (m.Message.Kind == TurnEnded) driver.Current.Report(new Report.SayTaken(entry.N));
        };
        driver.Current.End("yielded");
        var read = await rig.Until(m => Rig.Written(RunOpened, id)(m) && Rig.Body(m)["run"]!.GetValue<int>() == 2);
        Assert.True(Assert.Single(read, m => Rig.Written(Taken, id)(m)).Seq < read.Single(Rig.Written(RunClosed, id)).Seq);
        Assert.Empty((await View(rig, id))["waiting"]!.AsArray());
        Assert.Single(driver.Starts.Last().Window, e => e.N == entry.N);
    }

    [Theory]
    [InlineData(600, 550, TurnRan)]
    [InlineData(300, 310, Closed)]
    public async Task The_reported_window_replaces_the_catalogue_in_both_directions(int available, int used, string next)
    {
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Fill(used, Budget.Reserve + available);
        Assert.Equal(next, (await Queue(rig, id, driver, "more"))[^1].Message.Kind);
        Assert.Equal(available, (await View(rig, id))["limit"]!.GetValue<int>());
    }

    [Fact]
    public async Task Ending_without_a_fill_retires_the_previous_count_but_keeps_the_measured_capacity()
    {
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Fill(490, Budget.Reserve + 510);
        await Queue(rig, id, driver, "second");
        var next = await Queue(rig, id, driver, new string('x', 120));
        Assert.Equal(TurnRan, next[^1].Message.Kind);
        var view = await View(rig, id);
        Assert.Null(view["live"]);
        Assert.Equal(510, view["limit"]!.GetValue<int>());
        Assert.Equal(510 + Budget.Reserve, view["window"]!.GetValue<int>());
        Assert.Equal(510 * Budget.Threshold / 100, view["compactAt"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("model-asked", 2)]
    [InlineData("model-asked", 1)]
    [InlineData("asked", 1)]
    public async Task Resume_neither_rejects_nor_trims_a_fitting_seed_on_the_closed_runs_count(string model, int retain)
    {
        await using var first = await Rig.Open(new Policy(Rig.Ending) { Retain = retain }, driver);
        var id = await first.Running();
        driver.Current.Thought("keep");
        await Queue(first, id, driver, "second");
        driver.Current.Fill(26_000, 32_000);
        await first.Until(Rig.Written(Filled, id));
        await first.Call(Stop, id);

        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["defaults"]!["cast"]!["model"] = model;
        await using var rig = await first.Restart(machine: settings.ToJsonString());
        await rig.Call(Resume, id);
        var read = await rig.Until(m => Rig.Written(RunOpened, id)(m) || Rig.Written(Closed, id)(m));
        Assert.Equal(RunOpened, read[^1].Message.Kind);
        Assert.Equal(model, driver.Starts.Last().Cast.Model);
        Assert.DoesNotContain(read, Rig.Written(Trimmed, id).Invoke);
    }

    [Fact]
    public async Task An_unmeasured_model_off_the_card_leaves_the_next_turn_to_the_provider()
    {
        await using var rig = await Rig.Open(Budget with { Retain = 1 }, driver);
        var id = await WithHistory(rig, driver, 200);
        driver.Current.Fill(450, 32_000);
        driver.Current.Report(driver.Ran with { Turn = 2, Model = "unknown" });
        var next = await Queue(rig, id, driver, new string('x', 2400));
        Assert.Equal(TurnRan, next[^1].Message.Kind);
        Assert.Single(driver.Starts);
    }

    [Fact]
    public async Task Returning_to_the_original_model_after_reopening_never_reuses_the_reroutes_limit()
    {
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Report(driver.Ran with { Turn = 1, Model = "other" });
        driver.Current.Fill(40, Budget.Reserve + 900, "other");
        await rig.Yield(id, driver.Current);
        await rig.Call(Stop, id);
        await rig.Call(Resume, id);
        await rig.SayAndRun(id, "back", 2);
        Assert.Equal(2, driver.Starts.Count);
        var view = await View(rig, id);
        Assert.Equal(900, view["runs"]![1]!["limit"]!.GetValue<int>());
        Assert.Equal(500, view["limit"]?.GetValue<int>());
    }

    [Fact]
    public async Task A_reroute_uses_the_observed_card_window_until_a_new_measurement()
    {
        var policy = Budget with { Reserve = 100 };
        await using var rig = await Rig.Open(policy, driver);
        var id = await Begin(rig);
        driver.Current.Fill(600, Budget.Reserve + 610);
        driver.Current.Report(driver.Ran with { Turn = 1, Model = "model-asked" });
        await rig.Yield(id, driver.Current);
        var view = await View(rig, id);
        Assert.Null(view["live"]);
        Assert.Equal(16_000 - policy.Reserve, view["limit"]?.GetValue<int>());
        var next = await rig.SayAndRun(id, new string('x', 2500), 2);
        driver.Current.Report(driver.Ran with { Turn = 2, Model = "model-asked" });
        driver.Current.Fill(12, policy.Reserve + 720, "model-asked");
        driver.Current.End("yielded");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson), next.Seq);
        Assert.Equal(720, (await View(rig, id))["limit"]!.GetValue<int>());
    }

    [Fact]
    public void Providers_with_the_same_model_name_keep_independent_windows()
    {
        var cast = new Cast(Rig.Provider, "asked");
        var other = new Cast("second", cast.Model);
        var opened = new SessionFact.RunOpened("s", 1, cast, null, Opening.Cold, Seeding.Native, [], 500, 0);
        var first = Rig.Fold(new Session("s"), opened, new SessionFact.Filled("s", 1, new(1, 80, 900, "asked")));
        var card = new Scripted(other.Provider!).Describe();
        Assert.Equal(card.Resolve(other.Model)!.Window, first.Readings.SizeFor(other, card, 0).Whole);
        var both = Rig.Fold(first, opened with { Run = 2, Cast = other }, new SessionFact.Filled("s", 2, new(2, 30, 400, "asked")));
        Assert.Equal(400, both.Readings.SizeFor(other, card, 0).Whole);
        Assert.Equal(900, both.Readings.SizeFor(cast, driver.Describe(), 0).Whole);
    }

    [Fact]
    public void A_measurement_follows_its_model_through_reordering_and_reopening()
    {
        var card = driver.Describe();
        var cast = new Cast(Rig.Provider, "asked");
        var opened = new SessionFact.RunOpened("s", 1, cast, null, Opening.Cold, card.Seeding, [], 500, 0);
        var actual = new SessionFact.TurnRan("s", 1, 1, Ran with { Model = "replacement" });
        var reading = new SessionFact.Filled("s", 1, new(1, 80, 900, "replacement"));
        int? Limit(Session s) => s.Readings.SizeFor(cast, card, 10).Limit;
        var before = Rig.Fold(new Session("s"), opened, new SessionFact.TurnRan("s", 1, 1, Ran), SessionFact.Read(reading.ToMessage()));
        Assert.Null(before.Live);
        var measured = Rig.Fold(before, actual, actual, new SessionFact.Filled("s", 1, new(1, 10, 100, "asked")));
        Assert.Equal(890, Limit(measured));
        Assert.Equal(80, measured.Live?.Tokens);
        var other = Session.Fold(measured, actual with { Ran = Ran with { Model = "unknown" } });
        Assert.Null(other.Live);
        Assert.Null(Limit(other));
        var closed = Rig.Fold(other, actual, new SessionFact.RunClosed("s", 1, "limit", RunCause.Runtime));
        Assert.Null(closed.Live);
        Assert.Equal(measured.Measurement, closed.Measurement);
        var again = Session.Fold(closed, opened with { Run = 2 });
        Assert.Equal(890, Limit(again));
        Assert.Null(again.Live);
    }

    [Fact]
    public async Task A_summary_launch_keeps_its_own_home_even_if_work_spent_that_account()
    {
        var second = new Scripted("second", new TaskCompletionSource().Task);
        var settings = $$"""
            { "version": 1, "accounts": {{Rig.Accounts}}, "roles": { "builder": {} }, "defaults": {
              "onLimit": ["stop"], "compaction": { "threshold": 60, "retain": 1, "cast": { "provider": "second" } } } }
            """;
        await using var rig = await Rig.Open(settings, Budget, driver, second);
        var other = await rig.Running("other", new("second"));
        second.Current.End("limited");
        await rig.Until(Rig.Became(other, SessionState.Stopped));

        var id = await WithHistory(rig, driver, 240);
        var read = await Queue(rig, id, driver, new string('y', 300));
        Assert.Equal(Entry.Summarise, second.Turns.Last().Input.Kind);
        var start = second.Starts.Last();
        Assert.Equal(("night", "/night"), (start.Cast.Account, start.Env["OTHER_HOME"]));
        Assert.False(start.Env.ContainsKey("WORK_HOME"));
        Assert.Equal("night", Rig.Body(read.Last(Rig.Written(RunOpened, id)))["cast"]!["account"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_refused_summary_tries_again_when_an_account_becomes_ready_in_the_same_attempt()
    {
        var second = new Scripted("second", new TaskCompletionSource().Task);
        var settings = $$"""{"version":1,"accounts":{{Rig.Accounts}},"roles":{"builder":{ } } }""";
        var disabled = JsonNode.Parse(settings)!;
        disabled["accounts"]!["second"]![1]!["enabled"] = false;
        await using var rig = await Rig.Open(disabled.ToJsonString(), Budget with { CompactionCast = new("second"), Retain = 1 }, driver, second);
        var id = await WithHistory(rig, driver, 380);
        driver.Current.Fill(450, 32_000);
        var failed = await Queue(rig, id, driver, "third");
        Assert.Contains("no account ready", Rig.Body(failed.Single(Rig.Written(Trimmed, id)))["failed"]?.GetValue<string>());

        await rig.Window.DeclareAndJoinAsync("reload", [ConfigurationService.Changed], fromStart: false);
        await rig.Files.WriteWholeAsync(FilePath.Parse(Rig.Home) / Scope.Machine.File(grants: false), Encoding.UTF8.GetBytes(settings));
        await rig.Until(m => m.Message.Kind == ConfigurationService.Changed);
        driver.Current.Fill(450, 32_000);
        var summary = (await Queue(rig, id, driver, "fourth"))[^1];
        Assert.Equal("night", Assert.Single(second.Starts).Cast.Account);

        second.Current.End("providerFailed", Scripted.Fell);
        await Next(rig, id, summary.Seq);
        driver.Current.Fill(450, 32_000);
        await Queue(rig, id, driver, "fifth");
        Assert.Equal(2, second.Starts.Count);
        Assert.Equal(2, rig.Record().Count(Rig.Written(ConfigurationService.Explain, id)));
    }

    static readonly WindowBudget WindowLimit = new(500, Seeding.Native, 80, 1, Budget.Head);
    static readonly Report.Ran Ran = new(0, Rig.Provider, null, "asked", null);

    static Session WithOldResult(string result, int thoughtTokens = 0)
    {
        var act = new ActId(1, 1, "a");
        return Rig.Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build")),
            new SessionFact.TurnStarted("s", 1, 1, 1),
            new SessionFact.ActIntended("s", act, ActClass.Other, null, "read", Catch.Seen),
            new SessionFact.ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, result)),
            new SessionFact.Entered("s", new(3, Entry.Thought, "idea", Tokens: thoughtTokens)),
            new SessionFact.TurnEnded("s", 1, 1, Ran, "yielded"),
            new SessionFact.Entered("s", new(4, Entry.Message, "next", From: Person)),
            new SessionFact.TurnStarted("s", 1, 2, 4), new SessionFact.TurnRan("s", 1, 2, Ran));
    }

    [Theory]
    [InlineData(Seeding.Plain, "道衍", 30, true)]
    [InlineData(Seeding.Plain, "ab", 20, false)]
    [InlineData(Seeding.Native, "ab", 60, true)]
    public void A_head_and_the_place_of_the_whole_must_save_tokens_in_the_seed(Seeding seeding, string text, int times, bool shorter)
    {
        var budget = WindowLimit with { Seeding = seeding, Head = 2 };
        var session = Session.Fold(WithOldResult(string.Concat(Enumerable.Repeat(text, times))), new SessionFact.Filled("s", 1, new(2, 450, 32_000, "asked")));
        var plan = budget.Plan(session);
        Assert.Equal(shorter, plan.Trims.Any(t => t.Step == "heads"));
    }

    [Fact]
    public void A_small_offer_cannot_hide_pressure_from_a_larger_missed_message()
    {
        var session = Rig.Fold(WithOldResult(new string('r', 1200)),
            new SessionFact.Entered("s", new(5, Entry.Message, "small", From: Person), 2),
            new SessionFact.Entered("s", new(6, Entry.Message, new string('m', 900), From: Person), 2),
            new SessionFact.Deferred("s", 6));
        var plan = WindowLimit.Plan(session);
        Assert.Equal(225, Assert.Single(plan.Trims).Why.Next);
        Assert.Equal([6], Session.Fold(session, new SessionFact.RunClosed("s", 1, "compact", RunCause.Runtime)).Waiting);
    }

    [Fact]
    public void Only_an_explicit_miss_adds_the_offer_to_compaction_pressure()
    {
        var offer = new Entry(5, Entry.Message, new string('m', 800), From: Person);
        var session = Session.Fold(WithOldResult(new string('r', 600), 250), new SessionFact.Entered("s", offer, 2));
        Assert.Equal("heads", Assert.Single(WindowLimit.Plan(session).Trims).Step);
        session = Session.Fold(session, new SessionFact.Deferred("s", offer.N));
        var plan = WindowLimit.Plan(session);
        var trims = plan.Written(session);
        Assert.Equal(["heads", "thoughts"], trims.Select(t => t.Step));
        Assert.All(trims, t => Assert.Equal(200L, t.Why.Next));
        var closed = Rig.Fold(session, [new SessionFact.RunClosed("s", 1, "compact", RunCause.Runtime), .. trims]);
        Assert.Equal(offer.N, Assert.Single(closed.Waiting));
        Assert.True(closed.Assemble().Fill + 200 <= WindowLimit.Limit);
        Assert.Null(plan.Summary);
    }

    [Theory]
    [InlineData("heads")]
    [InlineData("thoughts")]
    [InlineData("summary")]
    public void Compaction_stops_at_the_gap_left_by_a_door_that_missed_its_run(string step)
    {
        var act = new ActId(1, 1, "late");
        var result = step == "heads" ? new string('x', 600) : "late result";
        var session = Rig.Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build")),
            new SessionFact.TurnStarted("s", 1, 1, 1),
            new SessionFact.ActIntended("s", act, ActClass.Door, "inspect", "read", Catch.Decided),
            new SessionFact.TurnEnded("s", 1, 1, Ran, "cut"),
            new SessionFact.RunClosed("s", 1, "lost", RunCause.Lost),
            new SessionFact.RunOpened("s", 2, new(Rig.Provider), null, Opening.Cold, Seeding.Native, [new(1, 1)], 500, 2),
            new SessionFact.Entered("s", new(2, Entry.Continue, "continue")),
            new SessionFact.TurnStarted("s", 2, 2, 2),
            new SessionFact.ActEnded("s", act, ActEnd.Done, new(3, Entry.ActResult, result)),
            new SessionFact.Entered("s", new(4, step == "thoughts" ? Entry.Thought : Entry.Said, "later")),
            new SessionFact.TurnEnded("s", 2, 2, Ran, "yielded"),
            new SessionFact.Entered("s", new(5, Entry.Message, "more", From: Person)),
            new SessionFact.TurnStarted("s", 2, 3, 5),
            new SessionFact.TurnRan("s", 2, 3, Ran), new SessionFact.Filled("s", 2, new(3, 450, 32_000, "asked")));

        var (changes, summary) = WindowLimit.Plan(session);
        Assert.Empty(changes);
        Assert.Equal(new EntrySpan(2, 2), Assert.Single(summary!.Source));
    }

    [Theory]
    [InlineData(Session.HelperStart)]
    [InlineData(Session.Ask)]
    public void Open_helpers_and_questions_protect_their_results_from_a_summary(string door)
    {
        var act = new ActId(1, 1, "a");
        const string ask = """{"text":"ready?","role":"reviewer","deadline":"2030-01-01T00:00:00Z"}""";
        var s = Rig.Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build")),
            new SessionFact.TurnStarted("s", 1, 1, 1),
            new SessionFact.ActIntended("s", act, ActClass.Door, door, ask, Catch.Decided),
            door == Session.Ask ? new SessionFact.ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, "9"), 9)
                : new SessionFact.Requested("child", "builder", new(), "work", "review", null, new("s", act)),
            new SessionFact.Entered("s", new(3, Entry.Said, "old")),
            new SessionFact.TurnEnded("s", 1, 1, Ran, "yielded"),
            new SessionFact.Entered("s", new(4, Entry.Message, "next", From: "session:9")),
            new SessionFact.TurnStarted("s", 1, 2, 4),
            new SessionFact.TurnRan("s", 1, 2, Ran), new SessionFact.Filled("s", 1, new(2, 450, 32_000, "asked")));
        var plan = WindowLimit.Plan(s);
        Assert.Equal(new EntrySpan(3, 3), Assert.Single(plan.Summary!.Source));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_live_overflow_fails_work_but_waits_for_an_open_hand_back(bool handingBack)
    {
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Fill(490, 32_000);
        var say = await rig.Call(Say, id, new string('m', 120));
        if (handingBack) driver.Current.Report(new Report.ActProposed(new(1, 1, "done"), ActClass.Door, Session.HandBack, "built"));
        driver.Current.End("yielded");
        var read = await Next(rig, id, say.Reply!.Seq);
        Assert.Equal(Closed, read[^1].Message.Kind);
        Assert.Contains("limit", Rig.Body(read[^1])["failed"]?.ToString());
        if (handingBack)
            Assert.Contains(read.Where(Rig.Written(Entered, id)), m => Rig.Body(m)["entry"]!["text"]!.ToString() == "built");
    }

    // Three turns leave nothing old enough for an ordinary compaction, and so does a first one. The provider's refusal reaches into them.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task A_context_the_provider_refused_is_summarised_and_the_same_cast_goes_on_with_the_turn(int turns)
    {
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        for (var turn = 2; turn <= turns; turn++) await Queue(rig, id, driver, $"turn {turn}");
        driver.Current.Text("old", 200);
        driver.Current.End("overflow");
        var refused = (await rig.Until(m => Rig.Written(TurnEnded, id)(m) && Rig.Body(m)["reason"]!.ToString() == "overflow"))[^1];

        var summary = (await Next(rig, id, refused.Seq))[^1];
        Assert.True(summary.Message.Kind == TurnRan, summary.Message.Body);
        Assert.Equal(Entry.Summarise, driver.Turns.Last().Input.Kind);
        driver.Current.Text("recap", 5);
        driver.Current.End("yielded");
        var next = (await Next(rig, id, summary.Seq))[^1];

        Assert.True(next.Message.Kind == TurnRan, next.Message.Body);
        Assert.Equal(Entry.Continue, driver.Turns.Last().Input.Kind);
        var window = driver.Starts.Last().Window.Select(e => e.Text).ToArray();
        Assert.Contains("recap", window);
        Assert.DoesNotContain("old", window);
        Assert.DoesNotContain(rig.Record(), m => Rig.Written(Moved, id)(m) || Rig.Became(id, SessionState.WaitingOnPerson)(m));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_refused_context_with_nothing_to_shorten_goes_only_to_a_cast_with_more_room(bool roomier)
    {
        var other = new Scripted("second", new TaskCompletionSource().Task);
        var settings = $$"""
            { "version": 1, "defaults": { "cast": { "provider": "scripted", "model": "asked",
              "next": [{ "provider": "second", "model": "{{(roomier ? "model-that-ran" : "asked")}}" }] } }, "roles": { "builder": {} } }
            """;
        await using var rig = await Rig.Open(settings, Budget, driver, other);
        var id = await rig.Running();
        driver.Current.End("overflow");
        if (!roomier)
        {
            await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
            Assert.Empty(other.Starts);
            return;
        }
        Assert.Equal("overflow", Rig.Body(await WaitFixture.Decision(rig, id, Moved))["failed"]!.ToString());
        await rig.Ran(id, 2);
        Assert.Equal(Entry.Continue, Assert.Single(other.Turns).Input.Kind);
        Assert.Single(driver.Starts);
    }

    [Fact]
    public void A_cast_that_goes_on_refusing_the_context_is_given_up_after_the_third_time()
    {
        var s = Rig.Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build", Tokens: 300)), new SessionFact.TurnStarted("s", 1, 1, 1),
            new SessionFact.Entered("s", new(2, Entry.Said, "old", Tokens: 100)));
        foreach (var turn in Enumerable.Range(1, 3))
        {
            var step = Machine.On(s, null, new Input.FromRun(1, new SessionFact.TurnEnded("s", 1, turn, null, "overflow")), budget: WindowLimit);
            s = step.After(s);
            Assert.Equal(turn < 3 ? SessionState.Starting : SessionState.WaitingOnPerson, s.State);
            Assert.Equal(turn == 3, step.Stranded is not null);
            // The summary in between shortened nothing.
            if (turn < 3)
                s = Rig.Fold(s, new SessionFact.TurnStarted("s", 1, turn + 1, s.Entries[^1].N), new SessionFact.Became("s", SessionState.Working));
        }
    }

    [Fact]
    public async Task An_old_result_pays_for_the_next_turn_without_losing_the_call_or_the_thought_and_only_the_new_mark_resumes()
    {
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        var act = new ActId(1, 1, "read");
        var output = new string('x', 1600);
        driver.Current.Report(new Report.ActProposed(act, ActClass.Other, null, "inspect"));
        driver.Current.Report(new Report.ActDone(act, output));
        driver.Current.Thought("idea");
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
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Thought("old", 370);
        await Queue(rig, id, driver, "second");
        driver.Current.Thought("recent");
        await Queue(rig, id, driver, "third");
        await rig.Yield(id, driver.Current);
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
        string old = new('a', 1250), later = new('b', 500);
        driver.Current.Text(old);
        driver.Current.Report(new Report.ActProposed(new(1, 1, "lost"), ActClass.Other, null, "inspect"));
        await Queue(rig, id, driver, "second");
        driver.Current.Text(later);
        await Queue(rig, id, driver, "third");
        var queued = new string('z', 800);
        var summary = (await Queue(rig, id, driver, queued))[^1];

        var start = Assert.Single(driver.Starts.Skip(1));
        Assert.Equal(driver.Starts.First().Cast, start.Cast);
        Assert.Empty(start.Doors);
        Assert.Equal($"[text]\n{old}", start.Plain);
        driver.Current.Report(driver.Ran with { Turn = 4, Model = "actual" });
        driver.Current.Text("recap");
        driver.Current.End("yielded");
        var resumed = await Next(rig, id, (await rig.Until(Rig.Written(TurnEnded, id), summary.Seq))[^1].Seq);

        var next = driver.Starts.Last();
        Assert.Null(next.Mark);
        Assert.Contains("[summary]\nrecap", next.Plain);
        Assert.DoesNotContain(old, next.Plain);
        Assert.Contains(SessionFact.CutOff.Unknown, next.Plain);
        Assert.Equal(queued, driver.Turns.Last().Input.Text);
        var end = Assert.Single(resumed, m => Rig.Written(TurnEnded, id)(m) && Rig.Body(m)["run"]!.GetValue<int>() == start.Run);
        Assert.Equal("actual", Rig.Body(end)["ran"]!["model"]!.GetValue<string>());
        Assert.Equal("actual", (await View(rig, id))["compactions"]![0]!["ran"]!["model"]!.GetValue<string>());

        driver.Current.Fill(450, 32_000);
        await Queue(rig, id, driver, "fifth");
        Assert.Equal($"[message]\nsecond\n\n[text]\n{later}", driver.Starts.Last().Plain);
    }

    // Fill the window, queue a message, and let the summary it needs end before that message's turn. What the summary read.
    static async Task<string> Summarised(Rig rig, string id, Scripted driver, string input, string recap)
    {
        driver.Current.Fill(450, 32_000);
        var asked = (await Queue(rig, id, driver, input))[^1];
        Assert.Equal(Entry.Summarise, driver.Turns.Last().Input.Kind);
        var read = driver.Starts.Last().Plain!;
        driver.Current.Text(recap);
        driver.Current.End("yielded");
        await Next(rig, id, (await rig.Until(Rig.Written(TurnEnded, id), asked.Seq))[^1].Seq);
        return read;
    }

    // The incident: after a summary, the first request still stood whole while everything the person had since said about it came
    // back as an agent's account of it. The person's words, and the question a short one answers, are not the summary's to retell.
    [Fact]
    public async Task What_the_person_said_and_what_it_answered_stand_word_for_word_after_every_summary()
    {
        const string Change = "Use the small hall.", Question = "Red or blue?", Short = "The second.", Passed = "Only if it rains.";
        string first = new('a', 600), second = new('b', 600);
        var driver = Held(plain: true);
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Text(first);
        await Queue(rig, id, driver, Change);
        driver.Current.Text(Question);
        await Queue(rig, id, driver, Short);
        driver.Current.Text(second);
        // The person's change to the task, brought by the service that keeps it.
        await rig.Work.CallAsync(new Message(Say, id)
            { Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = Passed, Attrs = Attrs.None.With("author", Person) }).WaitAsync(Patience.Token);
        driver.Current.End("yielded");
        await rig.Ran(id, 4);

        Assert.Contains(Change, await Summarised(rig, id, driver, "third", "recap one"));
        var words = $"[message]\n{Change}\n\n[text]\n{Question}\n\n[message]\n{Short}";
        Assert.Contains($"[summary]\nrecap one\n\n{words}", driver.Starts.Last().Plain);
        Assert.DoesNotContain(first, driver.Starts.Last().Plain);

        await Queue(rig, id, driver, "fourth");
        await Summarised(rig, id, driver, "fifth", "recap two");
        var after = driver.Starts.Last().Plain!;
        // Each summary stands where the work it tells of stood: after the words that came before it.
        Assert.Contains($"{words}\n\n[summary]\nrecap two\n\n[message]\n[from person, passed on by service:work]\n{Passed}", after);
        foreach (var gone in new[] { "recap one", second }) Assert.DoesNotContain(gone, after);
    }

    // At rest, and far below the point where it would happen by itself. A summary that fails costs nothing, and the same act is there again.
    [Fact]
    public async Task The_person_makes_room_between_turns_tries_again_after_a_failure_and_goes_on_from_the_last_question()
    {
        const string Change = "Use the small hall.", Question = "Red or blue?";
        string first = new('a', 1200);
        var driver = Held(plain: true);
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        driver.Current.Text(first);
        await Queue(rig, id, driver, Change);
        await rig.Yield(id, driver.Current, Question);

        async Task<(JsonNode Ended, string Read)> Ask(string recap, string end)
        {
            var asked = (await rig.Call(RuntimeProtocol.Compact, id)).Reply!;
            Assert.Equal(CarriedOut, asked.Message.Kind);
            await Next(rig, id, asked.Seq);
            Assert.Equal(Entry.Summarise, driver.Turns.Last().Input.Kind);
            Assert.Equal(Refused, (await rig.Call(RuntimeProtocol.Compact, id)).Reply!.Message.Kind);
            var read = driver.Starts.Last().Plain!;
            driver.Current.Text(recap);
            driver.Current.End(end);
            var told = await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson), asked.Seq);
            return (Rig.Body(Assert.Single(told, m => m.Seq > asked.Seq && Rig.Written(CompactEnded, id)(m))), read);
        }

        var (failed, _) = await Ask("cut short", "providerFailed");
        Assert.NotNull(failed["failed"]);
        Assert.Equal(failed["before"]!.GetValue<long>(), failed["after"]!.GetValue<long>());
        Assert.Contains(first, driver.Starts.Last().Plain);

        var (made, source) = await Ask("recap", "yielded");
        Assert.Null(made["failed"]);
        Assert.InRange(made["after"]!.GetValue<long>(), 1, made["before"]!.GetValue<long>() - 250);
        Assert.Contains(first, source);

        var nothing = (await rig.Call(RuntimeProtocol.Compact, id)).Reply!.Message;
        Assert.Equal((Refused, "nothing"), (nothing.Kind, (nothing.Attrs["compact"] as Value.Text)?.V));

        var starts = driver.Starts.Count();
        var said = (await rig.Call(Say, id, "Red.")).Reply!;
        await Next(rig, id, said.Seq);
        Assert.Equal((starts, "Red."), (driver.Starts.Count(), driver.Turns.Last().Input.Text));
        var goesOn = driver.Starts.Last().Plain!;
        Assert.DoesNotContain(first, goesOn);
        foreach (var kept in new[] { "build", "recap", Change, Question }) Assert.Contains(kept, goesOn);
    }

    [Fact]
    public async Task Words_too_long_to_keep_are_summarised_and_the_person_s_shorter_ones_still_stand()
    {
        const string Change = "Use the small hall.";
        var pasted = new string('z', 1000);
        var driver = Held(plain: true);
        await using var rig = await Rig.Open(Budget, driver);
        var id = await Begin(rig);
        await Queue(rig, id, driver, Change);
        await Queue(rig, id, driver, pasted);
        await Queue(rig, id, driver, "third");
        await Queue(rig, id, driver, "fourth");
        Assert.Contains(pasted, await Summarised(rig, id, driver, "fifth", "recap"));
        Assert.Contains($"[message]\n{Change}\n\n[summary]\nrecap", driver.Starts.Last().Plain);
        Assert.DoesNotContain(pasted, driver.Starts.Last().Plain);
    }

    // Four short messages and nothing else to shorten. They stay while the window has room, and give way before the session would fail.
    [Theory]
    [InlineData(100, null)]
    [InlineData(150, 4)]
    public void The_person_s_words_give_way_only_when_the_window_would_pass_its_limit(int next, int? through)
    {
        var s = Rig.Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build", Tokens: 300)), new SessionFact.TurnStarted("s", 1, 1, 1));
        foreach (var n in Enumerable.Range(2, 4))
            s = Rig.Fold(s, new SessionFact.TurnEnded("s", 1, n - 1, Ran, "yielded"),
                new SessionFact.Entered("s", new(n, Entry.Message, $"words {n}", Tokens: 20, From: Person)), new SessionFact.TurnStarted("s", 1, n, n));
        s = Rig.Fold(s, new SessionFact.TurnEnded("s", 1, 5, Ran, "yielded"),
            new SessionFact.Entered("s", new(6, Entry.Message, "next", Tokens: next, From: Person)));
        var (changes, summary) = WindowLimit.Plan(s);
        Assert.Empty(changes);
        Assert.Equal(through is { } last ? new EntrySpan(2, last) : null, summary?.Source.Single());
        if (summary is null) return;
        s = Rig.Fold(s, new SessionFact.RunClosed("s", 1, "compaction", RunCause.Runtime),
            new SessionFact.RunOpened("s", 2, new("recap"), null, Opening.Cold, Seeding.Native, summary.Source, 500, 5) { Summary = summary.Why },
            new SessionFact.Entered("s", new(7, Entry.Summarise, "summarise")), new SessionFact.TurnStarted("s", 2, 6, 7),
            new SessionFact.Entered("s", new(8, Entry.Summary, "recap")));
        Assert.Equal(new EntrySpan(2, 4, 8), WindowLimit.Finish(s, s.Runs[^1], new("s", 2, 6, Ran, "yielded")).Dropped.Single());
    }

    static Session Summarising(Session work, string text) => Rig.Fold(work,
        new SessionFact.TurnEnded("s", 1, 2, Ran, "yielded"), new SessionFact.RunClosed("s", 1, "compaction", RunCause.Runtime),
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
        Assert.Null(after.Limits.Wait);
        Assert.Equal(("recap", true), (after.Limits.Current!.Provider, after.Limits.Current.Summary));
        var opening = new SessionFact.RunOpened("s", 3, new(provider, Account: account), null, Opening.Cold, Seeding.Native, [], 500, 5);
        var work = Limit.From(after.Limits.Current, null, opening).End(false);
        Assert.Equal((attempts, provider, false), (work.Attempts, work.Provider, work.Summary));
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
        var trim = WindowLimit.Finish(session, session.Runs[^1], new("s", 2, 3, confirmed ? Ran : null, reason));
        if (failure is null) Assert.Null(trim.Failed);
        else Assert.Contains(failure, trim.Failed);
        Assert.Equal(failure is null ? [new EntrySpan(2, 2, 6)] : Array.Empty<EntrySpan>(), trim.Dropped);
    }

    [Theory, ClassData(typeof(Both))]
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
        var closed = (await rig.Until(Rig.Written(RunClosed, id), summary))[^1];
        Assert.True(closed.Seq < reply.Seq);
        Assert.Null(Rig.Body(closed)["summary"]);
        Assert.Equal("runtime", Rig.Body(closed)["cause"]!.ToString());
        Assert.Equal(CarriedOut, (await rig.Call(Resume, id)).Reply?.Message.Kind);
        await Next(rig, id, reply.Seq);
        Assert.Equal("waiting", driver.Turns.Last().Input.Text);
    }

    static async Task<(string Id, long Ran)> StartSummary(Rig rig, Scripted driver)
    {
        var id = await Begin(rig);
        driver.Current.Text("old", 110);
        await Queue(rig, id, driver, "second");
        await Queue(rig, id, driver, "third");
        driver.Current.Fill(450, 32_000);
        var summary = (await Queue(rig, id, driver, "waiting"))[^1];
        Assert.Equal(Entry.Summarise, driver.Turns.Last().Input.Kind);
        return (id, summary.Seq);
    }

    [Theory]
    [InlineData(false, Scripted.NoExit)]
    [InlineData(true, Scripted.NoExit)]
    [InlineData(false, Scripted.CloseThrows)]
    public async Task Compaction_switches_after_settlement_even_without_a_driver_exit(bool summary, string failure)
    {
        var stall = new TaskCompletionSource().Task;
        var driver = new Scripted(Rig.Provider, stall, summary ? null : failure);
        var recap = new Scripted("recap", stall, summary ? failure : null);
        await using var rig = await Rig.Open(Budget with { CompactionCast = new("recap"), Retain = 1 }, driver, recap);
        var id = await WithHistory(rig, driver, 380);
        driver.Current.Fill(450, 32_000);
        var next = (await Queue(rig, id, driver, "waiting"))[^1];
        if (summary)
        {
            recap.Current.End("yielded");
            next = (await Next(rig, id, next.Seq))[^1];
        }
        Assert.Equal(TurnRan, next.Message.Kind);
        Assert.Equal(summary ? 2 : 1, driver.Starts.Count);
        Assert.Single(recap.Starts);
        Assert.All(rig.Record().Where(Rig.Written(RunClosed, id)), m => Assert.Equal("runtime", Rig.Body(m)["cause"]!.ToString()));
    }

    [Fact]
    public async Task Withdrawing_stop_restarts_the_summary_lookup_in_the_same_life_until_stop_commits()
    {
        await using var rig = await Rig.Open(Budget with { CompactionCast = new("second"), Retain = 1 }, driver);
        var id = await WithHistory(rig, driver, 380);
        await rig.DropConfiguration();
        await rig.Window.DeclareAndJoinAsync("held", [ConfigurationService.Explain, ConfigurationService.Release], 1, Rig.QueueLease);
        driver.Current.Fill(450, 32_000);
        await rig.Call(Say, id, "waiting");
        driver.Current.End("yielded");
        var explain = await rig.Asked(kind: ConfigurationService.Explain);

        var original = rig.Service.LifeOf(id);
        for (var i = 0; i < 2; i++)
        {
            await rig.WithdrawStop(id);
            Assert.True(explain.Ended.IsCancellationRequested);
            await rig.Window.Acknowledge(explain.Receipt);
            explain = await rig.Asked(ConfigurationService.Explain, explain.Message.Seq).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Same(original, rig.Service.LifeOf(id));
        }
        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        Assert.True(explain.Ended.IsCancellationRequested);
        await rig.Window.Acknowledge(explain.Receipt);
        var release = await rig.Asked(kind: ConfigurationService.Release);
        await rig.Window.Acknowledge(release.Receipt, new Message(ConfigurationService.Released, id));
        Assert.DoesNotContain(rig.Record(), Rig.Written(Trimmed, id).Invoke);
        Assert.Single(driver.Starts);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_summary_that_dies_or_stalls_opening_releases_its_place_for_the_original_input(bool dies)
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var recap = new Scripted("recap", launch: dies ? null : new TaskCompletionSource().Task, opened: (_, sink) =>
        {
            if (dies) sink.Report(new Report.RunEnded("died opening"));
            opening.SetResult();
        });
        var budget = Budget with { CompactionCast = new("recap"), Retain = 1 };
        await using var rig = await Rig.Open(budget, driver, recap);
        var id = await WithHistory(rig, driver, 380);
        var input = new string('z', 100);
        var say = await rig.Call(Say, id, input);
        driver.Current.End("yielded");
        await opening.Task.WaitAsync(Patience.Token);
        if (!dies) await rig.Advance(budget.SummaryTimeout);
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
        await using var first = await Rig.Open(Budget, driver);
        var id = await Begin(first);
        driver.Current.Text("old", 380);
        if (trimFirst) driver.Current.Thought("idea");
        await Queue(first, id, driver, "second");
        await Queue(first, id, driver, "third");
        var input = new string('z', length);
        await Queue(first, id, driver, input);
        driver.Current.Text("unfinished");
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
        var recap = new Scripted("recap", acts: [ActClass.Read]);
        var budget = Budget with { Reserve = 15_500, CompactionCast = new("recap", "model-asked") };
        await using var rig = await Rig.Open(budget, driver, recap);
        var id = await Begin(rig);
        driver.Current.Text("old", 300);
        driver.Current.Text("later", 250);
        await Queue(rig, id, driver, "second");
        await Queue(rig, id, driver, "third");
        driver.Current.Fill(15_000, 32_000);
        await rig.Yield(id, driver.Current);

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
        var recap = new Scripted("recap", new TaskCompletionSource().Task);
        var settings = """
            { "version": 1, "defaults": { "cast": { "provider": "scripted" }, "compaction": { "threshold": 60, "retain": 1 } },
              "roles": { "builder": { "compaction": { "cast": { "provider": "recap" } } } } }
            """;
        await using var rig = await Rig.Open(settings, Budget, driver, recap);
        var id = await WithHistory(rig, driver, 240);
        var input = new string('y', overflow ? 1200 : 300);
        var summary = (await Queue(rig, id, driver, input))[^1];
        Assert.Equal(Entry.Summarise, Assert.Single(recap.Turns).Input.Kind);
        if (failure == "interrupted") Assert.Equal(CarriedOut, (await rig.Call(Interrupt, id)).Reply?.Message.Kind);
        else if (failure == "limited")
        {
            recap.Current.End("limited");
            var trimmed = (await rig.Until(Rig.Written(Trimmed, id)))[^1];
            Assert.DoesNotContain(rig.Store.Commits.Single(c => c.Messages.Contains(trimmed)).Messages, m => m.Message.Kind == Waiting);
        }
        else if (overflow) recap.Current.End("providerFailed", Scripted.Fell);
        else await rig.Advance(Budget.SummaryTimeout);
        if (overflow)
        {
            var stopped = (await rig.Until(Rig.Became(id, SessionState.Stopped), summary.Seq))[^1];
            Assert.Contains("limit", Rig.Body(stopped)["why"]?.GetValue<string>());
            var view = await View(rig, id);
            Assert.Contains(failure, Assert.Single(view["compactions"]!.AsArray())!["failed"]?.GetValue<string>());
            return;
        }
        var read = await Next(rig, id, summary.Seq);
        Assert.Contains(failure, Rig.Body(read.Single(Rig.Written(Trimmed, id)))["failed"]?.GetValue<string>());
        Assert.Contains(driver.Starts.Last().Window, e => e.Text == "old");
        Assert.Equal(input, driver.Turns.Last().Input.Text);
        if (failure == "limited")
        {
            var reset = Assert.IsType<AccountUsage.Reset>(rig.Service.Accounts[new("recap", null)].Limit);
            await Queue(rig, id, driver, "next");
            Assert.Single(recap.Turns);
            Assert.Equal("next", driver.Turns.Last().Input.Text);
            rig.Clock.Now = reset.Next;
            await Queue(rig, id, driver, "after reset");
            Assert.Equal(2, recap.Turns.Count);
        }
    }
}
