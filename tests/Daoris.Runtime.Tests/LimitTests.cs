using Daoris.Runtime.Protocol;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

public sealed class LimitTests
{
    readonly Scripted builder = Held(), reviewer = Held("second");

    [Fact]
    public void A_yield_on_a_replacement_home_cannot_clear_the_previous_runs_limit_on_replay()
    {
        var table = new SessionTable(StringComparer.Ordinal);
        var seq = 0;
        void Fold(SessionFact fact) => table = table.Fold(fact, ++seq);
        foreach (var id in new[] { "first", "replacement" })
        {
            Fold(new SessionFact.Requested(id, "builder", new(), "/work", "build", null));
            var opened = new SessionFact.RunOpened(id, 1, new("p", Account: "day"), null, Opening.Cold, Seeding.Native, [], 100, 0)
                { AccountId = Account.Id(id, "Day") };
            Fold(SessionFact.Read(opened.ToMessage()));
            if (id == "first") Fold(new SessionFact.TurnEnded(id, 1, 1, null, "limited") { LimitedAt = DateTimeOffset.UnixEpoch });
            else Fold(new SessionFact.TurnEnded(id, 1, 1, new(1, "p", "day", "m", null), "yielded"));
        }
        Assert.Single(table.Accounts.Values, usage => usage.Limit is not null);
    }

    [Fact]
    public void Settling_the_last_door_rechecks_an_overdue_wait_even_without_a_probe_answer()
    {
        var now = DateTimeOffset.UnixEpoch;
        var act = new ActId(1, 1, "build");
        var table = new SessionTable(StringComparer.Ordinal)
            .Fold(new SessionFact.Requested("s", "builder", new(), "/work", "build", null), 1)
            .Fold(new SessionFact.ActIntended("s", act, ActClass.Door, "build", "", Catch.Decided), 2)
            .Fold(new SessionFact.Waiting("s", null, null, true, 1, now), 3)
            .Fold(new SessionFact.Became("s", SessionState.WaitingOnPerson), 4);
        var done = new SessionFact.ActEnded("s", act, ActEnd.Done, new(3, Entry.Answer, "built"));
        table.Fold(done, 5, now.AddSeconds(-1), out var early);
        Assert.Empty(early);
        table.Fold(done, 5, now, out var due);
        Assert.Equal(new SessionTable.Wake("s", 3), Assert.Single(due));
    }

    [Fact]
    public void Reopening_to_settle_a_door_counts_only_after_a_real_resume()
    {
        var table = new SessionTable(StringComparer.Ordinal);
        Cast cast = new("p", Account: "first");
        void Fold(SessionFact fact) => table = table.Fold(fact, 1);
        Fold(new SessionFact.Requested("s", "builder", new(), "/work", "build", null));
        Fold(new SessionFact.Opened("s", 1, "builder", new(), null, 1) { Resolved = cast });
        Fold(new SessionFact.Became("s", SessionState.Stopped));
        Fold(new SessionFact.Opened("s", 2, "builder", new(), null, 2) { Resolved = cast });
        Assert.Empty(table.Assignments);
        Fold(new SessionFact.Opened("s", 3, "builder", new(), null, 3) { Resolved = cast });
        Fold(new SessionFact.Became("s", SessionState.Starting));
        Assert.Equal(cast, table.Assignments["s"]);
        Fold(new SessionFact.Became("s", SessionState.Stopping));
        Assert.Empty(table.Assignments);
    }

    [Fact]
    public async Task An_assignment_has_its_whole_deadline_after_the_previous_choice()
    {
        await using var rig = await Rig.Open();
        using var choosing = new SemaphoreSlim(0, 1);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var choice = rig.Service.SerializedAsync(choosing, async until =>
        {
            entered.SetResult();
            await finish.Task.WaitAsync(Patience.Token);
            return !until.IsCancellationRequested;
        }, Patience.Token);
        rig.Clock.Now += FakeClock.Lease / 2;
        choosing.Release();
        await entered.Task.WaitAsync(Patience.Token);
        rig.Clock.Now += FakeClock.Lease / 2;
        finish.SetResult();
        Assert.True(await choice.WaitAsync(Patience.Token));
    }

    [Fact]
    public async Task A_retried_prepare_keeps_the_original_assignment_deadline()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var deadline = rig.Clock.Now + FakeClock.Lease;
        rig.Store.FailOnce(ConfigurationService.Prepare, new Rig.Recorded.Busy());
        var (id, _) = await rig.Start("build");
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        rig.Clock.Now += rig.Backoff;
        await rig.Ran(id, 1);
        Assert.Equal(deadline, Assert.Single(rig.Record(), Rig.Written(ConfigurationService.Prepare, id).Invoke).Message.Deadline);
    }

    [Theory]
    [ClassData(typeof(Both))]
    public async Task A_pending_move_reserves_its_destination_for_another_move_or_start(bool move)
    {
        var settings = Accounts.Replace("\"provider\": \"scripted\"", """ "provider":"scripted","next":[{"provider":"second"}] """)
            .Replace("\"defaults\": {", """ "defaults": { "onLimit":["agent","wait"],""")
            .Replace("\"second\": [", """ "second": [{ "name": "early", "env": {} },""");
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var first = await rig.Running();
        var run = builder.Current;
        var other = move ? await rig.Running() : null;
        rig.Store.FailOnce(Moved, new Rig.Recorded.Busy());
        run.End("limited");
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        if (other is null) await rig.Running(role: "reviewer");
        else
        {
            Limit(builder, null);
            await rig.Ran(other, 2);
        }
        rig.Clock.Now += rig.Backoff;
        await rig.Ran(first, 2);
        Assert.Equal(["night", "early"], reviewer.Starts.Select(s => s.Cast.Account));
    }

    [Fact]
    public async Task A_pending_move_at_reset_reserves_the_recorded_account()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var id = await rig.Running();
        var reset = rig.Clock.Now.AddMinutes(10);
        Limit(builder, reset);
        var spare = await rig.Ran(id, 2);
        Limit(builder, reset.AddMinutes(50));
        await Decision(rig, id, Waiting, spare.Seq);
        await Park(rig, id);
        rig.Store.FailOnce(Moved, new Rig.Recorded.Busy());
        // Both accounts are available when the other start competes with the pending move. The machine sleeps until then: were the clock run through
        // the reset instead, the move could be written at any time on the way.
        await rig.SleepUntil(reset.AddMinutes(51));
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token).WaitAsync(TimeSpan.FromSeconds(10));
        await rig.Running("other");
        var chosen = builder.Starts.Last().Cast.Account;
        rig.Clock.Now += rig.Backoff;
        await rig.Ran(id, 3);
        Assert.NotEqual(builder.Starts.Last().Cast.Account, chosen);
    }

    [Fact]
    public async Task Starts_count_a_choice_even_while_its_consumer_is_attaching_and_release_it_on_stop()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var attaching = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Attached = async _ =>
        {
            if (attaching.TrySetResult()) await release.Task.WaitAsync(Patience.Token);
        };
        var (first, _) = await rig.Start("first");
        try
        {
            await attaching.Task.WaitAsync(Patience.Token);
            await rig.Running("second");
            Assert.Equal("spare", Assert.Single(builder.Starts).Cast.Account);
        }
        finally { release.TrySetResult(); }
        await rig.Ran(first, 1);
        await rig.Running("tie");
        Assert.Equal("day", builder.Starts.Last().Cast.Account);
        await rig.Call(Stop, first);
        await rig.Running("tie again");
        Assert.Equal("day", builder.Starts.Last().Cast.Account);
    }

    async Task<string> WaitingSession(Rig rig, string? reported = null)
    {
        var id = await rig.Running();
        builder.Current.Report(new Report.LimitHit(reported));
        builder.Current.End("limited");
        await Decision(rig, id, Waiting);
        return id;
    }

    static void ResetFirstTurn(Rig rig, string id) =>
        Assert.True(rig.Service.LifeOf(id)!.Post(new Input.Reset(1, 1, "continue")));

    [Theory]
    [InlineData("limited")]
    [InlineData("yielded")]
    [InlineData("stopped")]
    public async Task One_reset_turn_answers_both_waiters_on_the_same_account(string outcome)
    {
        await using var rig = await Rig.Open(new Policy(Rig.Ending) { Park = TimeSpan.FromHours(1) }, builder);
        var first = await WaitingSession(rig);
        var other = await WaitingSession(rig);
        // Deliver the two matching resets in a known order. The lookup follows the second
        // delivery in its inbox, so a second accepted wake would already have an entry.
        foreach (var id in new[] { first, other })
        {
            ResetFirstTurn(rig, id);
            await rig.Service.AttemptAsync(id).WaitAsync(Patience.Token);
        }
        var probe = await rig.Ran(first, 2);
        Assert.Single(rig.Record(), m => m.Message.Kind == Entered && Rig.Body(m)["entry"]!["kind"]!.ToString() == Entry.Reset);
        if (outcome == "limited")
        {
            Limit(builder, null);
            var next = Rig.Body(await Decision(rig, first, Waiting, probe.Seq));
            var shared = Rig.Body(await Decision(rig, other, Waiting, probe.Seq));
            Assert.Equal(next["next"]!.ToString(), shared["next"]!.ToString());
            Assert.Equal(3, builder.Turns.Count);
        }
        else
        {
            if (outcome == "stopped")
            {
                rig.Clock.Now = rig.Record().First(Rig.Written(Reset, first)).Message.Due!.Value;
                await rig.Call(Stop, first);
            }
            else builder.Current.End("yielded");
            Assert.Equal(Entry.Reset, (await rig.Input(other, 2, builder)).Kind);
        }
    }

    [Fact]
    public async Task A_retrying_reset_does_not_block_a_probe_on_another_account()
    {
        var settings = Accounts.Replace("\"defaults\": {", """ "defaults": { "onLimit":["wait"],""");
        await using var rig = await Rig.Open(settings, drivers: builder);
        var first = await WaitingSession(rig);
        var second = await WaitingSession(rig);
        rig.Store.FailOnce(Entered, new Rig.Recorded.Busy());
        ResetFirstTurn(rig, first);
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        ResetFirstTurn(rig, second);
        try { await rig.Ran(second, 2).WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { rig.Clock.Now += rig.Backoff; }
        await rig.Ran(first, 2);
    }

    [Fact]
    public async Task A_yield_on_the_original_home_cannot_answer_a_different_accounts_wait_even_on_replay()
    {
        await using var rig = await Rig.Open(drivers: builder);
        var owner = await WaitingSession(rig, "other");
        var waiter = await WaitingSession(rig, "other");
        ResetFirstTurn(rig, owner);
        var probe = await rig.Ran(owner, 2);
        builder.Current.End("yielded");
        await rig.Until(Rig.Written(TurnEnded, owner), probe.Seq);
        await rig.Service.AttemptAsync(owner).WaitAsync(Patience.Token);
        async Task StillWaiting(Rig live)
        {
            await live.Service.AttemptAsync(waiter).WaitAsync(Patience.Token);
            Assert.NotNull(live.Service.Accounts[new(Rig.Provider, "other")].Limit);
            Assert.DoesNotContain(live.Record(), m => m.Seq > probe.Seq && Rig.Written(Entered, waiter)(m));
        }
        await StillWaiting(rig);
        await using var again = await rig.Restart(quit: true);
        await again.Until(Rig.Written(Opened, waiter));
        await again.Service.AttemptAsync(waiter).WaitAsync(Patience.Token);
        await StillWaiting(again);
    }

    [Theory]
    [InlineData("other", "home", "yielded")]
    [InlineData("p", "other", "yielded")]
    [InlineData("p", "other", "limited")]
    public void The_turns_observed_provider_and_account_must_match_the_probe(string provider, string account, string reason)
    {
        var table = new SessionTable(StringComparer.Ordinal);
        var seq = 0;
        void Fold(SessionFact fact) => table = table.Fold(fact, ++seq);
        Fold(new SessionFact.Requested("s", "builder", new(), "/work", "build", null));
        Fold(new SessionFact.RunOpened("s", 1, new("p", Account: "home"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Fold(new SessionFact.TurnEnded("s", 1, 1, null, "limited") { LimitedAt = DateTimeOffset.UnixEpoch });
        Fold(table.Sessions["s"].Limits.Reset.Waiting("s"));
        Fold(new SessionFact.Entered("s", new(3, Entry.Reset, "continue")));
        Fold(new SessionFact.TurnEnded("s", 1, 2, new(2, provider, account, "m", null), reason) { LimitedAt = DateTimeOffset.UnixEpoch });
        var home = table.Accounts[new("p", "home")];
        Assert.Null(home.Probe);
        Assert.NotNull(home.Limit);
    }

    [Fact]
    public async Task A_waiter_with_an_open_door_uses_the_committed_answer_as_soon_as_the_door_settles()
    {
        await using var rig = await Rig.Open(drivers: builder);
        var waiter = await rig.Running();
        var door = await rig.Build(builder, waiter);
        Limit(builder, rig.Clock.Now.AddHours(1));
        await Decision(rig, waiter, Waiting);
        var owner = await WaitingSession(rig);
        ResetFirstTurn(rig, owner);
        var probe = await rig.Ran(owner, 2);
        builder.Current.End("yielded");
        var end = (await rig.Until(Rig.Written(TurnEnded, owner), probe.Seq))[^1];
        await rig.Service.AttemptAsync(owner).WaitAsync(Patience.Token);
        await rig.Service.AttemptAsync(waiter).WaitAsync(Patience.Token);
        await rig.Window.Acknowledge(door.Receipt, new(Done, waiter)).WaitAsync(Patience.Token);
        var settled = (await rig.Until(Rig.Written(ActOutcome, waiter)))[^1];
        // Pass the outcome's fold and then any wake it posted to this inbox.
        await rig.Service.AttemptAsync(waiter).WaitAsync(Patience.Token);
        await rig.Service.AttemptAsync(waiter).WaitAsync(Patience.Token);
        var reset = Assert.Single(rig.Record(), m => m.Seq > settled.Seq && Rig.Written(Entered, waiter)(m));
        Assert.Equal(end.Seq, reset.Message.Re);
        Assert.Equal(Entry.Reset, (await rig.Input(waiter, 2, builder)).Kind);
    }

    [Fact]
    public void Replay_keeps_the_answer_for_an_older_wait_even_if_another_turn_has_already_yielded()
    {
        var table = new SessionTable(StringComparer.Ordinal);
        var seq = 0;
        void Fold(SessionFact fact) => table = table.Fold(fact, ++seq);
        foreach (var id in new[] { "probe", "waiting", "work" })
        {
            Fold(new SessionFact.Requested(id, "builder", new(), $"/work/{id}", "build", null));
            Fold(new SessionFact.RunOpened(id, 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
            if (id == "work") continue;
            Fold(new SessionFact.TurnEnded(id, 1, 1, null, "limited") { LimitedAt = DateTimeOffset.UnixEpoch });
            Fold(table.Sessions[id].Limits.Reset.Waiting(id));
        }
        Fold(new SessionFact.Entered("probe", new(3, Entry.Reset, "continue")));
        Fold(new SessionFact.TurnEnded("probe", 1, 2, new(2, "p", null, "m", null), "yielded"));
        var answer = seq;
        Fold(new SessionFact.TurnEnded("work", 1, 1, new(1, "p", null, "m", null), "yielded"));
        Assert.Equal(answer, table.ProbeAnswer(table.Sessions["waiting"])?.Sequence);

        // The older answer cannot override a more recent limit while a waiter was busy.
        Fold(new SessionFact.Became("waiting", SessionState.WaitingOnPerson));
        Fold(new SessionFact.TurnEnded("work", 1, 2, null, "limited") { LimitedAt = DateTimeOffset.UnixEpoch.AddMinutes(10) });
        var waiting = table.Sessions["waiting"];
        var wake = Machine.On(waiting, null, new Input.Reset(1, waiting.Turn, "continue"));
        var step = table.Reset(waiting, wake, DateTimeOffset.UnixEpoch.AddMinutes(15));
        Assert.Equal(seq, Assert.IsType<SessionFact.Waiting>(Assert.Single(step.Written)).Re);
    }

    [Fact]
    public async Task A_move_to_a_smaller_model_admits_the_seed_without_the_departing_runs_count()
    {
        var settings = Accounts.Replace("\"provider\": \"scripted\"", """ "provider":"scripted","next":[{"provider":"second","model":"asked"}] """)
            .Replace("\"defaults\": {", """ "defaults": { "onLimit":["agent","stop"],""");
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var id = await rig.Running();
        builder.Current.Fill(40_000, 100_000);
        Limit(builder, null);
        await Decision(rig, id, Moved);
        await rig.Ran(id, 2);
        Assert.Equal(Entry.Continue, Assert.Single(reviewer.Turns).Input.Kind);
    }

    [Fact]
    public async Task The_next_candidate_excludes_an_account_spent_while_explain_was_pending()
    {
        var settings = Accounts.Replace("\"provider\": \"scripted\"", """ "provider":"scripted","next":[{"provider":"second"}] """)
            .Replace("\"reviewer\": {", """ "reviewer": { "onLimit":["wait"],""");
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var (id, _) = await rig.Start("build");
        var (other, _) = await rig.Start("review", role: "reviewer");
        await rig.Ran(id, 1);
        await rig.Ran(other, 1);
        await rig.DropConfiguration();
        await rig.Window.DeclareAndJoinAsync("held", [ConfigurationService.Explain], 1, Rig.QueueLease);
        Limit(builder, rig.Clock.Now.AddHours(1));
        var first = await rig.Asked(kind: ConfigurationService.Explain);
        Limit(reviewer, rig.Clock.Now.AddHours(2));
        await Decision(rig, other, Waiting);
        await rig.Call(Interrupt, other); // The other session has folded its committed end.
        await rig.Window.Acknowledge(first.Receipt, new Message(Refused, id));
        var next = await rig.Asked(ConfigurationService.Explain, first.Message.Seq);
        await rig.DropRuntime();
        await rig.RuntimeEnded;
        Assert.Equal(Value.List("night"), next.Message.Message.Attrs["except"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Moved)]
    [InlineData(RunClosed)]
    [InlineData(Opened)]
    public async Task An_account_move_commits_once_and_reopens_cold_even_across_a_restart(string? cut)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, resumes: true);
        var settings = Accounts.Replace("\"defaults\": {", """ "defaults": { "instructions":"Use the plan.", """);
        await using var rig = await Rig.Open(settings, drivers: driver);
        var id = await rig.Running();
        var original = Consumer(rig, id);
        if (cut is not null) rig.Store.Wrote = m => { if (Rig.Written(cut, id)(m)) _ = rig.DropRuntime(); };
        driver.Current.Text("progress");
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
        Assert.Equal(["Use the plan." + Profile.Unfinished(Profile.BuiltInDoors), "build", "progress"], start.Window.Select(e => e.Text));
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

    [Fact]
    public async Task A_failed_prepare_after_closing_for_a_move_stops_the_session_with_the_reason()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var id = await rig.Running();
        rig.Store.Writing = changes =>
        {
            if (changes.Messages.Any(Rig.Written(ConfigurationService.Prepare, id)))
                throw new Microsoft.Data.Sqlite.SqliteException("read only", SQLitePCL.raw.SQLITE_READONLY);
        };
        Limit(builder, null);
        var record = await rig.Until(m => Rig.Became(id, SessionState.Stopped)(m) || m.Message.Kind is Closed or Kinds.ConsumerEnded);
        Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.Contains("read only", Rig.Body(record[^1])["why"]!.ToString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_move_only_exempts_the_departing_run_from_the_retry_limit(int retries)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, opened: (start, sink) =>
        {
            if (start.Run == 2) sink.Report(new Report.RunEnded("died opening"));
        });
        var policy = new Policy(Rig.Ending, Retries: retries);
        await using var rig = await Rig.Open(Accounts, policy, driver);
        var id = await rig.Running();
        Limit(driver, null);
        var record = await rig.Until(m => Rig.Written(RunClosed, id)(m) && Rig.Body(m)["run"]!.GetValue<int>() == 2);
        Assert.Equal(["runtime", "death"], record.Where(Rig.Written(RunClosed, id)).Select(m => Rig.Body(m)["cause"]!.ToString()));
        if (retries == 0)
        {
            // It goes back to the account it left, which waits for its own reset.
            var waiting = (await rig.Until(Rig.Written(Waiting, id), record[^1].Seq))[^1];
            Assert.Equal("day", Rig.Body(waiting)["account"]!.ToString());
            Assert.DoesNotContain(rig.Record(), Rig.Written(Closed, id).Invoke);
            return;
        }
        Assert.DoesNotContain(rig.Record(), Rig.Written(Closed, id).Invoke);
        await rig.Advance(policy.Backoff);
        await rig.Ran(id, 2);
        Assert.Equal(("spare", Entry.Continue), (driver.Starts.Last().Cast.Account, driver.Turns.Last().Input.Kind));
        driver.Current.Report(new Report.RunEnded("fell again"));
        await rig.Until(Rig.Became(id, SessionState.Stopped));
    }

    [Fact]
    public async Task Alternating_accounts_keep_their_own_probe_delays_and_second_limit_floor()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var id = await rig.Running();
        var first = rig.Clock.Now;
        Limit(builder, null);
        // Spare hits its limit a minute later. Day reports a near reset on its first failed probe.
        foreach (var (turn, account, minutes) in new[] { (2, "day", 15), (3, "spare", 16), (4, "day", 45), (5, "spare", 46) })
        {
            var ran = await rig.Ran(id, turn);
            if (turn == 2) rig.Clock.Now += TimeSpan.FromMinutes(1);
            Limit(builder, turn == 3 ? rig.Clock.Now.AddSeconds(1) : null);
            var wait = Rig.Body(await Decision(rig, id, Waiting, ran.Seq));
            var due = first.AddMinutes(minutes);
            Assert.Equal((account, due), (wait["account"]!.ToString(), wait["next"]!.GetValue<DateTimeOffset>()));
            rig.Clock.Now = due;
        }
    }

    [Fact]
    public async Task A_wait_only_change_replaces_the_earlier_account_reset_and_a_new_start_waits_for_spent_accounts()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var id = await rig.Running();
        var early = rig.Clock.Now.AddHours(1);
        Limit(builder, early);
        await Decision(rig, id, Moved);
        await rig.Ran(id, 2);
        Limit(builder, early.AddHours(1));
        var wait = Rig.Body(await Decision(rig, id, Waiting, rig.Record().Single(Rig.Written(Moved, id)).Seq));
        Assert.Equal(early, wait["until"]!.GetValue<DateTimeOffset>());
        // Both accounts are known spent: the new start waits for day's reset instead of trying it again.
        var (other, _) = await rig.Start("other");
        var held = Rig.Body(await Decision(rig, other, Waiting));
        Assert.Equal(("day", early), (held["account"]!.ToString(), held["until"]!.GetValue<DateTimeOffset>()));
        Assert.Equal(2, builder.Starts.Count);
        Assert.DoesNotContain(rig.Record(), m => Rig.Written(RunOpened, other)(m));
        Assert.Equal(CarriedOut, (await rig.Call(Stop, other)).Reply?.Message.Kind);
        var due = early.AddSeconds(5);
        await Change(rig, id, "wait");
        var changed = Assert.Single(rig.Store.Commits, c => c.Messages.Any(Rig.Written(LimitChanged, id)));
        var replacement = Rig.Body(Assert.Single(changed.Messages, Rig.Written(Waiting, id).Invoke));
        Assert.Null(replacement["onReset"]);
        Assert.Equal(("spare", early.AddHours(1)), (replacement["account"]!.ToString(), replacement["until"]!.GetValue<DateTimeOffset>()));
        await Park(rig, id); // The jump to the old reset then passes nothing else that is due.
        rig.Clock.Now = due;
        due = due.AddHours(1);
        Assert.Equal(due, Assert.Single(changed.Messages, Rig.Written(Reset, id).Invoke).Message.Due);
        await rig.Window.SendAdmittedAsync(new Message(Direct, id)
        {
            About = Consumer(rig, id), Request = true, Deadline = due, Body = "later",
        });
        await rig.Clock.UntilWaiting(due, Patience.Token).WaitAsync(TimeSpan.FromSeconds(15));
        rig.Clock.Now = due;
        Assert.Equal(due, (await rig.Ran(id, 3)).At);
        Assert.Equal(("spare", Entry.Reset), (builder.Starts.Last().Cast.Account, builder.Turns.Last().Input.Kind));
        Assert.Single(rig.Record(), m => Rig.Written(Reset, id)(m) && m.Message.About == Consumer(rig, id) && m.Message.Due == due);
    }

    [Fact]
    public async Task A_new_start_skips_the_account_another_session_found_spent_while_one_is_ready()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var id = await rig.Running();
        Limit(builder, rig.Clock.Now.AddHours(1));
        var moved = Rig.Body(await Decision(rig, id, Moved));
        Assert.Equal("spare", moved["to"]!["account"]!.ToString());
        await rig.Ran(id, 2);
        // The fewest live sessions would pick day; the latest record says day is spent.
        await rig.Running("other");
        Assert.Equal("spare", builder.Starts.Last().Cast.Account);
    }

    [Fact]
    public async Task A_wake_rewaits_when_another_session_spent_its_account_after_the_wait()
    {
        await using var rig = await Rig.Open(OnLimit("""["wait"]"""), drivers: builder);
        var id = await rig.Running();
        var original = builder.Current;
        // Both had started before either reported a limit. A fresh start would already wait.
        var other = await rig.Running("other");
        var first = rig.Clock.Now.AddMinutes(30);
        original.Report(new Report.LimitHit(Resets: first));
        original.End("limited");
        await Decision(rig, id, Waiting);
        var later = first.AddHours(1);
        Limit(builder, later);
        await Decision(rig, other, Waiting);
        var before = rig.Record()[^1].Seq;
        await Park(rig, id);
        rig.Clock.Now = first.AddSeconds(5);
        var next = (await rig.Until(m => m.Message.Subject == id && m.Seq > before && m.Message.Kind is Waiting or Opened))[^1];
        Assert.Equal(Waiting, next.Message.Kind);
        Assert.Equal(later, Rig.Body(next)["until"]!.GetValue<DateTimeOffset>());
        Assert.Equal(2, builder.Turns.Count);
    }

    // A reading at its limit takes over only on a cast that could have started it: never on the maker it avoids, never on a driver
    // that cannot keep it read-only. With no such cast left it waits for its own account.
    [Theory]
    [InlineData("another-maker", true, true)]
    [InlineData("model-that-ran", true, false)]
    [InlineData("another-maker", false, false)]
    public async Task A_reading_at_its_limit_moves_only_to_a_cast_that_could_start_it(string model, bool restrictable, bool moves)
    {
        var writer = Held();
        var reading = new Scripted("second", new TaskCompletionSource().Task, handsBack: false, model: "reading-maker");
        var next = new Scripted("third", new TaskCompletionSource().Task, handsBack: false, model: model, restrictable: restrictable);
        await using var rig = await Rig.Open(WaitFixture.Settings.Replace("\"cast\": { \"provider\": \"second\" }",
            """ "onLimit": ["agent", "wait"], "cast": { "provider": "second", "next": [{ "provider": "third" }] } """), null, writer, reading, next);
        var written = await rig.Running();
        var start = rig.Starting("review", role: "reviewer", folder: "/agent-home/copies/copy");
        var id = (await rig.Work.CallAsync(start with
        {
            Attrs = start.Attrs.With("lease", "copy").With("readOnly", "true").With("avoid", Value.List([written])),
        }).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Ran(id, 1);

        Limit(reading, rig.Clock.Now.AddMinutes(30));

        await Decision(rig, id, moves ? Moved : Waiting);
        if (moves) await rig.Ran(id, 2);
        Assert.Equal(moves ? 1 : 0, next.Starts.Count);
        Assert.Single(reading.Starts);
    }

    // A limit moved the writer to another maker halfway. Both wrote what it hands back, so its reader is on neither, though the first had left
    // before the end (note 209).
    [Fact]
    public async Task A_reading_avoids_every_maker_its_writer_worked_on_and_not_only_the_last()
    {
        var takes = new Scripted("third", new TaskCompletionSource().Task, handsBack: false, model: "maker-that-took-over");
        var same = new Scripted("fourth", new TaskCompletionSource().Task, handsBack: false);
        var apart = new Scripted("second", new TaskCompletionSource().Task, handsBack: false, model: "maker-apart");
        await using var rig = await Rig.Open(WaitFixture.Settings.Replace("\"roles\": { \"reviewer\": {", """
            "roles": { "builder": { "onLimit": ["agent", "wait"], "cast": { "provider": "scripted", "next": [{ "provider": "third" }] } }, "reviewer": {
            """).Replace("\"cast\": { \"provider\": \"second\" }", """ "cast": { "provider": "fourth", "next": [{ "provider": "second" }] } """),
            null, builder, takes, same, apart);
        var written = await rig.Running();
        Limit(builder, rig.Clock.Now.AddMinutes(30));
        await Decision(rig, written, Moved);
        await rig.Ran(written, 2);

        var start = rig.Starting("review", role: "reviewer", folder: "/agent-home/copies/copy");
        var id = (await rig.Work.CallAsync(start with
        {
            Attrs = start.Attrs.With("lease", "copy").With("readOnly", "true").With("avoid", Value.List([written])),
        }).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Ran(id, 1);

        Assert.Empty(same.Starts);
        Assert.Single(apart.Starts);
        Assert.False(Rig.Body(rig.Record().Last(Rig.Written(Opened, id)))["fallback"]?.GetValue<bool>() ?? false);
    }

    // Only its writer's maker could read it, so the reading is a fall-back; on another account of that maker it still is.
    [Fact]
    public async Task A_reading_that_fell_back_stays_a_fall_back_on_another_account_of_the_same_maker()
    {
        await using var rig = await Rig.Open(WaitFixture.Accounts.Replace("\"cast\": { \"provider\": \"second\" }",
            """ "onLimit": ["account", "wait"], "cast": { "provider": "scripted" } """), null, builder);
        var written = await rig.Running();
        var start = rig.Starting("review", role: "reviewer", folder: "/agent-home/copies/copy");
        var id = (await rig.Work.CallAsync(start with
        {
            Attrs = start.Attrs.With("lease", "copy").With("readOnly", "true").With("avoid", Value.List([written])),
        }).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Ran(id, 1);

        Limit(builder, rig.Clock.Now.AddMinutes(30));
        await Decision(rig, id, Moved);
        await rig.Ran(id, 2);

        var opened = rig.Record().Where(Rig.Written(Opened, id)).Select(m => Rig.Body(m)["fallback"]?.GetValue<bool>() ?? false).ToList();
        Assert.Equal([true, true], opened);
        Assert.NotEqual(builder.Starts.ElementAt(1).Cast.Account, builder.Starts.Last().Cast.Account);
    }

    const string OnlyDay = "{ \"name\": \"spare\", \"enabled\": false, \"env\": {} }";

    static string OnLimit(string steps, string? next = null) => Accounts
        .Replace("\"roles\": {", $$""" "roles": { "builder": { "onLimit": {{steps}} {{(next is null ? "" : $", \"cast\": {{ \"next\": {next} }}")}} },""")
        .Replace("{ \"name\": \"spare\", \"env\": { \"WORK_HOME\": \"/spare\" } }", OnlyDay);

    [Theory, ClassData(typeof(Both))]
    public async Task A_new_start_on_a_known_spent_account_waits_without_a_run_and_its_wake_runs_the_brief_once(bool message)
    {
        await using var rig = await Rig.Open(OnLimit("""["account", "wait"]"""), drivers: builder);
        var id = await rig.Running();
        var reset = rig.Clock.Now.AddMinutes(30);
        Limit(builder, reset);
        await Decision(rig, id, Waiting);
        await rig.Call(Stop, id);
        var (other, _) = await rig.Start("other work");
        var held = Rig.Body(await Decision(rig, other, Waiting));
        Assert.Equal(("day", reset, false), (held["account"]!.ToString(), held["until"]!.GetValue<DateTimeOffset>(), held["probe"]!.GetValue<bool>()));
        Assert.Single(builder.Starts);
        Assert.DoesNotContain(rig.Record(), m => Rig.Written(RunOpened, other)(m) || Rig.Written(Moved, other)(m));
        await rig.Until(Rig.Became(other, SessionState.WaitingOnPerson));
        // The person may change the plan before this session has ever had a run.
        await Change(rig, other, "wait");
        if (message) await rig.Call(Say, other, "one more thing");
        else rig.Clock.Now = reset.AddSeconds(5);
        await rig.Ran(other, 1);
        Assert.Equal(2, builder.Starts.Count);
        Assert.Equal(("day", "other work"), (builder.Starts.Last().Cast.Account, builder.Turns.Last().Input.Text));
        if (message)
        {
            builder.Current.End("yielded");
            await rig.Ran(other, 2);
            Assert.Equal("one more thing", builder.Turns.Last().Input.Text);
        }
        Assert.Single(rig.Record(), Rig.Written(RunOpened, other).Invoke);
    }

    [Fact]
    public async Task A_new_start_on_a_known_spent_account_stops_resumably_when_the_role_says_stop()
    {
        await using var rig = await Rig.Open(OnLimit("""["account", "stop"]"""), drivers: builder);
        var id = await rig.Running();
        Limit(builder, rig.Clock.Now.AddMinutes(30));
        await rig.Until(Rig.Became(id, SessionState.Stopped));
        var (other, _) = await rig.Start("other work");
        await rig.Until(Rig.Became(other, SessionState.Stopped));
        Assert.Single(builder.Starts);
        Assert.DoesNotContain(rig.Record(), m => Rig.Written(RunOpened, other)(m) || Rig.Written(Waiting, other)(m));
        rig.Clock.Now = rig.Clock.Now.AddMinutes(31);
        Assert.Equal(CarriedOut, (await rig.Call(Resume, other)).Reply?.Message.Kind);
        await rig.Ran(other, 1);
        Assert.Equal("other work", builder.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_message_that_reopens_a_parked_session_is_itself_a_wake_even_if_the_account_is_spent()
    {
        await using var first = await Rig.Open(OnLimit("""["wait"]"""), drivers: builder);
        var id = await first.Running();
        builder.Current.End("yielded");
        await Park(first, id);
        await using var rig = await first.Restart();
        var other = await rig.Running("other");
        Limit(builder, rig.Clock.Now.AddHours(1));
        await Decision(rig, other, Waiting);
        await rig.Call(Say, id, "ready");
        var wake = (await rig.Until(m => m.Message.Subject == id && (m.Message.Kind == Waiting
            || m.Message.Kind == TurnRan && Rig.Body(m)["turn"]!.GetValue<int>() == 2)))[^1];
        Assert.Equal(TurnRan, wake.Message.Kind);
        Assert.Equal("ready", builder.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_new_start_waits_for_the_earliest_reset_its_role_can_use()
    {
        var settings = OnLimit("""["agent", "wait"]""", """[{ "provider": "second" }]""");
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var early = rig.Clock.Now.AddMinutes(10);
        var (reader, _) = await rig.Start("review", role: "reviewer");
        await rig.Ran(reader, 1);
        Limit(reviewer, early);
        await Decision(rig, reader, Waiting);
        await rig.Call(Stop, reader);
        var id = await rig.Running();
        Limit(builder, early.AddHours(1));
        await Decision(rig, id, Waiting);
        await rig.Call(Stop, id);
        var (other, _) = await rig.Start("other work");
        var due = early.AddSeconds(5);
        var wait = Rig.Body(await Decision(rig, other, Waiting));
        Assert.Equal(due, wait["next"]!.GetValue<DateTimeOffset>());
        rig.Clock.Now = due;
        await rig.Ran(other, 1);
        Assert.Single(builder.Starts);
        Assert.Equal(("night", "other work"), (reviewer.Starts.Last().Cast.Account, reviewer.Turns.Last().Input.Text));
    }

    [Theory]
    [InlineData("night", false)]
    [InlineData("day", false)]
    [InlineData("night", true)]
    public async Task A_new_start_whose_accounts_are_spent_takes_the_next_cast_the_role_allows(string account, bool change)
    {
        var steps = change ? """["wait"]""" : """["agent", "wait"]""";
        var settings = OnLimit(steps, """[{ "provider": "second" }]""").Replace("\"night\"", $"\"{account}\"");
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var id = await rig.Running();
        Limit(builder, rig.Clock.Now.AddMinutes(30));
        await Decision(rig, id, change ? Waiting : Moved);
        if (!change) await rig.Ran(id, 2);
        await rig.Call(Stop, id);
        var (other, _) = await rig.Start("other work");
        if (change)
        {
            await rig.Until(Rig.Became(other, SessionState.WaitingOnPerson));
            await Change(rig, other, "agent", "wait");
        }
        else
        {
            var first = (await rig.Until(m => m.Message.Subject == other && m.Message.Kind is RunOpened or Waiting))[^1];
            Assert.Equal(RunOpened, first.Message.Kind);
        }
        await rig.Ran(other, 1);
        Assert.Single(builder.Starts);
        Assert.Equal((account, "other work"), (reviewer.Starts.Last().Cast.Account, reviewer.Turns.Last().Input.Text));
    }

    [Theory]
    [InlineData("yielded", true, null, true)]
    [InlineData("yielded", false, null, false)]
    [InlineData("yielded", true, InterruptSource.Person, false)]
    [InlineData("cut", true, null, false)]
    [InlineData("interrupted", true, null, false)]
    public void Only_a_confirmed_uninterrupted_yield_clears_an_older_limit(string reason, bool ran, InterruptSource? source, bool clears)
    {
        var table = new SessionTable(StringComparer.Ordinal);
        foreach (var id in new[] { "hit", "later" })
        {
            table = table.Fold(new SessionFact.Requested(id, "builder", new(), $"/work/{id}", "build", null), 1);
            table = table.Fold(new SessionFact.RunOpened(id, 1, new("p", id), null, Opening.Cold, Seeding.Native, [], 100, 0), 2);
        }
        var hit = new SessionFact.TurnEnded("hit", 1, 1, null, "limited") { LimitedAt = DateTimeOffset.UnixEpoch };
        var end = new SessionFact.TurnEnded("later", 1, 1, ran ? new(1, "p", null, "later", null) : null, reason) { InterruptedBy = source };
        var first = table.Fold(end, 4).Fold(hit, 3);
        Assert.Equal(clears, first.Accounts[new("p", null)].Limit is null);
        var second = first.Fold(hit, 6).Fold(end, 5);
        Assert.NotNull(second.Accounts[new("p", null)].Limit);
        Assert.Empty(table.Accounts);
        Assert.Equal(clears ? 1 : 2, second.Sessions["hit"].Limits.Current!.Attempts);
    }

    static async Task Change(Rig rig, string id, params string[] steps)
    {
        var change = new Message(ChangeLimit, id)
        {
            Request = true, Deadline = rig.Clock.Now + Rig.Ending, Attrs = Attrs.None.With("onLimit", Value.List(steps)),
        };
        Assert.Equal(CarriedOut, (await rig.Window.CallAsync(change).WaitAsync(Patience.Token)).Reply!.Message.Kind);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Permitting_an_agent_while_waiting_wakes_the_reader_for_a_move_now_or_at_reset(bool immediate)
    {
        var settings = Accounts.Replace("\"provider\": \"scripted\"", """ "provider":"scripted","next":[{"provider":"second"}] """)
            .Replace("\"defaults\": {", """ "defaults": { "onLimit":["wait"],""");
        await using var rig = await Rig.Open(settings, null, builder, reviewer);
        var early = rig.Clock.Now.AddMinutes(30);
        string? other = null;
        if (!immediate)
        {
            (other, _) = await rig.Start("review", role: "reviewer");
            await rig.Ran(other, 1);
            Limit(reviewer, early);
            await Decision(rig, other, Waiting);
        }
        var id = await rig.Running();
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
            reviewer.Current.End("yielded");
            await rig.Ran(id, 3).WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal("next question", reviewer.Turns.Last().Input.Text);
            return;
        }
        Assert.Equal(early.AddSeconds(5), Assert.Single(unit.Messages, Rig.Written(Reset, id).Invoke).Message.Due);
        rig.Clock.Now = early.AddSeconds(5);
        // Both waits target night. Either session can take the probe.
        await rig.Until(m => m.Message.Kind == TurnRan && Rig.Body(m)["turn"]!.GetValue<int>() == 2);
        reviewer.Current.End("yielded");
        await rig.Ran(id, 2);
        await rig.Ran(other!, 2);
        Assert.Equal("night", Rig.Body(Assert.Single(rig.Record(), Rig.Written(Moved, id).Invoke))["to"]!["account"]!.ToString());
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Parking_gives_the_place_to_the_next_session_and_a_message_or_reset_reopens_from_the_mark(bool reset)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, handsBack: false, resumes: true);
        var policy = new Policy(Rig.Ending) { Park = Rig.Ending * 3 };
        await using var rig = await Rig.Open(policy, driver, new Scripted("short"));
        rig.Load.MemoryAvailable = 0;
        var id = await rig.Running();
        var until = rig.Clock.Now + policy.Park + Rig.Ending;
        if (reset) driver.Current.Report(new Report.LimitHit(Resets: until));
        driver.Current.End(reset ? "limited" : "yielded");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var (other, _) = await rig.Start("short", new("short"), until: SessionState.Queued);
        await Park(rig, id, rig.Clock.Now + policy.Park);
        await rig.Until(Rig.Became(other, SessionState.Done));
        await driver.Disposed.Task.WaitAsync(Patience.Token);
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
            await rig.RuntimeHandle.SendAdmittedAsync(new Message(Reset, id) { About = timer.Message.About, Body = """{"run":1,"turn":0,"text":"old"}""" });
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
    public async Task A_reset_due_during_park_runs_after_settlement()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        builder.BeforeDispose = release.Task;
        await using var rig = await Rig.Open(drivers: builder);
        var id = await rig.Running();
        Limit(builder, rig.Clock.Now + rig.Park - TimeSpan.FromSeconds(4));
        var wait = await Decision(rig, id, Waiting);
        await rig.Call(Interrupt, id);
        rig.Clock.Now += rig.Park;
        await builder.Closing.Task.WaitAsync(Patience.Token);
        try
        {
            rig.Clock.Now = Rig.Body(wait)["next"]!.GetValue<DateTimeOffset>();
            await rig.Call(Context, id);
            Assert.Single(builder.Turns);
        }
        finally { release.TrySetResult(); }
        var ran = await rig.Ran(id, 2);
        Assert.Equal(Entry.Reset, builder.Turns.Last().Input.Kind);
        Assert.True(rig.Record().Single(Rig.Written(RunClosed, id)).Seq < ran.Seq);
    }

    [Fact]
    public async Task Cutting_the_limited_end_leaves_neither_wait_nor_wake()
    {
        await using var rig = await Rig.Open(drivers: builder);
        var id = await rig.Running();
        Changes? cut = null;
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(Rig.Written(TurnEnded, id))) return;
            cut = changes;
            _ = rig.DropRuntime();
            throw new IOException("cut");
        };
        builder.Current.End("limited");
        await rig.RuntimeEnded;
        Assert.Single(cut!.Messages, Rig.Written(Reset, id).Invoke);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is TurnEnded or Waiting or Reset);
    }

    [Theory]
    [InlineData(Say)]
    [InlineData(Stop)]
    [InlineData("probe")]
    [InlineData(Reset)]
    public async Task Only_one_wake_wins_the_limit_wait(string first)
    {
        await using var rig = await Rig.Open(drivers: builder);
        var id = await rig.Running();
        Limit(builder, first == "probe" ? null : rig.Clock.Now.AddMinutes(1));
        var wait = await Decision(rig, id, Waiting);
        if (first is Say or Stop) Assert.Equal(first == Say ? Queued : CarriedOut, (await rig.Call(first, id, "wake")).Reply?.Message.Kind);
        rig.Clock.Now = Rig.Body(wait)["next"]!.GetValue<DateTimeOffset>();
        if (first == Stop) Assert.Equal(Refused, (await rig.Call(Say, id, "late")).Reply?.Message.Kind);
        else
        {
            Assert.Equal(first == Say ? Entry.Message : Entry.Reset, (await rig.Input(id, 2, builder)).Kind);
            if (first == Reset) Assert.Equal(Queued, (await rig.Call(Say, id, "after")).Reply?.Message.Kind);
            builder.Current.End("yielded");
            if (first == Reset)
            {
                await rig.Ran(id, 3);
                Assert.Equal((Entry.Message, "after"), (builder.Turns.Last().Input.Kind, builder.Turns.Last().Input.Text));
            }
            else await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson), wait.Seq);
        }
        Assert.Equal(first switch { Stop => 1, Reset => 3, _ => 2 }, builder.Turns.Count);
    }

    [Fact]
    public async Task An_unknown_limit_wakes_once_at_the_recorded_probe_even_when_the_provider_exits()
    {
        await using var rig = await Rig.Open(drivers: builder);
        var id = await rig.Running();
        builder.Current.Report(new Report.LimitHit("day"));
        builder.Current.End("limited");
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

    [Fact]
    public async Task Restart_rearms_the_unspent_wait_and_keeps_the_probe_count()
    {
        var settings = $$$"""{"version":1,"accounts":{{{Rig.Accounts}}},"defaults":{"cast":{"provider":"scripted"},"onLimit":["stop"]}}""";
        await using var rig = await Rig.Open(settings, drivers: builder);
        var prior = await rig.Running("prior");
        builder.Current.End("limited");
        await rig.Until(Rig.Became(prior, SessionState.Stopped));
        // Re-use the same account at its first permitted probe. Before that time a new start avoids it.
        rig.Clock.Now += TimeSpan.FromMinutes(15);
        var start = rig.Starting("build");
        var id = (await rig.Window.CallAsync(start with { Attrs = start.Attrs.With("onLimit", Value.List("wait")) }).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Ran(id, 1);
        builder.Current.Report(new Report.LimitHit());
        builder.Current.End("limited");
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
        builder.Current.End("limited");
        await again.Until(Rig.Written(TurnEnded, id));
        Assert.Equal(2, again.Record().Count(Rig.Written(Waiting, id)));
        Assert.Equal(again.Clock.Now.AddMinutes(30), again.Record().Last(Rig.Written(Reset, id)).Message.Due);
        var change = new Message(ChangeLimit, id) { Request = true, Deadline = again.Clock.Now + Rig.Ending };
        Assert.Equal(Refused, (await again.Window.CallAsync(change with { Attrs = Attrs.None.With("onLimit", Value.List()) }).WaitAsync(Patience.Token)).Reply?.Message.Kind);
        Assert.Equal(CarriedOut, (await again.Window.CallAsync(change with { Attrs = Attrs.None.With("onLimit", Value.List("stop")) }).WaitAsync(Patience.Token)).Reply?.Message.Kind);
        await again.Until(Rig.Became(id, SessionState.Stopped));
        Assert.Equal(3, builder.Turns.Count);
    }

    [Fact]
    public async Task A_reset_already_queued_for_admission_survives_restart_without_another_timer()
    {
        await using var rig = await Rig.Open(new Policy(Rig.Ending), builder, reviewer);
        rig.Load.MemoryAvailable = 0;
        var id = await rig.Running();
        builder.Current.End("limited");
        await Park(rig, id);
        var busy = await rig.Running("busy", new("second"));
        rig.Clock.Now = rig.Record().Single(Rig.Written(Reset, id)).Message.Due!.Value;
        await rig.Until(Rig.Became(id, SessionState.Queued));
        await using var again = await rig.Restart();
        await again.Until(Rig.Written(Opened, id));
        Assert.Single(again.Record(), Rig.Written(Reset, id).Invoke);
        await again.Call(Stop, busy);
        Assert.Equal(Entry.Reset, (await again.Input(id, 2, builder)).Kind);
    }

    [Fact]
    public async Task Stop_at_a_limit_has_no_timer_and_resume_opens_a_fresh_attempt()
    {
        var settings = Settings.Replace("\"defaults\": {", """ "defaults": { "onLimit": ["stop"],""");
        await using var rig = await Rig.Open(settings, drivers: builder);
        var id = await rig.Running();
        builder.Current.End("limited");
        var stopped = (await rig.Until(Rig.Became(id, SessionState.Stopped)))[^1];
        var stop = rig.Record().Single(Rig.Became(id, SessionState.Stopping));
        Assert.Null(stop.Message.Re);
        Assert.Null(Rig.Body(stop)["stopKey"]);
        Assert.True(rig.Record().Single(Rig.Written(RunClosed, id)).Seq < stopped.Seq);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is Waiting or Reset or RuntimeProtocol.Park);
        Assert.Equal(CarriedOut, (await rig.Call(Resume, id)).Reply?.Message.Kind);
        await rig.SayAndRun(id, "go", 2);
        Assert.Equal(2, builder.Starts.Count);
    }
}
