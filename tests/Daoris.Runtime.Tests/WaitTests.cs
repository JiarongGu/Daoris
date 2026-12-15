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

    static long Consumer(Rig rig, string id) => Rig.Body(rig.Record().Last(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>();

    static readonly string Accounts = Settings.Replace("\"version\": 1", $"\"version\":1,\"accounts\":{Rig.Accounts}");

    static void Limit(Scripted driver, DateTimeOffset until, string? family = null)
    {
        driver.Current.Report(new Report.LimitHit(Resets: until, Family: family));
        driver.Current.Report(new Report.TurnEnded("limited"));
    }

    static async Task<Stored> Decision(Rig rig, string id, string expected, long after = 0)
    {
        var decision = (await rig.Until(m => m.Message.Subject == id && m.Seq > after && m.Message.Kind is Moved or Waiting or Closed))[^1];
        Assert.True(expected == decision.Message.Kind, decision.Message.Body);
        return decision;
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Moved)]
    [InlineData(RunClosed)]
    [InlineData(Opened)]
    public async Task An_account_move_commits_once_and_reopens_cold_even_across_a_restart(string? cut)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, resumes: true);
        await using var rig = await Rig.Open(Accounts, drivers: driver);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        var original = Consumer(rig, id);
        if (cut is not null) rig.Store.Wrote = m => { if (Rig.Written(cut, id)(m)) _ = rig.DropRuntime(); };
        driver.Current.Report(new Report.Text("progress"));
        Limit(driver, rig.Clock.Now.AddHours(1));
        var moved = await Decision(rig, id, Moved);
        var unit = Assert.Single(rig.Store.Commits, c => c.Messages.Contains(moved));
        Assert.Contains(unit.Messages, Rig.Written(TurnEnded, id).Invoke);
        if (cut is not null) await rig.RuntimeEnded;
        rig.Store.Wrote = null;
        var edited = Accounts.Replace("""{ "name": "day",""", """{ "name": "new", "env": { "WORK_HOME": "/new" } }, { "name": "day",""");
        await using var again = cut is null ? null : await rig.Restart(machine: edited);
        var active = again ?? rig;
        await active.Ran(id, 2);
        var record = active.Record();
        var move = Rig.Body(Assert.Single(record, Rig.Written(Moved, id).Invoke));
        Assert.Equal(("day", "spare", "account"), (move["from"]!["account"]!.ToString(), move["to"]!["account"]!.ToString(), move["why"]!.ToString()));
        var start = driver.Starts.Last();
        Assert.Null(start.Mark);
        Assert.Equal(["", "build", "progress"], start.Window.Select(e => e.Text));
        Assert.Equal(("spare", "/spare", Entry.Continue), (start.Cast.Account, start.Env["WORK_HOME"], driver.Turns.Last().Input.Kind));
        var prepare = record.Last(m => m.Message.Kind == ConfigurationService.Prepare);
        Assert.Equal(Value.List("day"), prepare.Message.Attrs["except"]);
        Assert.True(record.Single(Rig.Written(RunClosed, id)).Seq < prepare.Seq);
        if (cut is null)
        {
            Assert.Equal(original, Consumer(active, id));
            Assert.Equal(Value.Of("spare"), active.Store.Load().Consumers.Single(c => c.Id == original).Attrs["account"]);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task A_new_session_can_start_on_a_spent_account_and_the_earliest_reset_wakes_the_right_account(bool firstResetsFirst, bool waitOnly)
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        var early = rig.Clock.Now.AddHours(1);
        Limit(builder, firstResetsFirst ? early : early.AddHours(1));
        await Decision(rig, id, Moved);
        await rig.Ran(id, 2);
        Limit(builder, firstResetsFirst ? early.AddHours(1) : early);
        var wait = Rig.Body(await Decision(rig, id, Waiting, rig.Record().Single(Rig.Written(Moved, id)).Seq));
        Assert.Equal(early, wait["until"]!.GetValue<DateTimeOffset>());
        var (other, _) = await rig.Start("other");
        await rig.Ran(other, 1);
        Assert.Equal("day", builder.Starts.Last().Cast.Account);
        builder.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(other, SessionState.WaitingOnPerson));
        await using var again = firstResetsFirst ? null : await rig.Restart();
        var active = again ?? rig;
        if (again is not null) await again.Until(Rig.Written(Opened, id));
        var due = early.AddSeconds(5);
        if (waitOnly)
        {
            await Change(active, id, "wait");
            var changed = Assert.Single(active.Store.Commits, c => c.Messages.Any(Rig.Written(LimitChanged, id)));
            var replacement = Rig.Body(Assert.Single(changed.Messages, Rig.Written(Waiting, id).Invoke));
            Assert.Null(replacement["onReset"]);
            Assert.Equal(("spare", early.AddHours(1)), (replacement["account"]!.ToString(), replacement["until"]!.GetValue<DateTimeOffset>()));
            active.Clock.Now = due;
            due = due.AddHours(1);
            Assert.Equal(due, Assert.Single(changed.Messages, Rig.Written(Reset, id).Invoke).Message.Due);
            await active.Window.SendAdmittedAsync(new Message(Direct, id)
            {
                About = Consumer(active, id), Request = true, Deadline = due, Body = "later",
            });
            await active.Clock.UntilWaiting(due, Patience.Token).WaitAsync(TimeSpan.FromSeconds(15));
        }
        active.Clock.Now = due;
        await active.Ran(id, 3);
        Assert.Equal((firstResetsFirst && !waitOnly ? "day" : "spare", Entry.Reset), (builder.Starts.Last().Cast.Account, builder.Turns.Last().Input.Kind));
        Assert.Single(active.Record(), m => Rig.Written(Reset, id)(m) && m.Message.About == Consumer(active, id) && m.Message.Due == due);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("large")]
    public async Task Alternating_accounts_keep_their_own_probe_delays_and_second_limit_floor(string? family)
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        var first = rig.Clock.Now;
        builder.Current.Report(new Report.LimitHit(Family: family));
        builder.Current.Report(new Report.TurnEnded("limited"));
        for (var turn = 2; turn <= 5; turn++)
        {
            var ran = await rig.Ran(id, turn);
            if (turn == 2) rig.Clock.Now += TimeSpan.FromMinutes(1);
            builder.Current.Report(new Report.LimitHit(Resets: turn == 3 && family is not null ? rig.Clock.Now.AddSeconds(1) : null, Family: family));
            builder.Current.Report(new Report.TurnEnded("limited"));
            var wait = Rig.Body(await Decision(rig, id, Waiting, ran.Seq));
            var due = first.AddMinutes(turn < 4 ? 15 : 45).AddMinutes(turn % 2);
            Assert.Equal((turn % 2 == 0 ? "day" : "spare", due), (wait["account"]!.ToString(), wait["next"]!.GetValue<DateTimeOffset>()));
            rig.Clock.Now = due;
        }
    }

    [Fact]
    public async Task A_pending_usage_commit_does_not_delay_another_sessions_submission()
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var (first, _) = await rig.Start("build");
        var (second, _) = await rig.Start("review", role: "reviewer");
        await rig.Ran(first, 1);
        await rig.Ran(second, 1);
        using var release = new ManualResetEventSlim();
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(Rig.Written(Used, first))) return;
            writing.SetResult();
            release.Wait(Patience.Token);
        };
        Task<bool> Usage(string id) => rig.Service.WriteAsync(new([new SessionFact.Used(id, 1, 1, new(1, 2))], []));
        var pending = Usage(first);
        await writing.Task.WaitAsync(Patience.Token);
        var other = Usage(second);
        var marker = rig.Window.SendAdmittedAsync(new Message("marker", second));
        release.Set();
        await Task.WhenAll(pending, other, marker).WaitAsync(Patience.Token);
        Assert.True(rig.Record().Single(Rig.Written(Used, second)).Seq < (await marker).Seq);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(null, false)]
    [InlineData("large", true)]
    [InlineData("large", false)]
    public async Task A_late_fold_preserves_each_turns_usage_and_the_latest_quota_and_limit_or_clear(string? family, bool clearLast)
    {
        await using var rig = await Rig.Open();
        var service = rig.Service;
        long seq = 0;
        foreach (var id in new[] { "hit", "clear" })
        {
            service.Fold(new SessionFact.Requested(id, "builder", new(), "build", null), ++seq);
            service.Fold(new SessionFact.RunOpened(id, 1, new("p", "m"), null, Opening.Cold, Seeding.Native, [], 100, 0), ++seq);
        }
        service.Fold(new SessionFact.AccountUsed("hit", 1, null, new("new")), 9);
        service.Fold(new SessionFact.Used("hit", 1, 1, new(5, 2)), 8);
        service.Fold(new SessionFact.Used("clear", 1, 1, new(4, 1)), 7);
        service.Fold(new SessionFact.Used("hit", 1, 1, new(1, 0)), 6);
        service.Fold(new SessionFact.AccountUsed("clear", 1, null, new("old")), 5);
        service.Fold(new SessionFact.Limited("hit", 1, null, null, family), 10);
        var hit = new SessionFact.TurnEnded("hit", 1, 1, null, "limited") { LimitedAt = rig.Clock.Now };
        var clear = new SessionFact.TurnEnded("clear", 1, 1, new("p", null, "m", null), "yielded");
        service.Fold(clearLast ? clear : hit, 12);
        service.Fold(clearLast ? hit : clear, 11);
        var account = service.Accounts[("p", null)];
        Assert.Equal(clearLast, account.For("m") is null);
        Assert.Equal(("new", new Report.Usage(9, 3)), (account.Quota?.Status, account.Totals));
    }

    [Fact]
    public async Task Concurrent_quota_reports_follow_record_order()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var runs = new Dictionary<string, IRunSink>();
        for (var i = 0; i < 4; i++)
        {
            var (id, _) = await rig.Start("build");
            await rig.Ran(id, 1);
            runs.Add(id, builder.Current);
        }
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        for (var round = 0; round < 12 && !bound.IsCancellationRequested; round++)
        {
            foreach (var (id, run) in runs) run.Report(new Report.Quota(id));
            // Each life answers its verb after folding its preceding report.
            await Task.WhenAll(runs.Keys.Select(id => rig.Call(Say, id, "next")));
            var last = rig.Store.Commits.SelectMany(c => c.Messages).Last(m => m.Message.Kind == AccountUsed);
            Assert.Equal(last.Message.Subject, rig.Service.Accounts[(Rig.Provider, "day")].Quota!.Status);
        }
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("interrupted")]
    [InlineData("stopped")]
    public async Task An_unfinished_turn_keeps_the_accounts_limit_history(string end)
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        var until = rig.Clock.Now.AddHours(1);
        Limit(builder, until);
        await rig.Ran(id, 2);
        var (other, _) = await rig.Start("other");
        await rig.Ran(other, 1);
        if (end == "cut") builder.Current.Report(new Report.RunEnded("lost"));
        else await rig.Call(end == "stopped" ? Stop : Interrupt, other);
        await rig.Until(Rig.Written(TurnEnded, other));
        await using var again = await rig.Restart();
        Assert.Equal(until, again.Service.Accounts[(Rig.Provider, "day")].LimitedUntil);
    }

    [Theory]
    [InlineData("large", "asked", true)]
    [InlineData("large", null, false)]
    [InlineData(null, "asked", false)]
    public async Task Usage_replays_turn_totals_and_a_normal_end_clears_only_matching_limits(string? family, string? model, bool stillLimited)
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        builder.Current.Report(new Report.Usage(4, 1));
        builder.Current.Report(new Report.Usage(12, 3));
        var until = rig.Clock.Now.AddHours(1);
        Limit(builder, until, family);
        await Decision(rig, id, Moved);
        await rig.Ran(id, 2);
        builder.Current.Report(new Report.Usage(5, 2));
        builder.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var (other, _) = await rig.Start("other", new(Rig.Provider, model));
        await rig.Ran(other, 1);
        Assert.Equal("day", builder.Starts.Last().Cast.Account);
        builder.Current.Report(new Report.Usage(9, 4));
        builder.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(other, SessionState.WaitingOnPerson));
        await using var again = await rig.Restart();
        var accounts = again.Service.Accounts;
        var day = accounts[(Rig.Provider, "day")];
        Assert.Equal(new Report.Usage(21, 7), day.Totals);
        Assert.Equal(new Report.Usage(5, 2), accounts[(Rig.Provider, "spare")].Totals);
        Assert.Null(day.LimitedUntil);
        if (stillLimited) Assert.Equal(until, day.Families["large"].Until);
        else Assert.Empty(day.Families);
    }

    [Theory]
    [InlineData("large", "scripted", "spare")]
    [InlineData(null, "second", "night")]
    public async Task A_listed_model_inherits_the_pin_on_its_provider_only(string? family, string provider, string account)
    {
        var settings = Accounts.Replace("\"provider\": \"scripted\"", """
            "provider":"scripted","account":"spare","next":[{"provider":"scripted","account":"day","model":"model-asked"},
              {"provider":"scripted","model":"asked"},{"provider":"second","model":"asked"}]
            """);
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        Limit(builder, rig.Clock.Now.AddHours(1), family);
        var move = Rig.Body(await Decision(rig, id, Moved));
        Assert.Equal(new Cast(provider, "asked", Account: account), move["to"].Deserialize<Cast>(JsonSerializerOptions.Web));
        Assert.Equal(family is not null, move["pinned"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("missing", "asked")]
    [InlineData("bare", "unknown")]
    [InlineData("bare", "small")]
    [InlineData("bare", "model-asked")]
    [InlineData("bare", "model-asked", true)]
    public async Task A_pinned_account_waits_and_a_limit_change_chooses_the_first_runnable_agent(string provider, string model, bool exact = false)
    {
        var settings = Accounts.Replace("\"provider\": \"scripted\"", $$"""
            "provider":"scripted","account":"day","next":[{"provider":"second","account":"off"},
              {"provider":"{{provider}}","model":"{{model}}"},{"provider":"bare","model":"asked"}]
            """).Replace("\"defaults\": {", """ "defaults": { "onLimit":["account","wait"],""");
        var bare = Held("bare");
        var policy = new Policy(4, Rig.Ending);
        await using var rig = await Rig.Open(settings, policy, builder, reviewer, bare);
        var length = exact ? (bare.Describe().Resolve(model)!.Window - policy.Reserve) * 4 : 50_000;
        var (id, _) = await rig.Start(model == "model-asked" ? new string('b', length) : "build");
        await rig.Ran(id, 1);
        Limit(builder, rig.Clock.Now.AddHours(1));
        var wait = await Decision(rig, id, Waiting);
        await Change(rig, id, "account", "agent", "wait");
        var move = Assert.Single(rig.Record(), Rig.Written(Moved, id).Invoke);
        Assert.True(wait.Seq < move.Seq);
        await rig.Ran(id, 2);
        Assert.Equal(new Cast("bare", "asked"), Assert.Single(bare.Starts).Cast);
        Assert.Null(rig.Store.Load().Consumers.Single(c => c.Id == Consumer(rig, id)).Attrs["account"]);
    }

    [Fact]
    public async Task A_refused_explain_skips_the_candidate_and_commits_the_limit()
    {
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = ConfigurationService.Explain }, Accounts, null, [builder]);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        Limit(builder, rig.Clock.Now.AddHours(1));
        await Decision(rig, id, Waiting);
        Assert.Equal("limited", Rig.Body(Assert.Single(rig.Record(), Rig.Written(TurnEnded, id).Invoke))["reason"]!.ToString());
    }

    static async Task Change(Rig rig, string id, params string[] steps)
    {
        var change = new Message(ChangeLimit, id)
        {
            Request = true, Deadline = rig.Clock.Now + Rig.Ending, Attrs = Attrs.None.With("onLimit", Value.List(steps)),
        };
        Assert.Equal(CarriedOut, (await rig.Window.CallAsync(change).WaitAsync(Patience.Token)).Reply!.Message.Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Permitting_an_agent_while_waiting_wakes_the_reader_for_a_move_now_or_at_reset(bool immediate)
    {
        var settings = Accounts.Replace("\"provider\": \"scripted\"", """ "provider":"scripted","next":[{"provider":"second"}] """)
            .Replace("\"defaults\": {", """ "defaults": { "onLimit":["wait"],""");
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var early = rig.Clock.Now.AddMinutes(30);
        if (!immediate)
        {
            var (other, _) = await rig.Start("review", role: "reviewer");
            await rig.Ran(other, 1);
            Limit(reviewer, early);
            await Decision(rig, other, Waiting);
        }
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        Limit(builder, early.AddHours(1));
        await Park(rig, id);
        await rig.Window.SendAdmittedAsync(new Message(Direct, id)
        {
            About = Consumer(rig, id), Request = true, Deadline = early, Body = "next question",
        });
        await rig.Clock.UntilWaiting(early.AddHours(1).AddSeconds(5), Patience.Token);
        await Change(rig, id, "agent", "wait");
        var unit = Assert.Single(rig.Store.Commits, c => c.Messages.Any(Rig.Written(LimitChanged, id)));
        if (immediate)
        {
            await rig.Ran(id, 2);
            reviewer.Current.Report(new Report.TurnEnded("yielded"));
            await rig.Ran(id, 3).WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal("next question", reviewer.Turns.Last().Input.Text);
            return;
        }
        Assert.Equal(early.AddSeconds(5), Assert.Single(unit.Messages, Rig.Written(Reset, id).Invoke).Message.Due);
        rig.Clock.Now = early.AddSeconds(5);
        await rig.Ran(id, 2);
        Assert.Equal("night", Rig.Body(Assert.Single(rig.Record(), Rig.Written(Moved, id).Invoke))["to"]!["account"]!.ToString());
    }

    [Theory]
    [InlineData(Role)]
    [InlineData(Direct)]
    public async Task A_move_to_the_next_agent_keeps_the_started_question_and_answers_it_once(string kind)
    {
        var settings = Accounts.Replace("\"provider\": \"second\"", """
            "provider":"second","next":[{"provider":"third","model":"asked"}]
            """);
        var third = Held("third");
        await using var rig = await Rig.Open(settings, null, builder, reviewer, third);
        var (id, q, target) = await Reviewing(rig, kind);
        var consumer = Consumer(rig, target);
        Limit(reviewer, rig.Clock.Now.AddHours(1));
        Assert.Equal("agent", Rig.Body(await Decision(rig, target, Moved))["why"]!.ToString());
        await rig.Ran(target, 3);
        Assert.Equal(consumer, Consumer(rig, target));
        Assert.Equal(Value.Of("third"), rig.Store.Load().Consumers.Single(c => c.Id == consumer).Attrs["provider"]);
        Assert.Contains(Assert.Single(third.Starts).Window, e => e.Kind == Entry.Question);
        await rig.PastLease(target, kind == Role ? Rig.QueueLease : Rig.DirectLease);
        third.Current.Report(new Report.Text("checked"));
        third.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Ran(id, 2);
        Assert.Equal($"Answer to {q}\nchecked", builder.Turns.Last().Input.Text);
        var record = rig.Record();
        Assert.Single(record, Rig.Written(QuestionSent, id).Invoke);
        Assert.Single(record, Rig.Written(Answered, id).Invoke);
        Assert.Equal(Assert.Single(record, m => m.Message.Kind == kind).Seq, Assert.Single(record, m => m.Message.Kind == WorkAnswer).Message.Re);
    }

    async Task<string> Reviewer(Rig rig)
    {
        var (id, _) = await rig.Start("review", role: "reviewer");
        await rig.Ran(id, 1);
        reviewer.Current.Report(new Report.TurnEnded("yielded"));
        return id;
    }

    async Task<(string Id, long Question, string Target)> Reviewing(Rig rig, string kind = Role)
    {
        var target = await Reviewer(rig);
        var (id, q) = await Ask(rig, rig.Clock.Now + Rig.Ending, kind == Direct ? target : null);
        await rig.Ran(target, 2);
        return (id, q, target);
    }

    void Checked()
    {
        reviewer.Current.Report(new Report.Text("checked"));
        reviewer.Current.Report(new Report.TurnEnded("yielded"));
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
        var door = Assert.Single(rig.Record(), Rig.Written(RuntimeService.Ask, id).Invoke);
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
        reviewer.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Ran(review, 2);
        var work = rig.Record().Single(m => m.Message.Kind == (direct ? Direct : Role));
        Assert.Equal((Consumer(rig, id), q), (work.From, work.Message.Re));
        Assert.Equal("what changed?", reviewer.Turns.Last().Input.Text);
        await rig.PastLease(review, direct ? Rig.DirectLease : Rig.QueueLease);
        reviewer.Current.Report(new Report.Text("draft"));
        reviewer.Current.Report(new Report.Text("a new test"));
        reviewer.Current.Report(new Report.Thought("private"));
        reviewer.Current.Report(new Report.TurnEnded("yielded"));
        var answer = (await rig.Until(Rig.Written(Answered, id)))[^1];
        Assert.Equal(q, answer.Message.Re);
        builder.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Ran(id, 3);
        Assert.Equal(["build", "keep building", $"Answer to {q}\na new test"], builder.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task A_say_wins_the_idle_read_and_work_about_that_session_times_out_while_it_is_busy()
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var target = await Reviewer(rig);
        await rig.Until(Rig.Became(target, SessionState.WaitingOnPerson));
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
            builder.Current.Report(new Report.TurnEnded("yielded"));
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

    static async Task Park(Rig rig, string id, DateTimeOffset? expected = null)
    {
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Interrupt, id);
        if (expected is { } due) Assert.Equal(due, rig.Clock.NextDue);
        rig.Clock.Now += rig.Park;
        await rig.Until(Rig.Written(RunClosed, id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Parking_gives_the_place_to_the_next_session_and_a_message_or_reset_reopens_from_the_mark(bool reset)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, handsBack: false, resumes: true);
        var policy = new Policy(1, Rig.Ending) { Park = Rig.Ending * 3 };
        await using var rig = await Rig.Open(policy, driver, new Scripted("short"));
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        var until = rig.Clock.Now + policy.Park + Rig.Ending;
        if (reset) driver.Current.Report(new Report.LimitHit(Resets: until));
        driver.Current.Report(new Report.TurnEnded(reset ? "limited" : "yielded"));
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var (other, _) = await rig.Start("short", new("short"));
        await rig.Until(Rig.Became(other, SessionState.Queued));
        await Park(rig, id, rig.Clock.Now + policy.Park);
        await rig.Until(Rig.Became(other, SessionState.Done));
        Assert.True(driver.Disposed.Task.IsCompleted);
        if (reset)
        {
            var unit = Assert.Single(rig.Store.Commits, c => c.Messages.Any(Rig.Written(TurnEnded, id)));
            var timer = Assert.Single(unit.Messages, Rig.Written(Reset, id).Invoke);
            var wait = Rig.Body(Assert.Single(unit.Messages, Rig.Written(Waiting, id).Invoke));
            Assert.Equal(("limit", until, false), (wait["reason"]!.ToString(), wait["until"]!.GetValue<DateTimeOffset>(), wait["probe"]!.GetValue<bool>()));
            var due = until.AddSeconds(5);
            Assert.Equal((Consumer(rig, id), due), (timer.Message.About, timer.Message.Due));
            Assert.Equal(due, wait["next"]!.GetValue<DateTimeOffset>());
            Assert.Equal((1, 1), (Rig.Body(timer)["run"]!.GetValue<int>(), Rig.Body(timer)["turn"]!.GetValue<int>()));
            await rig.Window.SendAdmittedAsync(new Message(Reset, id) { About = timer.Message.About, Body = """{"run":1,"turn":0,"text":"old"}""" });
            rig.Clock.Now = due;
        }
        else await rig.Call(Say, id, "ready");
        var ran = await rig.Ran(id, 2);
        Assert.Equal("mark", driver.Starts.Last().Mark);
        Assert.Equal(reset ? (Entry.Reset, "continue") : (Entry.Message, "ready"), (driver.Turns.Last().Input.Kind, driver.Turns.Last().Input.Text));
        Assert.Equal(rig.Clock.Now, ran.At);
        Assert.Single(await rig.Until(m => m.Seq == ran.Seq), Rig.Written(Opened, id).Invoke);
    }

    [Fact]
    public async Task Cutting_the_limited_end_leaves_neither_wait_nor_wake()
    {
        await using var rig = await Rig.Open(drivers: builder);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        Changes? cut = null;
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(Rig.Written(TurnEnded, id))) return;
            cut = changes;
            _ = rig.DropRuntime();
            throw new IOException("cut");
        };
        builder.Current.Report(new Report.TurnEnded("limited"));
        await rig.RuntimeEnded;
        Assert.Single(cut!.Messages, Rig.Written(Reset, id).Invoke);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is TurnEnded or Waiting or Reset);
    }

    [Fact]
    public async Task An_unknown_limit_wakes_once_at_the_recorded_probe_even_when_the_provider_exits()
    {
        await using var rig = await Rig.Open(drivers: builder);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        builder.Current.Report(new Report.LimitHit("day"));
        builder.Current.Report(new Report.TurnEnded("limited"));
        builder.Current.Report(new Report.RunEnded("exit", 1));
        await rig.Until(Rig.Written(RunClosed, id));
        var record = rig.Record();
        Assert.DoesNotContain(record, Rig.Written(Closed, id).Invoke);
        var wait = Rig.Body(Assert.Single(record, Rig.Written(Waiting, id).Invoke));
        Assert.Equal((1, true, "day"), (wait["attempt"]!.GetValue<int>(), wait["probe"]!.GetValue<bool>(), wait["account"]!.ToString()));
        var due = wait["next"]!.GetValue<DateTimeOffset>();
        Assert.Equal(due, Assert.Single(record, Rig.Written(Reset, id).Invoke).Message.Due);
        rig.Clock.Now = due.AddTicks(-1);
        await rig.Call(Context, id);
        Assert.Single(builder.Turns);
        rig.Clock.Now = due;
        Assert.Equal((due, Entry.Reset), ((await rig.Ran(id, 2)).At, builder.Turns.Last().Input.Kind));
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData("large", 15)]
    public async Task Restart_rearms_only_the_unspent_wait_and_only_a_probe_of_the_same_scope_doubles(string? family, int minutes)
    {
        var settings = $$$"""{"version":1,"accounts":{{{Rig.Accounts}}},"defaults":{"cast":{"provider":"scripted"},"onLimit":["stop"]}}""";
        await using var rig = await Rig.Open(settings, drivers: builder);
        var (prior, _) = await rig.Start("prior");
        await rig.Ran(prior, 1);
        builder.Current.Report(new Report.TurnEnded("limited"));
        await rig.Until(Rig.Became(prior, SessionState.Stopped));
        var start = rig.Starting("build");
        var id = (await rig.Window.CallAsync(start with { Attrs = start.Attrs.With("onLimit", Value.List("wait")) }).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Ran(id, 1);
        builder.Current.Report(new Report.LimitHit(Family: family));
        builder.Current.Report(new Report.TurnEnded("limited"));
        await rig.Until(Rig.Written(TurnEnded, id));
        Assert.Equal("day", Rig.Body(Assert.Single(rig.Record(), Rig.Written(Waiting, id).Invoke))["account"]!.ToString());
        var original = Assert.Single(rig.Record(), Rig.Written(Reset, id).Invoke).Message;
        rig.Clock.Now += Rig.Ending;
        await using var again = await rig.Restart();
        await again.Until(Rig.Written(Opened, id));
        var copy = Assert.Single(again.Record(), m => m.Message.Kind == Reset && m.Message.About != original.About);
        Assert.Equal(original with { About = Consumer(again, id) }, copy.Message);
        again.Clock.Now = original.Due!.Value;
        Assert.Equal(original.Due, (await again.Ran(id, 2)).At);
        builder.Current.Report(new Report.TurnEnded("limited"));
        await again.Until(Rig.Written(TurnEnded, id));
        Assert.Equal(2, again.Record().Count(Rig.Written(Waiting, id)));
        Assert.Equal(again.Clock.Now.AddMinutes(minutes), again.Record().Last(Rig.Written(Reset, id)).Message.Due);
        var change = new Message(ChangeLimit, id) { Request = true, Deadline = again.Clock.Now + Rig.Ending };
        Assert.Equal(Refused, (await again.Window.CallAsync(change with { Attrs = Attrs.None.With("onLimit", Value.List()) }).WaitAsync(Patience.Token)).Reply?.Message.Kind);
        Assert.Equal(CarriedOut, (await again.Window.CallAsync(change with { Attrs = Attrs.None.With("onLimit", Value.List("stop")) }).WaitAsync(Patience.Token)).Reply?.Message.Kind);
        await again.Until(Rig.Became(id, SessionState.Stopped));
        Assert.Equal(3, builder.Turns.Count);
    }

    [Fact]
    public async Task A_reset_already_queued_for_admission_survives_restart_without_another_timer()
    {
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending), builder, reviewer);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        builder.Current.Report(new Report.TurnEnded("limited"));
        await Park(rig, id);
        var (busy, _) = await rig.Start("busy", new("second"));
        await rig.Ran(busy, 1);
        rig.Clock.Now = rig.Record().Single(Rig.Written(Reset, id)).Message.Due!.Value;
        await rig.Until(Rig.Became(id, SessionState.Queued));
        await using var again = await rig.Restart();
        await again.Until(Rig.Written(Opened, id));
        Assert.Single(again.Record(), Rig.Written(Reset, id).Invoke);
        await again.Call(Stop, busy);
        await again.Ran(id, 2);
        Assert.Equal(Entry.Reset, builder.Turns.Last().Input.Kind);
    }

    [Fact]
    public async Task An_answerer_that_cannot_record_its_failure_releases_the_started_take()
    {
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = Closed }, Settings, null, [builder, reviewer]);
        var (_, _, target) = await Reviewing(rig);
        reviewer.Current.Report(new Report.ActDone(new(1, 2, "unknown"), "no such act"));
        await reviewer.Disposed.Task.WaitAsync(Patience.Token);
        Assert.Equal(Refused, (await rig.Call(Say, target, "still there?")).Reply?.Message.Kind);
        var work = rig.Record().Single(m => m.Message.Kind == Role);
        Assert.Equal(Kinds.Interrupted, rig.Store.Ending(work.Seq)?.Word);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(true, true)]
    public async Task A_limited_question_keeps_its_lease_across_park_and_answers_once_after_the_reset(bool restart, bool runtimeFirst = false)
    {
        var policy = new Policy(4, Rig.Ending);
        await using var rig = await Rig.Open(Settings, policy, builder, reviewer);
        var (id, q, target) = await Reviewing(rig);
        reviewer.Current.Report(new Report.LimitHit(Resets: rig.Clock.Now.AddMinutes(30)));
        reviewer.Current.Report(new Report.TurnEnded("limited"));
        await rig.Until(m => Rig.Written(TurnEnded, target)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == WorkInterrupted);
        await rig.Window.SendAdmittedAsync(new Message(Direct, target)
        {
            About = Consumer(rig, target), Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = "next question",
        });
        await rig.Advance(rig.Park);
        await rig.Until(Rig.Written(RunClosed, target));
        var due = rig.Record().Single(Rig.Written(Reset, target)).Message.Due!.Value;
        if (runtimeFirst)
        {
            await rig.Stop();
            await rig.PastLease(target, Rig.QueueLease);
            var work = rig.Record().Single(m => m.Message.Kind == Role);
            Assert.Null(rig.Store.Ending(work.Seq));
            Assert.Contains(rig.Store.Load().Takes, t => t.Seq == work.Seq && t.Started);
        }
        await using var again = restart ? await rig.Restart() : null;
        var active = again ?? rig;
        if (again is not null)
        {
            await again.Until(Rig.Written(Opened, target));
            await again.Until(Rig.Written(Opened, id));
        }
        else
        {
            // The older offer goes back briefly to let the park through. Wait for the reader's next pause.
            rig.Clock.Now += policy.Backoff;
            await rig.Clock.UntilWaiting(due, Patience.Token);
        }
        if (!runtimeFirst) await active.PastLease(target, Rig.QueueLease);
        active.Clock.Now = due;
        await active.Ran(target, 3);
        Assert.Equal(Entry.Reset, reviewer.Turns.Last().Input.Kind);
        Checked();
        await active.Ran(id, 2);
        Assert.Equal($"Answer to {q}\nchecked", builder.Turns.Last().Input.Text);
        var record = active.Record();
        Assert.Equal(Assert.Single(record, m => m.Message.Kind == Role).Seq, Assert.Single(record, m => m.Message.Kind == WorkAnswer).Message.Re);
        Assert.Single(record, Rig.Written(Answered, id).Invoke);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_message_before_or_during_the_wait_can_answer_the_question_after_the_limited_run_closes(bool duringWait)
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var (id, q, target) = await Reviewing(rig);
        if (!duringWait) await rig.Call(Say, target, "continue now");
        reviewer.Current.Report(new Report.TurnEnded("limited"));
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
        await rig.Ran(id, 2);
        Assert.Equal($"Answer to {q}\nchecked", builder.Turns.Last().Input.Text);
        Assert.Single(rig.Record(), m => m.Message.Kind == WorkAnswer);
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
        reviewer.Current.Report(new Report.TurnEnded("limited"));
        await rig.Until(Rig.Written(TurnEnded, id));
        var timer = Assert.Single(rig.Record(), Rig.Written(Reset, id).Invoke);
        var taken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Taken = t => { if (t.Group == "queue/reviews") taken.TrySetResult(); };
        var offer = rig.Call(Role, "reviewer", "queued");
        await taken.Task.WaitAsync(Patience.Token);
        await rig.Call(Say, id, "now");
        await rig.Ran(id, 2);
        Assert.Equal("now", reviewer.Turns.Last().Input.Text);
        reviewer.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Ran(id, 3);
        Assert.Equal("queued", reviewer.Turns.Last().Input.Text);
        Checked();
        Assert.Equal("checked", (await offer).Reply?.Message.Body);
        rig.Clock.Now = timer.Message.Due!.Value;
        await rig.Call(Say, id, "last");
        await rig.Ran(id, 4);
        Assert.Equal("last", reviewer.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task Stop_at_a_limit_has_no_timer_and_resume_opens_a_fresh_attempt()
    {
        var settings = Settings.Replace("\"defaults\": {", """ "defaults": { "onLimit": ["stop"],""");
        await using var rig = await Rig.Open(settings, drivers: builder);
        var (id, _) = await rig.Start("build");
        await rig.Ran(id, 1);
        builder.Current.Report(new Report.TurnEnded("limited"));
        await rig.Until(Rig.Written(TurnEnded, id));
        Assert.Contains(rig.Record(), Rig.Became(id, SessionState.Stopped).Invoke);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is Waiting or Reset or RuntimeService.Park);
        Assert.Equal(CarriedOut, (await rig.Call(Resume, id)).Reply?.Message.Kind);
        await rig.Call(Say, id, "go");
        await rig.Ran(id, 2);
        Assert.Equal(2, builder.Starts.Count);
    }

    [Theory]
    [InlineData(false, Role)]
    [InlineData(false, Direct)]
    [InlineData(true, Role)]
    [InlineData(true, Direct)]
    public async Task The_asker_rejoins_past_take_by_on_either_side_of_the_reply_and_folds_one_answer(bool replied, string kind)
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var (id, q, target) = await Reviewing(rig, kind);
        reviewer.Current.Report(new Report.Partial("progress"));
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
        Assert.Equal(q, (await again.Until(Rig.Written(Answered, id)))[^1].Message.Re);
        await again.Ran(id, 2);
        Assert.Equal($"Answer to {q}\nchecked", builder.Turns.Last().Input.Text);
        var record = again.Record();
        Assert.Single(record, Rig.Written(Answered, id).Invoke);
        Assert.Single(reviewer.Turns, t => t.Input.Kind == Entry.Question);
        var call = Assert.Single(record, m => m.Message.Kind == kind);
        var answer = Assert.Single(record, m => m.Message.Kind == WorkAnswer);
        Assert.Equal(call.Seq, answer.Message.Re);
        Assert.Equal(replied ? call.From : Consumer(again, id), answer.Message.About);
        var commit = Assert.Single(rig.Store.Commits, c => c.Messages.Contains(call));
        var asked = Assert.Single(commit.Messages, Rig.Written(QuestionSent, id).Invoke);
        Assert.Equal(q, asked.Message.Re);
        Assert.True(asked.Seq < call.Seq);
        Assert.NotNull(call.Message.Key);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stop_withdraws_a_resume_waiting_for_approval_and_shutdown_preserves_the_take(bool shutdown)
    {
        var settings = Settings.Replace("\"doors\": {", """ "doors": { "resume": { "kind": "kernel.take.resume", "is": "own" },""")
            .Replace("\"defaults\": {", """ "defaults": { "doors": { "resume": "ask" },""");
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var (_, _, target) = await Reviewing(rig);
        if (shutdown)
        {
            Limit(reviewer, rig.Clock.Now.AddHours(1));
            await rig.Until(Rig.Written(Waiting, target));
        }
        await using var again = await rig.Restart();
        var approval = await again.Asked();
        Assert.Equal(Kinds.TakeResume, Rig.Body(approval.Message)["kind"]!.GetValue<string>());
        if (shutdown)
        {
            await again.Stop();
            Assert.Single(again.Record(), Rig.Written(Opened, target).Invoke);
        }
        else Assert.Equal(CarriedOut, (await again.Call(Stop, target)).Reply?.Message.Kind);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = approval.Ended.Register(() => ended.TrySetResult());
        await ended.Task.WaitAsync(Patience.Token);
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
    public async Task The_answerer_resumes_a_role_take_before_the_asker_rejoins_and_a_second_member_gets_no_copy()
    {
        var other = new Scripted("other", handsBack: false);
        await using var rig = await Rig.Open(Settings, null, reviewer, other);
        var target = await Reviewer(rig);
        var work = new Message(Role, "reviewer") { Key = "external", Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = "review it" };
        var original = await rig.Window.SendAdmittedAsync(work);
        await rig.Ran(target, 2);
        var (second, _) = await rig.Start("listen", new("other"), role: "reviewer");
        await rig.Until(Rig.Became(second, SessionState.WaitingOnPerson));
        await using var again = await rig.Restart();
        Assert.Equal(Entry.Continue, Rig.Body(again.Record().Last(Rig.Written(Entered, target)))["entry"]!["kind"]!.GetValue<string>());
        await again.Ran(target, 3);
        await again.Until(Rig.Written(Opened, second));
        Checked();
        await again.Until(Rig.Written(TurnEnded, target));
        var answer = await again.Window.CallAsync(work).WaitAsync(Patience.Token);
        Assert.Equal((original.Seq, "checked"), (answer.Seq, answer.Reply?.Message.Body));
        Assert.Single(other.Turns);
        Assert.Single(reviewer.Turns, t => t.Input.Kind == Entry.Question);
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
        if (cut) rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(Rig.Written(TurnStarted, id))) return;
            _ = rig.DropRuntime();
            throw new IOException("turn cut");
        };
        else rig.Store.Taken = t => { if (t.Group == "queue/reviews") _ = rig.DropRuntime(); };
        var answer = rig.Call(Role, "reviewer", "check");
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
        var terminal = Assert.Single(rig.Store.Commits, c => c.Messages.Any(Rig.Became(id, end)));
        Assert.DoesNotContain(terminal.Messages, m => m.Message.Kind == Kinds.Withdraw);
        if (end != SessionState.Stopped) Assert.Single(terminal.Messages, Rig.Written(Closed, id).Invoke);
    }

    [Fact]
    public async Task Stopping_the_asker_interrupts_the_turn_and_resume_observes_that_ending()
    {
        await using var rig = await Rig.Open(Settings, null, builder, reviewer);
        var (id, q, target) = await Reviewing(rig);
        await Withdraw(rig, id);
        await rig.Call(Resume, id);
        await reviewer.Interrupted.WaitAsync(Patience.Token);
        var prior = (await rig.Until(m => Rig.Written(TurnEnded, target)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2))[^1];
        Assert.Equal("interrupted", Rig.Body(prior)["reason"]!.GetValue<string>());
        var successor = Consumer(rig, id);
        await rig.Until(m => Rig.Written(Answered, id)(m) || m.Message.Kind == Role && m.From == successor);
        Assert.Equal(q, Assert.Single(rig.Record(), m => m.Message.Kind == Role).Message.Re);
        await rig.Ran(id, 2);
        Assert.Equal($"Answer to {q}\n{Kinds.Interrupted}", builder.Turns.Last().Input.Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Withdrawing_a_queued_direct_question_keeps_the_other_input_or_lets_a_racing_stop_finish(bool stopping)
    {
        var second = new Scripted("second", handsBack: false);
        await using var rig = await Rig.Open(Settings, new Policy(1, Rig.Ending), Held(), second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Park(rig, target);
        var (busy, _) = await rig.Start("busy");
        await rig.Ran(busy, 1);
        var consumer = Rig.Body((await rig.Until(Rig.Written(Opened, target)))[^1])["consumer"]!.GetValue<long>();
        using var withdraw = new CancellationTokenSource();
        var ask = rig.Window.CallAsync(new Message(Direct, target)
        {
            About = consumer, Request = true, Deadline = rig.Clock.Now + FakeClock.Lease, Body = "discard",
        }, cancel: withdraw.Token);
        var queued = (await rig.Until(Rig.Became(target, SessionState.Queued)))[^1];
        await rig.Call(Say, target, "keep");
        if (stopping)
        {
            // Let withdrawal win the write while the stop still sees a live take. Deliver the token with the late reply.
            var receipt = Assert.Single(rig.Store.Load().Takes, t => t.Taker == consumer && t.Request).Receipt;
            rig.Store.Writing = changes =>
            {
                changes.Fired.Remove(receipt);
                if (changes.Untaken.Any(t => t.Receipt == receipt)) changes.Fired.Add(receipt);
            };
        }
        withdraw.Cancel();
        await ask.WaitAsync(Patience.Token);
        if (stopping)
        {
            Assert.Equal(CarriedOut, (await rig.Call(Stop, target)).Reply?.Message.Kind);
            var late = Assert.Single(rig.Record(), Rig.Written(WorkInterrupted, target).Invoke);
            Assert.Contains(rig.Store.Commits, c => c.Decisions.Any(d => d.Seq == late.Seq && d.Outcome == "late"));
            Assert.Single(rig.Record(), Rig.Became(target, SessionState.Stopped).Invoke);
            return;
        }
        await rig.Until(m => m.Seq > queued.Seq && Rig.Became(target, SessionState.WaitingOnPerson)(m));
        await rig.Call(Stop, busy);
        await rig.Ran(target, 2);
        Assert.Equal("keep", second.Turns.ElementAt(1).Input.Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_parked_reader_without_a_place_returns_the_request_for_another_member_or_timeout(bool available)
    {
        await using var rig = await Rig.Open(Settings, new Policy(1, Rig.Ending), builder, reviewer);
        var target = await Reviewer(rig);
        await Park(rig, target);
        var (busy, _) = await rig.Start("busy", new(Rig.Provider), role: "reviewer");
        await rig.Ran(busy, 1);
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
            builder.Current.Report(new Report.TurnEnded("yielded"));
            await rig.Ran(busy, 2);
            builder.Current.Report(new Report.TurnEnded("yielded"));
            Assert.Equal(Consumer(rig, busy), (await request).Reply?.From);
        }
        else
        {
            rig.Clock.Now += Rig.Ending;
            Assert.Equal(Kinds.TimedOut, (await request).Word);
        }
        Assert.DoesNotContain(rig.Record(), Rig.Became(target, SessionState.Queued).Invoke);
        Assert.Single(reviewer.Turns);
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
        var (target, _) = await rig.Start("help", new("second"));
        await rig.Ran(target, 1);
        reviewer.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(target, SessionState.WaitingOnPerson));
        await using var again = await rig.Restart();
        var (id, q) = await Ask(again, again.Clock.Now + FakeClock.Lease, target);
        await again.Ran(target, 2);
        await Park(again, id);
        Checked();
        await again.Ran(id, 2);
        var work = again.Record().Single(m => m.Message.Kind == Direct);
        Assert.Equal((Consumer(again, target), q), (work.Message.About, work.Message.Re));
        Assert.Equal(["help", "what changed?"], reviewer.Turns.Select(t => t.Input.Text));
        Assert.Equal($"Answer to {q}\nchecked", builder.Turns.Last().Input.Text);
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
