using Daoris.Admission;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Microsoft.Data.Sqlite;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static SQLitePCL.raw;

namespace Daoris.Runtime.Tests;

public sealed class LaunchTests : IDisposable
{
    static readonly Policy Policy = new(Rig.Ending);

    // The driver can report an exit or refuse a mark while Hal still holds a live program.
    sealed class Launching(Scripted script) : IDriver, IDisposable
    {
        public List<ProgramStarted> Programs { get; } = [];
        public List<IMachine> Machines { get; } = [];
        public bool Registered { get; set; }
        public Action? Registering { get; set; }
        public Card Describe()
        {
            Registering?.Invoke();
            return Registered ? throw new InvalidOperationException("driver busy") : script.Describe();
        }

        public async Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct)
        {
            Machines.Add(machine);
            var program = StreamRun.Value(await machine.StartAsync("probe", [], start.Folder, start.Env, ct));
            Programs.Add(program);
            return await script.Open(start, sink, machine, ct);
        }

        public void Dispose()
        {
            foreach (var program in Programs) program.Streams!.Dispose();
        }
    }

    Launching driver = null!;
    readonly Scripted held = WaitFixture.Held();
    readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Dispose() => driver?.Dispose();

    [Fact]
    public async Task A_measured_run_that_lost_its_place_finishes_settlement_without_teaching_or_restarting()
    {
        await using var rig = await Launch(blockDisposal: true);
        var measured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var id = await Start(rig, (io, _) =>
        {
            io.Commit(100);
            measured.SetResult();
            return Task.FromResult(0);
        }, running: true);
        await measured.Task.WaitAsync(Patience.Token);
        var stop = rig.Call(Stop, id);
        try
        {
            await held.Closing.Task.WaitAsync(Patience.Token);
            rig.Service.LifeOf(id)!.Leave();
            rig.Clock.Now += Rig.Ending / 2;
        }
        finally { release.TrySetResult(); }
        Assert.Equal(CarriedOut, (await stop).Reply?.Message.Kind);
        await rig.Service.AttemptAsync(id).WaitAsync(Patience.Token);
        var settled = rig.Record();
        Assert.Single(settled, Rig.Written(RunOpened, id).Invoke);
        Assert.Single(settled, Rig.Written(RunClosed, id).Invoke);
        Assert.Contains(settled, Rig.Became(id, SessionState.Stopped).Invoke);

        // The next estimate is read after any sample posted by settlement.
        rig.Load.MemoryAvailable = 0;
        Task<Ticket> Ask(string session) => AdmissionService.AskAsync(rig.RuntimeHandle,
            new("session", Rig.Provider, "r", session, new(10, 0)), rig.Clock.Now + Rig.Ending, Patience.Token);
        using var holder = await Ask("holder");
        await holder.Granted.WaitAsync(Patience.Token);
        using var probe = await Ask("probe");
        await probe.FirstLook.WaitAsync(Patience.Token);
        Assert.Equal(probe.Ask.Estimate!.Memory, Assert.IsType<RoomWait>(probe.Wait).Need);
    }

    [Fact]
    public async Task A_clean_stop_teaches_the_next_session_the_sum_of_both_groups()
    {
        await using var rig = await Launch(new Scripted(Rig.Provider, new TaskCompletionSource().Task, probe: true));
        var measured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var remaining = 2;
        var first = await Start(rig, (io, _) =>
        {
            io.Commit(8L << 20);
            if (Interlocked.Decrement(ref remaining) == 0) measured.TrySetResult();
            return Task.FromResult(0);
        }, running: true);
        await measured.Task.WaitAsync(Patience.Token);
        rig.Clock.Now += Rig.Ending;
        await rig.Call(Stop, first);
        await rig.Service.AttemptAsync(first).WaitAsync(Patience.Token); // Finish releasing after the stop commit.
        rig.Processes.Register("probe", (_, _) => Task.FromResult(0));
        rig.Load.MemoryAvailable = 100L << 20;
        // Five estimates of 17.6 MiB fit. A sixth would fit if either launch went uncounted.
        for (var i = 0; i < 6; i++)
        {
            var folder = $"/work/next-{i}";
            await rig.Files.CreateFolderAsync(Hal.FilePath.Parse(folder));
            var (id, _) = await rig.Start("next", folder: folder);
            var decision = (await rig.Until(m => Rig.Became(id, SessionState.Queued)(m) || Rig.Written(TurnRan, id)(m)
                || Rig.Written(Closed, id)(m)))[^1];
            if (i < 5) Assert.Equal(TurnRan, decision.Message.Kind);
            else Assert.True(Rig.Became(id, SessionState.Queued)(decision));
        }
    }

    Task<Rig> Launch(Scripted? script = null, Rig.Recorded? store = null, Policy? policy = null, TimeSpan? lease = null,
        bool blockDisposal = false, string? settings = null)
    {
        script ??= held;
        if (blockDisposal) script.BeforeDispose = release.Task;
        driver = new(script);
        return Rig.Open(store ?? new(), settings ?? Rig.Machine(), policy ?? Policy, [driver], runtimeLease: lease);
    }

    static async Task<string> Start(Rig rig, Testing.FakeProgram? probe = null, bool running = false)
    {
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        rig.Processes.Register("probe", probe ?? ((_, _) => Task.FromResult(0)));
        return running ? await rig.Running() : (await rig.Start("build")).Id;
    }

    public static TheoryData<string, string> Boundaries()
    {
        var rows = new TheoryData<string, string>();
        foreach (var boundary in new[] { Opened, RuntimeProtocol.RunOpening, HalProtocol.OpenGroup, "opened group", HalProtocol.Start,
            "started program", RunOpened, TurnRan, "death", Stop, ChangeLimit, TurnEnded, RunWaiting, HalProtocol.EndGroup, "proof", RunClosed })
            foreach (var loss in new[] { "kernel", "cancel" }) rows.Add(boundary, loss);
        rows.Add(RunClosed, "exception");
        return rows;
    }

    [Theory, MemberData(nameof(Boundaries))]
    public async Task Settlement_survives_loss_at_each_boundary(string boundary, string loss)
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var script = new Scripted(Rig.Provider, hold.Task);
        if (boundary == RunWaiting) script.BeforeDispose = hold.Task;
        var crash = loss == "kernel";
        await using var first = await Launch(script);
        var lost = new TaskCompletionSource<Task<Rig>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        string session = "";
        var stop = boundary is Stop or ChangeLimit or TurnEnded or RunWaiting or HalProtocol.EndGroup or "proof" or RunClosed;
        first.Store.Wrote = row =>
        {
            var m = row.Message;
            if (m.Kind == Requested) session = m.Subject;
            var at = m.Kind switch
            {
                Became when Rig.Became(session, SessionState.Stopping)(row) => boundary == ChangeLimit ? ChangeLimit : Stop,
                HalProtocol.Done when m.Re is { } sent => first.Store.Get(sent)!.Message.Kind switch
                {
                    HalProtocol.OpenGroup => "opened group", HalProtocol.Start => "started program",
                    HalProtocol.EndGroup => "proof", _ => "",
                },
                HalProtocol.EndGroup when boundary == "death" => "death",
                Stop or ChangeLimit => "",
                _ => m.Kind,
            };
            if (at != boundary) return;
            first.Store.Wrote = null;
            if (loss == "cancel") first.Service.LifeOf(session)!.Cancel();
            lost.SetResult(crash ? first.Restart(new Scripted(Rig.Provider)) : null);
        };
        var id = await Start(first, (_, killed) => new TaskCompletionSource<int>().Task.WaitAsync(killed).WaitAsync(Patience.Token));
        if (stop || boundary == "death") await first.Ran(id, 1);
        if (boundary == "death") script.Current.Report(new Report.RunEnded("death"));
        var request = new Message(Stop, id) { Request = true, Key = "stop", Deadline = first.Clock.Now + FakeClock.Lease };
        if (boundary == ChangeLimit)
        {
            script.Current.End("limited");
            await first.Until(Rig.Written(Waiting, id));
            request = request with { Kind = ChangeLimit, Attrs = Attrs.None.With("onLimit", Value.List("stop")) };
        }
        if (loss == "exception") first.Store.FailOnce(boundary, new InvalidOperationException("close failed"));
        if (stop) await first.Window.SendAdmittedAsync(request).WaitAsync(Patience.Token);
        if (boundary == RunWaiting)
        {
            await script.Closing.Task.WaitAsync(Patience.Token);
            await first.Advance(Policy.Ending);
        }
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var restart = await lost.Task.WaitAsync(bound.Token);
        await using var again = restart is null ? null : await restart.WaitAsync(bound.Token);
        hold.TrySetResult();
        var active = again ?? first;
        if (stop) await active.Window.CallAsync(request).WaitAsync(bound.Token);
        else await active.Until(Rig.Became(id, SessionState.Done)).WaitAsync(bound.Token);
        Assert.Equal(0, first.Processes.Alive);
        await using var last = await active.Restart().WaitAsync(bound.Token);
        await last.Stop().WaitAsync(bound.Token);
        var facts = last.Record();
        var closes = facts.Where(Rig.Written(RunClosed, id)).ToList();
        Assert.Equal(boundary == Opened || stop ? [1] : new[] { 1, 2 }, closes.Select(m => Rig.Body(m)["run"]!.GetValue<int>()));
        Assert.DoesNotContain(closes, m => Rig.Body(m)["cause"]!.ToString() == "death");
        Assert.DoesNotContain(facts, Rig.Became(id, SessionState.Failed).Invoke);
        Assert.Equal(boundary is RunOpened or TurnRan or "death" ? 1 : 0,
            facts.Count(m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["kind"]!.ToString() == Entry.Continue));
        if (boundary != Opened)
        {
            var launch = Rig.Body(facts.First(Rig.Written(RuntimeProtocol.RunOpening, id)))["launch"]!.ToString();
            if (!crash) Assert.True(Proof(facts, launch) < closes[0].Seq);
            else if (!stop && boundary != "death") Assert.DoesNotContain(facts, Rig.Written(HalProtocol.EndGroup, launch).Invoke);
        }
        if (stop)
        {
            var verb = facts.Single(m => m.Message.Key == request.Key);
            var start = Assert.Single(first.Store.Commits, c => c.Decisions.Any(d => d.Seq == verb.Seq && d.Outcome == "started"));
            var stopping = start.Messages.Single(Rig.Became(id, SessionState.Stopping));
            Assert.Equal((verb.Seq, verb.Message.Key), (stopping.Message.Re, Rig.Body(stopping)["stopKey"]?.ToString()));
            var answer = Assert.Single(facts, m => m.Message.Re == verb.Seq && m.Message.Kind is CarriedOut or Refused);
            Assert.Equal(CarriedOut, answer.Message.Kind);
            Assert.True(closes.Single().Seq < answer.Seq);
        }
    }

    [Fact]
    public async Task Starting_uses_the_card_registered_before_the_inbox_opens()
    {
        await using var rig = await Launch(new(Rig.Provider));
        driver.Registered = true;
        await rig.Ran(await Start(rig), 1);
    }

    [Fact]
    public async Task A_late_exit_reaches_the_original_machine_after_replacement()
    {
        // Hold Hal's notification back until a new machine shares the same consumer.
        var store = new Rig.Recorded { Deny = HalProtocol.ProcEnded, DenyWhen = [new("msg.delayed", Op.Missing)] };
        var script = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var rig = await Launch(script, store);
        var id = await Start(rig, running: true);
        var tree = Assert.Single(driver.Programs).Tree;
        var owner = WaitFixture.Consumer(rig, id);
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(Patience.Token);
        var exit = driver.Machines[0].EndedAsync(tree, waiting.Token);
        script.Current.Report(new Report.RunEnded("death", 1));
        await rig.Until(Rig.Written(RunClosed, id));
        await rig.Advance(Policy.Backoff);
        await rig.Ran(id, 2);
        await StartBarred(driver.Machines[0]);
        Assert.Equal(2, rig.Record().Count(m => m.Message.Kind == HalProtocol.Start));
        await rig.HalHandle.SendAdmittedAsync(new Message(HalProtocol.ProcEnded, tree)
        {
            About = rig.Runtime,
            Attrs = Attrs.None.With("delayed", "yes").With(HalProtocol.AttrNames.Tree, tree)
                .With(HalProtocol.AttrNames.For, owner).With(HalProtocol.AttrNames.Code, 17),
        }).WaitAsync(Patience.Token);
        Assert.Equal(17, await exit.WaitAsync(Patience.Token));
        Assert.Equal(17, await driver.Machines[0].EndedAsync(tree, waiting.Token));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => driver.Machines[1].EndedAsync(tree, waiting.Token));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Losing_a_parked_opening_returns_unstarted_role_work(bool runtime)
    {
        var script = new Scripted("second", handsBack: false);
        await using var rig = await Launch(script, settings: WaitFixture.Settings);
        await ParkAndHold(rig, script);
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
        script.BeforeReady = null;
        if (runtime) await rig.RestartRuntime();
        Assert.Equal(WorkAnswer, (await answer.WaitAsync(TimeSpan.FromSeconds(10))).Reply?.Message.Kind);
        Assert.Equal(["ready", "check"], script.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task Withdrawing_role_work_during_a_registered_opening_leaves_no_retry_or_continuation()
    {
        var script = new Scripted("second", handsBack: false);
        await using var rig = await Launch(script, settings: WaitFixture.Settings);
        await ParkAndHold(rig, script);
        using var withdraw = new CancellationTokenSource();
        var work = rig.Window.CallAsync(new Message(WaitFixture.Role, "reviewer")
            { Request = true, Deadline = rig.Clock.Now.AddHours(1), Body = "review" }, cancel: withdraw.Token);
        var opening = (await rig.Until(SecondOpening))[^1];
        withdraw.Cancel();
        Assert.Equal(Kinds.Ended, (await work.WaitAsync(Patience.Token)).Word);
        var record = await rig.Until(m => m.Seq > opening.Seq && Rig.Written(RunClosed, opening.Message.Subject)(m));
        var idle = Fold(record, opening.Message.Subject);
        Assert.Equal(SessionState.WaitingOnPerson, idle.State);
        Assert.Equal(0, idle.Cuts);
        Assert.Empty(Machine.Recover(idle, new Dictionary<string, Session>()).Written);
    }

    [Fact]
    public async Task A_withdrawal_before_registration_leaves_only_the_exit_notice_to_close()
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var script = new Scripted("second", handsBack: false, breaks: Scripted.Late, opened: (start, _) =>
        {
            if (start.Run == 2) opening.SetResult();
        });
        await using var rig = await Rig.Open(WaitFixture.Settings, Policy, script);
        var (id, _) = await rig.Start("ready", role: "reviewer");
        await WaitFixture.Park(rig, id);
        script.BeforeReady = release.Task;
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
            // The notice can arrive before the first close attempt. Let that attempt consume the failure before replay.
            await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
            await rig.DropRuntime();
            await rig.RuntimeEnded;
            Assert.Single(rig.Record(), Rig.Written(RunClosed, id).Invoke);
        }
        finally { release.TrySetResult(); }
        await using var again = await rig.Restart();
        Assert.False(Rig.Body((await again.Call(Context, id)).Reply!)["exitWait"]!.GetValue<bool>());
        Assert.Equal([1, 2], again.Record().Where(Rig.Written(RunClosed, id)).Select(m => Rig.Body(m)["run"]!.GetValue<int>()));
    }

    static bool SecondOpening(Stored m) => m.Message.Kind == RuntimeProtocol.RunOpening && Rig.Body(m)["run"]!.GetValue<int>() == 2;

    static async Task ParkAndHold(Rig rig, Scripted script)
    {
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        rig.Processes.Register("probe", (_, _) => Task.FromResult(0));
        var (id, _) = await rig.Start("ready", role: "reviewer");
        await WaitFixture.Park(rig, id);
        script.BeforeReady = new TaskCompletionSource().Task;
    }

    [Fact]
    public async Task An_expired_registration_recovers_without_charging_a_launch_death()
    {
        var store = new Rig.Recorded();
        store.FailOnce(RuntimeProtocol.RunOpening, new Rig.Recorded.Busy());
        await using var rig = await Launch(store: store, lease: Policy.Backoff);
        var id = await Start(rig, running: true);
        Assert.DoesNotContain(rig.Record(), Rig.Written(RunClosed, id).Invoke);
    }

    [Fact]
    public async Task A_refused_opening_fact_prevents_dispatch()
    {
        await using var rig = await Launch(new(Rig.Provider), new Rig.Recorded { Deny = RuntimeProtocol.RunOpening });
        var id = await Start(rig);
        await rig.Until(Rig.Written(Closed, id));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is HalProtocol.OpenGroup or HalProtocol.Start);
        Assert.Contains(RuntimeProtocol.RunOpening, Rig.Body(rig.Record().Single(Rig.Written(Closed, id)))["failed"]!.ToString());
    }

    [Fact]
    public async Task A_refused_warm_launch_ends_before_the_cold_launch_of_the_same_run()
    {
        await using var rig = await Launch(new(Rig.Provider, resumes: true, breaks: Scripted.RefusesMark, handsBack: false));
        var id = await Start(rig);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Stop, id);
        var resumed = (await rig.Call(Resume, id)).Reply!;
        await rig.Until(m => m.Seq > resumed.Seq && Rig.Became(id, SessionState.WaitingOnPerson)(m));

        var record = rig.Record();
        var openings = record.Where(Rig.Written(RuntimeProtocol.RunOpening, id)).ToList();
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

    static async Task StartBarred(IMachine machine)
    {
        var late = await machine.StartAsync("probe", [], "/work/w", new Dictionary<string, string>(), Patience.Token);
        using var streams = late.Value?.Streams;
        Assert.False(late.Done);
    }

    static long Proof(List<Stored> record, string name)
    {
        var end = record.Last(Rig.Written(HalProtocol.EndGroup, name));
        return record.Single(m => m.Message.Kind == HalProtocol.Done && m.Message.Re == end.Seq).Seq;
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Scripted.NotReady)]
    public async Task Hand_back_and_card_failure_both_require_group_proof_before_session_end(string? breaks)
    {
        await using var rig = await Launch(new(Rig.Provider, breaks: breaks));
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
        await using var rig = await Launch(blockDisposal: true);
        var id = await Start(rig, running: true);
        held.Current.Report(new Report.RunEnded("death", 1));
        await held.Closing.Task.WaitAsync(Patience.Token);
        var stop = rig.Call(Stop, id);
        try { await rig.Until(Rig.Became(id, SessionState.Stopping)); }
        finally { release.TrySetResult(); }
        Assert.Equal(CarriedOut, (await stop).Reply?.Message.Kind);
        var record = rig.Record();
        Assert.Equal("death", Rig.Body(record.Single(Rig.Written(RunClosed, id)))["cause"]!.ToString());
        Assert.Equal("cut", Rig.Body(record.Single(Rig.Written(TurnEnded, id)))["reason"]!.ToString());
    }

    static Session Fold(IEnumerable<Stored> record, string id) =>
        record.Where(m => m.Message.Subject == id && SessionFact.Watched.Contains(m.Message.Kind))
            .Aggregate((Session?)null, (s, m) => Session.Fold(s, SessionFact.Read(m.Message)))!;

    [Fact]
    public async Task A_late_group_answer_clears_the_windows_wait_and_releases_the_offered_resume()
    {
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var rig = await Launch(blockDisposal: true);
        var id = await Start(rig, (_, _) => exit.Task.WaitAsync(Patience.Token), running: true);
        var stopped = rig.Call(Stop, id);
        await held.Closing.Task.WaitAsync(Patience.Token);
        var resumed = rig.Call(Resume, id);
        var message = rig.Call(Say, id, "after resume");
        using var late = rig.Clock.CreateTimer(_ => held.Current.Report(new Report.RunEnded("late", 77)), null,
            Policy.Ending, Timeout.InfiniteTimeSpan);
        try
        {
            await rig.Until(Rig.Written(Say, id));
            Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == HalProtocol.EndGroup);
            await rig.Advance(Policy.Ending);
            var stopping = Fold(await rig.Until(Rig.Written(RunWaiting, id)), id);
            Assert.Equal(SessionState.Stopping, stopping.State);
            Assert.Null(Machine.Refusal(stopping, new Verb.Resume()));
            Assert.True(Rig.Body((await rig.Call(Context, id)).Reply!)["exitWait"]!.GetValue<bool>());
            Assert.False(stopped.IsCompleted);
            Assert.Single(driver.Machines);
        }
        finally
        {
            exit.TrySetResult(0);
            release.TrySetResult();
        }
        var stopReply = (await stopped).Reply!;
        var resumeReply = (await resumed).Reply!;
        Assert.Equal(CarriedOut, stopReply.Message.Kind);
        Assert.Equal(CarriedOut, resumeReply.Message.Kind);
        Assert.Equal(CarriedOut, (await message).Reply?.Message.Kind);
        Assert.False(Rig.Body((await rig.Call(Context, id)).Reply!)["exitWait"]!.GetValue<bool>());
        var record = rig.Record();
        var close = Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.True(record.Single(Rig.Written(RunWaiting, id)).Seq < close.Seq);
        Assert.True(close.Seq < stopReply.Seq && stopReply.Seq < resumeReply.Seq);
        Assert.Null(Rig.Body(close)["exit"]);
    }

    [Theory]
    [InlineData(RunWaiting)]
    [InlineData(RunClosed)]
    public async Task A_park_folds_messages_during_backoff_and_discards_late_reports(string retry)
    {
        var script = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Launch(script, blockDisposal: retry == RunWaiting);
        var id = await Start(rig);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        rig.Store.FailOnce(retry, new Rig.Recorded.Busy());
        await rig.Call(Interrupt, id);
        var drained = GroupEnded(rig, driver.Programs.Single().Tree.Split('/')[0]);
        rig.Clock.Now += rig.Park;
        try
        {
            if (retry == RunWaiting) await rig.Advance(Policy.Ending);
            await rig.Clock.UntilWaiting(rig.Clock.Now + Policy.Backoff, Patience.Token);
            script.Current.Report(new Report.Malformed("late"));
            var say = await rig.Call(Say, id, "during close").WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(CarriedOut, say.Reply?.Message.Kind);
            Assert.Single(driver.Machines);
            await drained;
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
    public async Task Exit_notice_retries_keep_the_first_lease()
    {
        var script = WaitFixture.Held();
        script.BeforeDispose = release.Task;
        var policy = Policy with { Retries = 0 };
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), policy, [script],
            runtimeLease: policy.Backoff * 2.5);
        var id = await Start(rig, running: true);
        var attempts = 0;
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(Rig.Written(RunWaiting, id))) return;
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
            Assert.True(ended.IsCompletedSuccessfully, $"another backoff after {attempts} exit notices");
            Assert.Equal(RunClosed, (await ended)[^1].Message.Kind);
            Assert.Equal(3, attempts);
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task A_denied_group_end_stops_the_runtime_without_refusing_the_committed_stop()
    {
        await using var rig = await Launch(new(Rig.Provider, handsBack: false), new Rig.Recorded { Deny = HalProtocol.EndGroup });
        var id = await Start(rig);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var sent = await rig.Window.SendAdmittedAsync(new Message(Stop, id) { Request = true, Key = "stop", Deadline = rig.Clock.Now + Rig.Ending });
        Assert.NotNull((await rig.ExpectRestart()).InnerException);
        Assert.Null(rig.Store.Ending(sent.Seq));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is RunClosed or Closed or Kinds.ConsumerEnded);
    }

    [Fact]
    public async Task Shutdown_leaves_the_tree_to_Hal_and_renews_the_committed_stop_until_replay()
    {
        await using var rig = await Launch(new(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf));
        var id = await Start(rig, (_, killed) => new TaskCompletionSource<int>().Task.WaitAsync(killed).WaitAsync(Patience.Token), running: true);
        var stop = new Message(Stop, id) { Request = true, Key = "halt", Deadline = rig.Clock.Now + Rig.Ending };
        var sent = await rig.Window.SendAdmittedAsync(stop);
        await rig.Until(Rig.Became(id, SessionState.Stopping));
        await rig.Stop();
        await rig.PastLease(id, FakeClock.Lease);
        Assert.Null(rig.Store.Ending(sent.Seq));
        Assert.Equal(1, rig.Processes.Alive);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind is HalProtocol.EndGroup or RunClosed);
        bool claimed = false, protectedAtRegistration = false;
        rig.Store.Taken = take => { if (take.Seq == sent.Seq) claimed = true; };
        driver.Registering = () => protectedAtRegistration = claimed;
        await using var again = await rig.Restart(quit: true);
        Assert.True(protectedAtRegistration);
        Assert.Equal(0, rig.Processes.Alive);
        Assert.Equal(CarriedOut, again.Store.Ending(sent.Seq)?.Reply?.Message.Kind);
    }

    [Fact]
    public async Task An_end_reported_inside_open_bars_starts_even_before_the_reports_are_delivered()
    {
        var ending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var rig = await Launch(new(Rig.Provider, launch: hold.Task, opened: (_, sink) =>
        {
            sink.Report(new Report.RunEnded("death", 1));
            ending.SetResult();
        }));
        var id = await Start(rig);
        await ending.Task.WaitAsync(Patience.Token);
        try { await StartBarred(driver.Machines.Single()); }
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
        await using var rig = await Launch(script);
        var id = await Start(rig, running: true);
        script.Current.Report(new Report.RunEnded("death", 1));
        await rig.Until(Rig.Written(RunClosed, id));
        await rig.Advance(Policy.Backoff);
        var close = (await rig.Until(m => Rig.Written(RunClosed, id)(m) && Rig.Body(m)["run"]!.ToString() == "2"))[^1];
        Assert.Equal(("death", "start overdue"), (Rig.Body(close)["cause"]!.ToString(), Rig.Body(close)["reason"]!.ToString()));
        Assert.True(Proof(rig.Record(), driver.Programs[1].Tree.Split('/')[0]) < close.Seq);
        await rig.Advance(Policy.Backoff);
        Assert.Equal(Entry.Continue, (await rig.Input(id, 2, script)).Kind);
    }

    [Theory]
    [InlineData(HalProtocol.EndGroup)]
    [InlineData(RunWaiting)]
    public async Task Death_survives_a_busy_group_end_or_a_denied_exit_notice(string kind)
    {
        var notice = kind == RunWaiting;
        await using var rig = await Launch(store: new() { Deny = notice ? kind : null }, blockDisposal: notice);
        var id = await Start(rig, running: true);
        if (!notice) rig.Store.FailOnce(kind, new SqliteException("end not recorded", SQLITE_BUSY));
        held.Current.Report(new Report.RunEnded("death", 1));
        try
        {
            var ended = rig.Until(Rig.Written(RunClosed, id));
            await rig.Advance(notice ? Policy.Ending : Policy.Backoff, ended);
            Assert.Equal("death", Rig.Body((await ended)[^1])["cause"]!.ToString());
            var record = rig.Record();
            var group = Assert.Single(record, m => m.Message.Kind == HalProtocol.EndGroup);
            if (notice) Assert.Single(record, Rig.Written(RunWaiting, id).Invoke);
            else Assert.Equal(group.At - Policy.Backoff + FakeClock.Lease, group.Message.Deadline);
        }
        finally { release.TrySetResult(); }
        await rig.Advance(Policy.Backoff);
        await rig.Ran(id, 2);
    }

    [Theory]
    [InlineData(Configuration.ConfigurationService.Prepare)]
    [InlineData(RuntimeProtocol.RunOpening)]
    [InlineData(HalProtocol.OpenGroup)]
    [InlineData(HalProtocol.Start)]
    public async Task A_transient_opening_write_holds_the_launch_until_it_commits(string kind)
    {
        await using var rig = await Launch();
        rig.Store.FailOnce(kind, new Rig.Recorded.Busy());
        var id = await Start(rig);
        var ran = rig.Ran(id, 1);
        await rig.Advance(Policy.Backoff, ran);
        await ran;
        Assert.Single(driver.Programs);
        Assert.Single(rig.Record(), Rig.Written(RuntimeProtocol.RunOpening, id).Invoke);
    }

    [Fact]
    public async Task Replay_bounds_an_end_in_flight_by_the_remaining_recovery_lease()
    {
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var rig = await Launch();
        var id = await StartWithFailedKill(rig, exit.Task);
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

    static async Task<string> StartWithFailedKill(Rig rig, Task<int>? exit = null)
    {
        var armed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var id = await Start(rig, (_, killed) =>
        {
            killed.Register(() => throw new IOException("kill failed"));
            armed.SetResult();
            return (exit ?? new TaskCompletionSource<int>().Task.WaitAsync(killed)).WaitAsync(Patience.Token);
        });
        await armed.Task.WaitAsync(Patience.Token);
        await rig.Ran(id, 1);
        rig.Processes.Register("probe", (_, _) => Task.FromResult(0));
        return id;
    }

    // A failed write or end can arm its retry while Hal is still draining a group.
    // Advancing two seconds then would expire that group's one-second deadline.
    static async Task GroupEnded(Rig rig, string name)
    {
        var reply = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var end = Rig.Written(HalProtocol.EndGroup, name);
        long? request = null;
        rig.Store.Wrote = row =>
        {
            if (end(row)) request = row.Seq;
            if (row.Message.Re is { } sent && sent == request && row.Message.Kind is HalProtocol.Done or HalProtocol.Fault)
                reply.TrySetResult(row.Message.Kind);
        };
        Assert.Equal(HalProtocol.Done, await reply.Task.WaitAsync(Patience.Token));
    }

    [Fact]
    public async Task A_failed_end_holds_the_retry_even_with_a_root_exit()
    {
        await using var rig = await Launch();
        var id = await StartWithFailedKill(rig);
        var other = await driver.Machines.Single().StartAsync("probe", [], "/work/w", new Dictionary<string, string>(), Patience.Token);
        var second = StreamRun.Value(other);
        using var streams = second.Streams;
        var group = second.Tree.Split('/')[0];
        var drained = GroupEnded(rig, group);
        var exited = driver.Machines.Single().EndedAsync(driver.Programs.Single().Tree, Patience.Token);
        held.Current.Report(new Report.RunEnded("death", 1));
        await Task.WhenAll(drained, exited, rig.Clock.UntilWaiting(rig.Clock.Now + Policy.Backoff, Patience.Token));
        var record = rig.Record();
        Assert.Contains(record, m => m.Message.Kind == HalProtocol.Fault);
        Assert.DoesNotContain(record, Rig.Written(RunClosed, id).Invoke);
        rig.Clock.Now += Policy.Backoff;
        await rig.Until(Rig.Written(RunClosed, id));
        var settled = rig.Record();
        var name = settled.First(m => m.Message.Kind == HalProtocol.OpenGroup).Message.Subject;
        var names = settled.Where(m => m.Message.Kind == HalProtocol.EndGroup).Select(m => m.Message.Subject).ToArray();
        Assert.Equal([name, group, name], names);
        Assert.True(Proof(settled, name) < settled.Single(Rig.Written(RunClosed, id)).Seq);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Replay_dispatches_across_sessions_before_retry_and_shares_one_deadline(bool shortLease)
    {
        await using var rig = await Launch();
        var id = await StartWithFailedKill(rig);
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/other"));
        var (other, _) = await rig.Start("other", folder: "/work/other");
        await rig.Ran(other, 1);
        var groups = rig.Record().Where(m => m.Message.Kind == HalProtocol.OpenGroup).Select(m => m.Message.Subject).ToArray();
        await rig.DropRuntime();
        var drained = GroupEnded(rig, groups[1]);
        var recovery = rig.RestartRuntime(shortLease ? Policy.Backoff * 1.5 : null, store =>
            store.FailOnce(RunClosed, new SqliteException("busy after proof", SQLITE_LOCKED)));
        await drained;
        await rig.Advance(Policy.Backoff, recovery);
        if (shortLease)
        {
            var waiting = rig.Clock.UntilWaiting(rig.Clock.Now + Policy.Backoff, Patience.Token);
            await Task.WhenAny(recovery, waiting).WaitAsync(Patience.Token);
            Assert.True(recovery.IsCompleted, "a retry was scheduled beyond the recovery lease");
            await Assert.ThrowsAnyAsync<TimeoutException>(() => recovery);
        }
        else
        {
            await rig.Advance(Policy.Backoff, recovery);
            await recovery.WaitAsync(Patience.Token);
            Assert.Single(rig.Record(), Rig.Written(RunClosed, id).Invoke);
        }
        Assert.Equal([.. groups, groups[0]], rig.Record().Where(m => m.Message.Kind == HalProtocol.EndGroup).Select(m => m.Message.Subject));
    }
}
