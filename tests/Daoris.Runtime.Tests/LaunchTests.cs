using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Testing;
using Microsoft.Data.Sqlite;
using Xunit;
using static Daoris.Runtime.RuntimeService;
using static SQLitePCL.raw;

namespace Daoris.Runtime.Tests;

public sealed class LaunchTests
{
    static readonly Policy Policy = new(1, Rig.Ending);

    // The driver can report an exit or refuse a mark while Hal still holds a live program.
    sealed class Launching(Scripted script) : IDriver, IDisposable
    {
        public List<ProgramStarted> Programs { get; } = [];
        public List<IMachine> Machines { get; } = [];
        public Task? BeforeReady { get; set; }
        public bool Registered { get; set; }
        public Card Describe() => Registered ? throw new InvalidOperationException("driver busy") : script.Describe();

        public async Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct)
        {
            Machines.Add(machine);
            var program = StreamRun.Value(await machine.StartAsync("probe", [], start.Folder, start.Env, ct));
            Programs.Add(program);
            if (BeforeReady is { } wait) await wait.WaitAsync(ct).WaitAsync(Patience.Token);
            return await script.Open(start, sink, machine, ct);
        }

        public void Dispose()
        {
            foreach (var program in Programs) program.Streams!.Dispose();
        }
    }

    static async Task<string> Start(Rig rig, Testing.FakeProgram? probe = null)
    {
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        rig.Processes.Register("probe", probe ?? ((_, _) => Task.FromResult(0)));
        return (await rig.Start("build")).Id;
    }

    [Fact]
    public async Task Starting_uses_the_card_registered_before_the_inbox_opens()
    {
        using var driver = new Launching(new(Rig.Provider));
        await using var rig = await Rig.Open(Policy, driver);
        driver.Registered = true;
        await rig.Ran(await Start(rig), 1);
    }

    [Fact]
    public async Task A_late_exit_reaches_the_original_machine_after_replacement()
    {
        // Hold Hal's notification back until a new machine shares the same consumer.
        var store = new Rig.Recorded { Deny = HalProtocol.ProcEnded, DenyWhen = [new("consumer.service", Op.Eq, Value.Of("hal"))] };
        var script = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(store, Rig.Machine(), Policy, [driver]);
        var id = await Start(rig);
        await rig.Ran(id, 1);
        var tree = Assert.Single(driver.Programs).Tree;
        var owner = WaitFixture.Consumer(rig, id);
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(Patience.Token);
        var exit = driver.Machines[0].EndedAsync(tree, waiting.Token);
        script.Current.Report(new Report.RunEnded("death", 1));
        await rig.Until(Rig.Written(RunClosed, id));
        await rig.Advance(Policy.Backoff);
        await rig.Ran(id, 2);
        await rig.Window.SendAdmittedAsync(new Message(HalProtocol.ProcEnded, tree)
        {
            About = rig.Runtime,
            Attrs = Attrs.None.With(HalProtocol.AttrNames.Tree, tree).With(HalProtocol.AttrNames.For, owner).With(HalProtocol.AttrNames.Code, 17),
        }).WaitAsync(Patience.Token);
        Assert.Equal(17, await exit.WaitAsync(Patience.Token));
        Assert.Equal(17, await driver.Machines[0].EndedAsync(tree, waiting.Token));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => driver.Machines[1].EndedAsync(tree, waiting.Token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Losing_a_parked_opening_returns_unstarted_role_work(bool runtime)
    {
        var script = new Scripted("second", handsBack: false);
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(WaitFixture.Settings, Policy, driver);
        await ParkAndHold(rig, driver);
        var answer = rig.Call(WaitFixture.Role, "reviewer", "check");
        var opening = (await rig.Until(SecondOpening))[^1];
        if (runtime)
        {
            await rig.DropRuntime();
            await rig.RuntimeEnded;
            await rig.Window.SendAdmittedAsync(new Message("tick", opening.Message.Subject)).WaitAsync(Patience.Token);
            var request = rig.Record().Single(m => m.Message.Kind == WaitFixture.Role);
            Assert.DoesNotContain(rig.Store.Load().Takes, t => t.Seq == request.Seq);
        }
        else rig.Service.LifeOf(opening.Message.Subject)!.Cancel();
        driver.BeforeReady = null;
        if (runtime) await rig.RestartRuntime();
        Assert.Equal(WorkAnswer, (await answer.WaitAsync(TimeSpan.FromSeconds(10))).Reply?.Message.Kind);
        Assert.Equal(["ready", "check"], script.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task Withdrawing_role_work_during_a_registered_opening_leaves_no_retry_or_continuation()
    {
        using var driver = new Launching(new("second", handsBack: false));
        await using var rig = await Rig.Open(WaitFixture.Settings, Policy, driver);
        await ParkAndHold(rig, driver);
        using var withdraw = new CancellationTokenSource();
        var work = rig.Window.CallAsync(new Message(WaitFixture.Role, "reviewer")
            { Request = true, Deadline = rig.Clock.Now.AddHours(1), Body = "review" }, cancel: withdraw.Token);
        var opening = (await rig.Until(SecondOpening))[^1];
        withdraw.Cancel();
        Assert.Equal(Kinds.Ended, (await work.WaitAsync(Patience.Token)).Word);
        var record = await rig.Until(m => m.Seq > opening.Seq && Rig.Written(RunClosed, opening.Message.Subject)(m));
        var idle = record.Where(m => m.Message.Subject == opening.Message.Subject && SessionFact.Watched.Contains(m.Message.Kind))
            .Aggregate((Session?)null, (s, m) => Session.Fold(s, SessionFact.Read(m.Message)))!;
        Assert.Equal(SessionState.WaitingOnPerson, idle.State);
        Assert.Equal(0, idle.Cuts);
        Assert.Empty(Machine.Recover(idle, new Dictionary<string, Session>()).Written);
    }

    [Fact]
    public async Task A_withdrawal_before_registration_leaves_only_the_exit_notice_to_close()
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var script = new Scripted("second", handsBack: false, opened: (start, _) =>
        {
            if (start.Run == 2) { opening.SetResult(); release.Wait(Patience.Token); }
        });
        await using var rig = await Rig.Open(WaitFixture.Settings, Policy, script);
        var (id, _) = await rig.Start("ready", role: "reviewer");
        await WaitFixture.Park(rig, id);
        using var cancel = new CancellationTokenSource();
        var offer = rig.Window.CallAsync(new Message(WaitFixture.Role, "reviewer")
            { Request = true, Deadline = rig.Clock.Now + FakeClock.Lease }, cancel: cancel.Token);
        try
        {
            await opening.Task.WaitAsync(Patience.Token);
            cancel.Cancel();
            await offer.WaitAsync(Patience.Token);
            rig.Store.FailOnce(RunClosed, new Rig.Recorded.Busy());
            await rig.Advance(Policy.Ending);
            await rig.Until(Rig.Written(RunWaiting, id));
            await rig.DropRuntime();
            await rig.RuntimeEnded;
        }
        finally { release.Set(); }
        await using var again = await rig.Restart();
        Assert.False(Rig.Body((await again.Call(Context, id)).Reply!)["exitWait"]!.GetValue<bool>());
        Assert.Equal([1, 2], again.Record().Where(Rig.Written(RunClosed, id)).Select(m => Rig.Body(m)["run"]!.GetValue<int>()));
    }

    static bool SecondOpening(Stored m) => m.Message.Kind == RuntimeService.RunOpening && Rig.Body(m)["run"]!.GetValue<int>() == 2;

    static async Task ParkAndHold(Rig rig, Launching driver)
    {
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        rig.Processes.Register("probe", (_, _) => Task.FromResult(0));
        var (id, _) = await rig.Start("ready", role: "reviewer");
        await WaitFixture.Park(rig, id);
        driver.BeforeReady = new TaskCompletionSource().Task;
    }

    [Fact]
    public async Task An_opening_that_breaks_its_card_closes_after_group_proof_before_session_failure()
    {
        using var driver = new Launching(new(Rig.Provider, breaks: Scripted.NotReady));
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig);
        await rig.Until(Rig.Written(Closed, id));
        await rig.Until(Rig.Written(RunClosed, id));
        var record = rig.Record();
        var name = record.Single(m => m.Message.Kind == HalProtocol.OpenGroup).Message.Subject;
        var close = Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.InRange(close.Seq, Proof(record, name) + 1, record.Single(Rig.Written(Closed, id)).Seq - 1);
    }

    [Fact]
    public async Task An_expired_registration_recovers_without_charging_a_launch_death()
    {
        using var driver = new Launching(WaitFixture.Held());
        var store = new Rig.Recorded();
        store.FailOnce(RuntimeService.RunOpening, new Rig.Recorded.Busy());
        await using var rig = await Rig.Open(store, Rig.Machine(), Policy, [driver], runtimeLease: Policy.Backoff);
        var id = await Start(rig);
        await rig.Ran(id, 1);
        Assert.DoesNotContain(rig.Record(), Rig.Written(RunClosed, id).Invoke);
    }

    [Fact]
    public async Task A_refused_opening_fact_prevents_dispatch()
    {
        using var driver = new Launching(new(Rig.Provider));
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = RuntimeService.RunOpening }, Rig.Machine(), Policy, [driver]);
        var id = await Start(rig);
        await rig.Until(Rig.Written(Closed, id));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is HalProtocol.OpenGroup or HalProtocol.Start);
        Assert.Contains(RuntimeService.RunOpening, Rig.Body(rig.Record().Single(Rig.Written(Closed, id)))["failed"]!.ToString());
    }

    [Fact]
    public async Task A_refused_warm_launch_ends_before_the_cold_launch_of_the_same_run()
    {
        using var driver = new Launching(new(Rig.Provider, resumes: true, breaks: Scripted.RefusesMark, handsBack: false));
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Stop, id);
        var resumed = (await rig.Call(Resume, id)).Reply!;
        await rig.Until(m => m.Seq > resumed.Seq && Rig.Became(id, SessionState.WaitingOnPerson)(m));

        var record = rig.Record();
        var openings = record.Where(Rig.Written(RuntimeService.RunOpening, id)).ToList();
        Assert.Equal([(1, 1), (2, 2), (2, 2)], openings.Select(m =>
            (Rig.Body(m)["attempt"]!.GetValue<int>(), Rig.Body(m)["run"]!.GetValue<int>())));
        var names = openings.Select(m => Rig.Body(m)["launch"]!.ToString()).ToArray();
        Assert.Equal(names.Length, names.Distinct().Count());
        var starts = record.Where(m => m.Message.Kind == HalProtocol.Start).ToList();
        Assert.Equal(names.Select(Value.Of), starts.Select(m => m.Message.Attrs["group"]));
        foreach (var (i, name) in names.Index())
        {
            var open = record.Single(Rig.Written(HalProtocol.OpenGroup, name));
            Assert.True(openings[i].Seq < open.Seq && open.Seq < starts[i].Seq);
            if (i + 1 < openings.Count) Assert.True(Proof(record, name) < openings[i + 1].Seq);
        }
        Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
    }

    static long Proof(List<Stored> record, string name)
    {
        var end = record.Last(Rig.Written(HalProtocol.EndGroup, name));
        return record.Single(m => m.Message.Kind == HalProtocol.Done && m.Message.Re == end.Seq).Seq;
    }

    [Fact]
    public async Task A_resident_hand_back_settles_every_launch_before_ending_the_session()
    {
        using var driver = new Launching(new(Rig.Provider));
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig);
        await rig.Until(Rig.Written(RunClosed, id));
        await rig.Until(Rig.Written(Closed, id));
        var record = rig.Record();
        var name = record.Single(m => m.Message.Kind == HalProtocol.OpenGroup).Message.Subject;
        var close = Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.InRange(close.Seq, Proof(record, name) + 1, record.Single(Rig.Written(Closed, id)).Seq - 1);
    }

    [Fact]
    public async Task A_stop_during_cleanup_cannot_turn_a_death_into_an_interrupt()
    {
        var script = WaitFixture.Held();
        var release = new TaskCompletionSource();
        script.Disposing = () => release.Task.Wait(Patience.Token);
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig);
        await rig.Ran(id, 1);
        script.Current.Report(new Report.RunEnded("death", 1));
        await script.Closing.Task.WaitAsync(Patience.Token);
        var stop = rig.Call(Stop, id);
        try { await rig.Until(Rig.Became(id, SessionState.Stopping)); }
        finally { release.TrySetResult(); }
        Assert.Equal(CarriedOut, (await stop).Reply?.Message.Kind);
        var record = rig.Record();
        Assert.Equal("death", Rig.Body(record.Single(Rig.Written(RunClosed, id)))["cause"]!.ToString());
        Assert.Equal("cut", Rig.Body(record.Single(Rig.Written(TurnEnded, id)))["reason"]!.ToString());
    }

    [Fact]
    public async Task A_late_group_answer_clears_the_windows_wait_and_releases_the_next_run()
    {
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var script = WaitFixture.Held();
        var release = new TaskCompletionSource();
        script.Disposing = () => release.Task.Wait(Patience.Token);
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig, (_, _) => exit.Task.WaitAsync(Patience.Token));
        await rig.Ran(id, 1);
        var stopped = rig.Call(Stop, id);
        await script.Closing.Task.WaitAsync(Patience.Token);
        var resumed = rig.Call(Resume, id);
        var message = rig.Call(Say, id, "after resume");
        using var late = rig.Clock.CreateTimer(_ => script.Current.Report(new Report.RunEnded("late", 77)), null,
            Policy.Ending, Timeout.InfiniteTimeSpan);
        try
        {
            await rig.Until(Rig.Written(Say, id));
            Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == HalProtocol.EndGroup);
            await rig.Advance(Policy.Ending);
            await rig.Until(Rig.Written(RunWaiting, id));
            Assert.True(Rig.Body((await rig.Call(Context, id)).Reply!)["exitWait"]!.GetValue<bool>());
            Assert.False(stopped.IsCompleted);
            Assert.Single(driver.Machines);
        }
        finally
        {
            exit.TrySetResult(0);
            release.TrySetResult();
        }
        Assert.Equal(CarriedOut, (await stopped).Reply?.Message.Kind);
        Assert.Equal(CarriedOut, (await resumed).Reply?.Message.Kind);
        Assert.Equal(CarriedOut, (await message).Reply?.Message.Kind);
        Assert.False(Rig.Body((await rig.Call(Context, id)).Reply!)["exitWait"]!.GetValue<bool>());
        var record = rig.Record();
        var close = Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.True(record.Single(Rig.Written(RunWaiting, id)).Seq < close.Seq);
        Assert.Null(Rig.Body(close)["exit"]);
    }

    [Theory]
    [InlineData(RunWaiting)]
    [InlineData(RunClosed)]
    public async Task A_park_folds_messages_during_backoff_and_discards_late_reports(string retry)
    {
        var script = new Scripted(Rig.Provider, handsBack: false);
        var release = new TaskCompletionSource();
        if (retry == RunWaiting) script.Disposing = () => release.Task.Wait(Patience.Token);
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        rig.Store.FailOnce(retry, new Rig.Recorded.Busy());
        await rig.Call(Interrupt, id);
        rig.Clock.Now += rig.Park;
        try
        {
            if (retry == RunWaiting) await rig.Advance(Policy.Ending);
            await rig.Clock.UntilWaiting(rig.Clock.Now + Policy.Backoff, Patience.Token);
            script.Current.Report(new Report.Malformed("late"));
            var say = await rig.Call(Say, id, "during close").WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(CarriedOut, say.Reply?.Message.Kind);
            Assert.Single(driver.Machines);
        }
        finally { release.TrySetResult(); rig.Clock.Now += Policy.Backoff; }
        await rig.Ran(id, 2);
        var record = rig.Record();
        var closed = record.Single(Rig.Written(RunClosed, id));
        Assert.True(record.Single(Rig.Written(CarriedOut, id)).Seq < closed.Seq);
        if (retry == RunWaiting) Assert.True(record.Single(Rig.Written(RunWaiting, id)).Seq < closed.Seq);
        Assert.DoesNotContain(record, Rig.Written(Malformed, id).Invoke);
        Assert.Equal("during close", script.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task Live_settlement_retries_keep_the_first_lease()
    {
        const string kind = RunWaiting;
        var script = WaitFixture.Held();
        var release = new TaskCompletionSource();
        script.Disposing = () => release.Task.Wait(Patience.Token);
        var policy = Policy with { Retries = 0 };
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), policy, [script],
            runtimeLease: policy.Backoff * 2.5);
        var id = await Start(rig);
        await rig.Ran(id, 1);
        var attempts = 0;
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(m => m.Message.Kind == kind)) return;
            attempts++;
            throw new Rig.Recorded.Busy();
        };
        var ended = rig.Until(m => m.Message.Kind is Kinds.ConsumerEnded or RunClosed);
        script.Current.Report(new Report.RunEnded("death"));
        try
        {
            await script.Closing.Task.WaitAsync(Patience.Token);
            await rig.Advance(policy.Ending);
            await rig.Advance(rig.Backoff, ended);
            await rig.Advance(rig.Backoff, ended);
            await Task.WhenAny(ended, rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token)).WaitAsync(Patience.Token);
            Assert.True(ended.IsCompletedSuccessfully, $"another backoff after {attempts} attempts to write {kind}");
            Assert.Equal(RunClosed, (await ended)[^1].Message.Kind);
            Assert.Equal(3, attempts);
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task A_denied_group_end_stops_the_runtime_without_refusing_the_committed_stop()
    {
        using var driver = new Launching(new(Rig.Provider, handsBack: false));
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = HalProtocol.EndGroup }, Rig.Machine(), Policy, [driver]);
        var id = await Start(rig);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var sent = await rig.Window.SendAdmittedAsync(new Message(Stop, id) { Request = true, Key = "stop", Deadline = rig.Clock.Now + Rig.Ending });
        var ended = rig.RuntimeEnded;
        await Task.WhenAny(ended, rig.Until(m => m.Message.Kind == Kinds.ConsumerEnded)).WaitAsync(Patience.Token);
        Assert.True(ended.IsCompletedSuccessfully);
        Assert.Null(rig.Store.Ending(sent.Seq));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is RunClosed or Closed);
    }

    [Fact]
    public async Task Shutdown_leaves_the_tree_to_Hal_and_renews_the_committed_stop_until_replay()
    {
        using var driver = new Launching(new(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf));
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig, (_, killed) => new TaskCompletionSource<int>().Task.WaitAsync(killed).WaitAsync(Patience.Token));
        await rig.Ran(id, 1);
        var stop = new Message(Stop, id) { Request = true, Key = "halt", Deadline = rig.Clock.Now + Rig.Ending };
        var sent = await rig.Window.SendAdmittedAsync(stop);
        await rig.Until(Rig.Became(id, SessionState.Stopping));
        await rig.Stop();
        await rig.PastLease(id, FakeClock.Lease);
        Assert.Null(rig.Store.Ending(sent.Seq));
        Assert.Equal(1, rig.Processes.Alive);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is HalProtocol.EndGroup or RunClosed);
        await using var again = await rig.Restart();
        Assert.Equal(CarriedOut, again.Store.Ending(sent.Seq)?.Reply?.Message.Kind);
    }

    [Fact]
    public async Task An_end_reported_inside_open_bars_starts_even_before_the_reports_are_delivered()
    {
        var ending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var driver = new Launching(new(Rig.Provider, launch: hold.Task, opened: (_, sink) =>
        {
            sink.Report(new Report.RunEnded("death", 1));
            ending.SetResult();
        }));
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig);
        await ending.Task.WaitAsync(Patience.Token);
        try
        {
            var late = await driver.Machines.Single().StartAsync("probe", [], "/work/w", new Dictionary<string, string>(), Patience.Token);
            using var streams = late.Value?.Streams;
            Assert.False(late.Done);
        }
        finally { hold.SetResult(); }
        await rig.Until(Rig.Written(RunClosed, id));
        Assert.Single(rig.Record(), m => m.Message.Kind == HalProtocol.Start);
    }

    [Fact]
    public async Task A_continuation_that_started_too_late_spends_one_retry_after_its_group_ends()
    {
        var script = new Scripted(Rig.Provider, new TaskCompletionSource().Task, opened: (start, _) =>
        {
            if (start.Run == 2) throw new TimeoutException("start overdue");
        });
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig);
        await rig.Ran(id, 1);
        script.Current.Report(new Report.RunEnded("death", 1));
        await rig.Until(Rig.Written(RunClosed, id));
        await rig.Advance(Policy.Backoff);
        var close = (await rig.Until(m => Rig.Written(RunClosed, id)(m) && Rig.Body(m)["run"]!.ToString() == "2"))[^1];
        Assert.Equal(("death", "start overdue"), (Rig.Body(close)["cause"]!.ToString(), Rig.Body(close)["reason"]!.ToString()));
        Assert.True(Proof(rig.Record(), driver.Programs[1].Tree.Split('/')[0]) < close.Seq);
        await rig.Advance(Policy.Backoff);
        await rig.Ran(id, 2);
        Assert.Equal(Entry.Continue, script.Turns.Last().Input.Kind);
    }

    [Fact]
    public async Task A_machine_kept_by_a_dead_run_cannot_start_in_its_replacement()
    {
        var script = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig);
        await rig.Ran(id, 1);
        script.Current.Report(new Report.RunEnded("death", 1));
        await rig.Until(Rig.Written(RunClosed, id));
        await rig.Advance(Policy.Backoff);
        await rig.Ran(id, 2);
        var late = await driver.Machines[0].StartAsync("probe", [], "/work/w", new Dictionary<string, string>(), Patience.Token);
        using var streams = late.Value?.Streams;
        Assert.False(late.Done);
        Assert.Equal(2, rig.Record().Count(m => m.Message.Kind == HalProtocol.Start));
    }

    [Theory]
    [InlineData(HalProtocol.EndGroup, SQLITE_BUSY)]
    [InlineData(RunWaiting, SQLITE_LOCKED)]
    [InlineData(RunClosed, null)]
    [InlineData(RunWaiting, null)]
    public async Task A_failed_end_write_retries_transient_errors_and_survives_a_denied_notice(string kind, int? code)
    {
        var denied = kind == RunWaiting && code is null;
        var script = WaitFixture.Held();
        var release = new TaskCompletionSource();
        if (kind == RunWaiting) script.Disposing = () => release.Task.Wait(Patience.Token);
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = denied ? kind : null }, Rig.Machine(), Policy, [driver]);
        var id = await Start(rig);
        await rig.Ran(id, 1);
        if (!denied) rig.Store.FailOnce(kind, code is null ? new Rig.Recorded.Busy() : new SqliteException("end not recorded", code.Value));
        script.Current.Report(new Report.RunEnded("death", 1));
        try
        {
            if (kind == RunWaiting) await rig.Advance(Policy.Ending);
            var ended = rig.Until(m => m.Message.Kind is Kinds.ConsumerEnded or RunClosed);
            if (!denied) await rig.Advance(Policy.Backoff, ended);
            Assert.Equal(RunClosed, (await ended)[^1].Message.Kind);
        }
        finally { release.TrySetResult(); }
        var record = await rig.Until(Rig.Written(RunClosed, id));
        Assert.Equal("death", Rig.Body(record[^1])["cause"]!.ToString());
        if (kind == RunWaiting) Assert.Single(rig.Record(), Rig.Written(RunWaiting, id).Invoke);
        var group = Assert.Single(rig.Record(), m => m.Message.Kind == HalProtocol.EndGroup);
        if (kind == HalProtocol.EndGroup) Assert.Equal(group.At - Policy.Backoff + FakeClock.Lease, group.Message.Deadline);
        await rig.Advance(Policy.Backoff);
        await rig.Ran(id, 2);
    }

    [Theory]
    [InlineData(Configuration.ConfigurationService.Prepare)]
    [InlineData(RuntimeService.RunOpening)]
    [InlineData(HalProtocol.OpenGroup)]
    [InlineData(HalProtocol.Start)]
    public async Task A_transient_opening_write_holds_the_launch_until_it_commits(string kind)
    {
        using var driver = new Launching(WaitFixture.Held());
        await using var rig = await Rig.Open(Policy, driver);
        rig.Store.FailOnce(kind, new Rig.Recorded.Busy());
        var id = await Start(rig);
        var ran = rig.Ran(id, 1);
        await rig.Advance(Policy.Backoff, ran);
        await ran;
        Assert.Single(driver.Programs);
        Assert.Single(rig.Record(), Rig.Written(RuntimeService.RunOpening, id).Invoke);
    }

    [Fact]
    public async Task Replay_bounds_an_end_in_flight_by_the_remaining_recovery_lease()
    {
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var armed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var driver = new Launching(new(Rig.Provider, new TaskCompletionSource().Task));
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig, (_, killed) =>
        {
            killed.Register(() => throw new IOException("kill failed"));
            armed.SetResult();
            return exit.Task.WaitAsync(Patience.Token);
        });
        await armed.Task.WaitAsync(Patience.Token);
        await rig.Ran(id, 1);
        await rig.DropRuntime();
        await rig.RuntimeEnded;
        var lease = Policy.Backoff + TimeSpan.FromMilliseconds(100);
        var deadline = rig.Clock.Now + lease;
        var recovery = rig.RestartRuntime(lease);
        try
        {
            await rig.Clock.UntilWaiting(rig.Clock.Now + Policy.Backoff, Patience.Token);
            var retry = new TaskCompletionSource<Stored>(TaskCreationOptions.RunContinuationsAsynchronously);
            rig.Store.Wrote = m => { if (m.Message.Kind == HalProtocol.EndGroup) retry.TrySetResult(m); };
            rig.Clock.Now += Policy.Backoff;
            var pending = await retry.Task.WaitAsync(Patience.Token);
            Assert.True(pending.Message.Deadline <= deadline);
            rig.Clock.Now = deadline;
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recovery.WaitAsync(Patience.Token));
            Assert.True(recovery.IsCanceled);
            Assert.DoesNotContain(rig.Record(), Rig.Written(RunClosed, id).Invoke);
        }
        finally
        {
            exit.TrySetResult(0);
            try { await recovery.WaitAsync(Patience.Token); }
            catch (OperationCanceledException) when (recovery.IsCanceled) { }
        }
    }

    [Fact]
    public async Task A_failed_end_holds_the_retry_even_with_a_root_exit()
    {
        var armed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var script = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        using var driver = new Launching(script);
        await using var rig = await Rig.Open(Policy, driver);
        var id = await Start(rig, (_, killed) =>
        {
            killed.Register(() => throw new IOException("kill failed"));
            armed.SetResult();
            return new TaskCompletionSource<int>().Task.WaitAsync(killed).WaitAsync(Patience.Token);
        });
        await rig.Ran(id, 1);
        await armed.Task.WaitAsync(Patience.Token);
        rig.Processes.Register("probe", (_, _) => Task.FromResult(0));
        var other = await driver.Machines.Single().StartAsync("probe", [], "/work/w", new Dictionary<string, string>(), Patience.Token);
        using var streams = StreamRun.Value(other).Streams;
        script.Current.Report(new Report.RunEnded("death", 1));
        await rig.Advance(Policy.Backoff);
        var record = rig.Record();
        Assert.Contains(record, m => m.Message.Kind == HalProtocol.Fault);
        await rig.Until(Rig.Written(RunClosed, id));
        var settled = rig.Record();
        var name = settled.First(m => m.Message.Kind == HalProtocol.OpenGroup).Message.Subject;
        var names = settled.Where(m => m.Message.Kind == HalProtocol.EndGroup).Select(m => m.Message.Subject).ToArray();
        Assert.Equal([name, other.Value!.Tree.Split('/')[0], name], names);
        Assert.True(Proof(settled, name) < settled.Single(Rig.Written(RunClosed, id)).Seq);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restart_settles_a_launch_lost_before_ready_once_without_spending_a_retry(bool whole)
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var script = new Scripted(Rig.Provider, new TaskCompletionSource().Task, opened: (_, _) => opening.TrySetResult(), launch: hold.Task);
        using var driver = new Launching(script);
        await using var first = await Rig.Open(Policy, driver);
        var alive = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var id = await Start(first, (_, killed) =>
        {
            if (!whole) killed.Register(() => throw new IOException("kill failed"));
            alive.SetResult();
            return new TaskCompletionSource<int>().Task.WaitAsync(killed).WaitAsync(Patience.Token);
        });
        await alive.Task.WaitAsync(Patience.Token);
        await opening.Task.WaitAsync(Patience.Token);
        // A second registration committed but the runtime died before its group open.
        await first.Service.WriteAsync(new([new SessionFact.RunOpening(id, 1, 1, "unsent")], [])).WaitAsync(Patience.Token);
        await first.Service.WriteAsync(new([new SessionFact.Requested("later", "builder", new("w"), "next", null),
            new SessionFact.RunOpening("later", 1, 1, "other"), new SessionFact.Became("later", SessionState.WaitingOnPerson)], [])).WaitAsync(Patience.Token);
        await first.DropRuntime();
        await first.RuntimeEnded;
        var cut = first.Store.Load().LastSeq;
        hold.SetResult();
        if (!whole)
        {
            first.Processes.Register("probe", (_, _) => Task.FromResult(0));
            var recovery = first.RestartRuntime(beforeReplay: store =>
                store.FailOnce(RunClosed, new SqliteException("busy after proof", SQLITE_LOCKED)));
            await first.Advance(Policy.Backoff, recovery);
            await first.Advance(Policy.Backoff, recovery);
            await recovery.WaitAsync(Patience.Token);
        }
        await using var next = whole ? await first.Restart(script) : null;
        var rig = next ?? first;
        await rig.Ran(id, 1);
        var record = rig.Record();
        var lost = Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        if (!whole)
        {
            var ends = record.Where(m => m.Seq > cut && m.Message.Kind == HalProtocol.EndGroup).Select(m => m.Message.Subject).ToArray();
            Assert.Equal([ends[0], "unsent", "other", ends[0]], ends);
        }
        Assert.Equal(("lost", 1), (Rig.Body(lost)["reason"]!.ToString(), Rig.Body(lost)["run"]!.GetValue<int>()));
        Assert.Equal(2, script.Starts.Last().Run);
        Assert.Equal(Entry.Brief, Assert.Single(script.Turns).Input.Kind);
        foreach (var launch in record.Where(m => m.Seq <= cut && Rig.Written(RuntimeService.RunOpening, id)(m)))
        {
            var name = Rig.Body(launch)["launch"]!.ToString();
            if (whole) Assert.DoesNotContain(record, Rig.Written(HalProtocol.EndGroup, name).Invoke);
            else Assert.InRange(Proof(record, name), cut + 1, lost.Seq - 1);
        }
        var folded = record.Where(m => m.Seq <= lost.Seq && m.Message.Subject == id && SessionFact.Watched.Contains(m.Message.Kind))
            .Aggregate((Session?)null, (s, m) => Session.Fold(s, SessionFact.Read(m.Message)));
        Assert.Equal(0, folded!.Cuts);
        Assert.Empty(Machine.Recover(folded, new Dictionary<string, Session>()).Written);
    }
}
