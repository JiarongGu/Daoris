using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Admission.Tests;

public sealed class AdmissionTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly MemoryFiles files = new();
    readonly Record store = new();
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(15));
    Microkernel kernel = null!;
    FakeLoad load = null!;
    Handle caller = null!;
    AdmissionService service = null!;
    Task services = null!;
    readonly List<string> waits = [];
    Action? displayed;
    Action<string>? cleared;
    readonly Port port = new();
    FakeProcesses programs = null!;

    sealed class Record : Kernel.Tests.CommitStore
    {
        public Action<Changes>? Writing;
        public override void Commit(Changes changes)
        {
            Writing?.Invoke(changes);
            base.Commit(changes);
        }
    }

    sealed class Port : ILoad
    {
        public FakeLoad Load = null!;
        public bool Broken;
        public Action? AtReading;
        public MachineLoad Machine()
        {
            AtReading?.Invoke();
            return Broken ? throw new IOException("load unavailable") : Load.Machine();
        }
        public DiskSpace Disk(FilePath folder) => Load.Disk(folder);
    }

    public Task InitializeAsync() => Open(port);

    Microkernel Bus(IStore record) =>
        Microkernel.Open(record, clock, new([Attrs.None, Attrs.None, Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, FakeClock.Lease);

    async Task Open(ILoad? source, TimeProvider? admissionClock = null)
    {
        kernel = Bus(store);
        var hal = kernel.Attach(kernel.Members[0]);
        caller = kernel.Attach(kernel.Members[1]);
        port.Load = load = new(files, clock) { MemoryAvailable = 0, Busy = 0 };
        programs = new(files) { Clock = clock };
        var platform = await HalService.OpenAsync(hal, files, programs, source, 2, FakeClock.Lease, clock, bound.Token);
        var running = platform.RunAsync();
        service = await AdmissionService.OpenAsync(kernel.Attach(kernel.Members[2]), "/agent-home", FakeClock.Lease, admissionClock ?? clock, bound.Token,
            (id, why) =>
            {
                if (why is null) cleared?.Invoke(id);
                else { waits.Add(id); displayed?.Invoke(); }
            });
        services = Task.WhenAll(running, service.RunAsync());
    }

    public async Task DisposeAsync()
    {
        await kernel.DisposeAsync();
        await services.WaitAsync(bound.Token);
        store.Dispose();
        bound.Dispose();
    }

    async Task<Ticket> Ask(string session, string repository = "r", string kind = "program", string key = "compile",
        long memory = 10, double processors = 0.1, TimeSpan? span = null)
    {
        var ticket = await AdmissionService.AskAsync(caller, new(kind, key, repository, session, new(memory, processors), span),
            clock.Now + FakeClock.Lease, bound.Token).WaitAsync(bound.Token);
        await ticket.FirstLook.WaitAsync(bound.Token);
        return ticket;
    }

    async Task Beat(TimeSpan span)
    {
        await clock.UntilWaiting(clock.Now + AdmissionService.Beat, bound.Token);
        clock.Now += span;
    }

    [Fact]
    public async Task First_of_each_family_goes_and_a_beat_promotes_only_work_that_fits()
    {
        using var one = await Ask("1");
        using var two = await Ask("2", kind: "session");
        Assert.True(one.Granted.IsCompletedSuccessfully && two.Granted.IsCompletedSuccessfully);
        using var large = await Ask("3", memory: 30);
        using var small = await Ask("4");
        Assert.Equal("memory", small.Wait?.Reading);
        Assert.Contains("1", small.Wait!.Behind);
        load.MemoryAvailable = 30;
        await Beat(AdmissionService.Beat);
        await small.Granted.WaitAsync(bound.Token);
        Assert.False(large.Granted.IsCompleted);
        Assert.Equal(0, large.Wait!.Available);
    }

    async Task<(Handle Hal, Handle Sender, Handle Member, Task Running)> WithManualHal(Microkernel bus)
    {
        var hal = bus.Attach(bus.Members[0]);
        var sender = bus.Attach(bus.Members[1]);
        var member = bus.Attach(bus.Members[2]);
        await hal.DeclareAndJoinAsync("hal", [HalProtocol.OpenLease, HalProtocol.Load], 1, FakeClock.Lease, until: bound.Token);
        var service = await AdmissionService.OpenAsync(member, "/agent-home", FakeClock.Lease, clock, bound.Token);
        return (hal, sender, member, service.RunAsync());
    }

    [Fact]
    public async Task Neither_opening_costs_nor_taking_load_holds_its_ask_or_the_next_ask_open()
    {
        using var record = new SqliteStore(":memory:");
        await using var bus = Bus(record);
        var (hal, sender, member, running) = await WithManualHal(bus);
        Task<Ticket> Queue(string id) => AdmissionService.AskAsync(sender, new("program", "build", "repo", id),
            clock.Now + FakeClock.Lease, bound.Token);
        try
        {
            var first = Queue("one");
            var open = (await hal.ReadAsync(bound.Token))!;
            Assert.DoesNotContain(record.Load().Takes, t => t.Taker == member.Consumer);
            using var one = await first.WaitAsync(bound.Token);
            using var two = await Queue("two").WaitAsync(bound.Token);
            Assert.False(one.FirstLook.IsCompleted);
            var lease = await new HalClient(caller).OpenLeaseAsync("/work", clock.Now + FakeClock.Lease, cancel: bound.Token);
            await hal.Acknowledge(open.Receipt, new Message(HalProtocol.Done, open.Message.Message.Subject), lease.Value);
            var reading = (await hal.ReadAsync(bound.Token))!;
            using var groups = reading.Attachment;
            Assert.Equal(HalProtocol.Load, reading.Message.Message.Kind);
            Assert.DoesNotContain(record.Load().Takes, t => t.Taker == member.Consumer);
            using var three = await Queue("three").WaitAsync(bound.Token);
            Assert.False(one.Granted.IsCompleted);
            Assert.False(two.Granted.IsCompleted);
            Assert.False(three.FirstLook.IsCompleted);
            two.Dispose();
            three.Dispose();
            Assert.True(two.Granted.IsCanceled);
            var sample = await new HalClient(caller).LoadAsync([], clock.Now + FakeClock.Lease, bound.Token);
            await hal.Acknowledge(reading.Receipt, new Message(HalProtocol.Done, HalProtocol.Machine), sample.Value);
            await one.Granted.WaitAsync(bound.Token);
        }
        finally
        {
            await member.DisposeAsync();
            await running.WaitAsync(bound.Token);
        }
    }

    [Fact]
    public async Task Detaching_during_the_first_lease_request_retires_the_acknowledged_ticket()
    {
        using var record = new SqliteStore(":memory:");
        await using var bus = Bus(record);
        var (hal, sender, member, running) = await WithManualHal(bus);
        var ask = AdmissionService.AskAsync(sender, new("session", "driver", "repo", "s"), clock.Now + FakeClock.Lease, bound.Token);
        Assert.Equal(HalProtocol.OpenLease, (await hal.ReadAsync(bound.Token))!.Message.Message.Kind);
        await member.DisposeAsync();
        await sender.DisposeAsync();
        await running.WaitAsync(bound.Token);
        using var ticket = await ask.WaitAsync(bound.Token);
        Assert.True(ticket.Granted.IsCanceled);
        Assert.True(ticket.FirstLook.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_ticket_that_cannot_reach_the_stopped_judge_is_retired()
    {
        // Close the inbox deterministically before the taker posts, without racing shutdown.
        var changes = typeof(AdmissionService).GetField("changes",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(service)!;
        var writer = changes.GetType().GetProperty("Writer")!.GetValue(changes)!;
        writer.GetType().GetMethod("Complete")!.Invoke(writer, [null]);
        using var ticket = await AdmissionService.AskAsync(caller, new("session", "driver", "repo", "s"),
            clock.Now + FakeClock.Lease, bound.Token).WaitAsync(bound.Token);
        await ticket.FirstLook.WaitAsync(bound.Token);
        Assert.True(ticket.Granted.IsCanceled);
    }

    [Fact]
    public async Task A_failed_first_cost_read_retires_its_ticket_and_the_next_ask_can_open_costs()
    {
        var path = FilePath.Parse("/agent-home/admission/costs.json");
        await files.CreateFolderAsync(path);
        using var failed = await Ask("one");
        Assert.True(failed.Granted.IsCanceled);
        await files.DeleteAsync(path);
        using var retry = await Ask("two");
        Assert.True(retry.Granted.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_rolled_back_ticket_answer_returns_the_take_for_an_immediate_retry()
    {
        var attempts = 0;
        store.Writing = changes =>
        {
            if (changes.Messages.Any(m => m.Message.Kind == "admission.ticket@1") && ++attempts == 1)
                throw new IOException("answer rolled back");
        };
        using var retry = await Ask("one");
        Assert.True(retry.Granted.IsCompletedSuccessfully);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Delay_delivering_the_baseline_does_not_shorten_the_interval_between_samples()
    {
        load.MemoryAvailable = 100;
        load.Processors = 1;
        load.Busy = 1;
        var sampled = clock.Now;
        store.Writing = changes =>
        {
            if (!changes.Messages.Any(m => m.Message is { Kind: HalProtocol.Done, Subject: HalProtocol.Machine })) return;
            store.Writing = null;
            clock.Now += AdmissionService.Beat / 2;
        };
        using var held = await Ask("one", processors: 0);
        clock.Now = sampled + AdmissionService.Beat;
        using var waiting = await Ask("two", processors: 1);
        Assert.Equal(0, Assert.IsType<RoomWait>(waiting.Wait).Available);
        Assert.False(waiting.Granted.IsCompleted);
    }

    [Fact]
    public async Task A_failed_timer_change_leaves_the_judge_and_the_waiter_live()
    {
        await kernel.DisposeAsync();
        await services.WaitAsync(bound.Token);
        await Open(port, new FaultingClock(clock));
        using var held = await Ask("one");
        using var waiting = await Ask("two");
        load.MemoryAvailable = 20;
        await Beat(AdmissionService.Beat);
        await waiting.Granted.WaitAsync(bound.Token);
        using var next = await Ask("three");
        Assert.NotNull(next.Wait);
    }

    sealed class FaultingClock(FakeClock time) : TimeProvider
    {
        public override long TimestampFrequency => time.TimestampFrequency;
        public override long GetTimestamp() => time.GetTimestamp();
        public override DateTimeOffset GetUtcNow() => time.Now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period) =>
            new FaultingTimer(time.CreateTimer(callback, state, due, period));

        sealed class FaultingTimer(ITimer inner) : ITimer
        {
            bool failed;
            public bool Change(TimeSpan due, TimeSpan period)
            {
                if (failed || due != AdmissionService.Beat) return inner.Change(due, period);
                failed = true;
                throw new InvalidOperationException("could not arm the beat");
            }
            public void Dispose() => inner.Dispose();
            public ValueTask DisposeAsync() => inner.DisposeAsync();
        }
    }

    [Fact]
    public async Task Later_traffic_cannot_push_back_the_beat_of_an_existing_wait()
    {
        using var held = await Ask("1");
        using var waiting = await Ask("2");
        var due = clock.Now + AdmissionService.Beat;
        await clock.UntilWaiting(due, bound.Token);
        clock.Now += AdmissionService.Beat / 2;
        using var later = await Ask("3");
        Assert.Equal(due, clock.NextDue);
        load.MemoryAvailable = 20;
        clock.Now = due;
        await waiting.Granted.WaitAsync(bound.Token);
    }

    [Fact]
    public async Task Every_grant_reorders_by_repository_then_session_then_age()
    {
        using var busy = await Ask("same");
        using var oldest = await Ask("same");
        using var older = await Ask("other");
        using var newer = await Ask("third");
        using var outside = await Ask("elsewhere", "b");
        load.MemoryAvailable = 20;
        await Beat(AdmissionService.Beat);
        await outside.Granted.WaitAsync(bound.Token);
        foreach (var (winner, next) in new[] { (outside, older), (older, newer), (newer, oldest) })
        {
            Assert.False(next.Granted.IsCompleted);
            winner.Dispose();
            await next.Granted.WaitAsync(bound.Token);
        }
    }

    [Fact]
    public async Task An_unsuccessful_try_never_occupies_or_displays_a_wait()
    {
        using var first = await Ask("one", kind: "session");
        using var attempt = await AdmissionService.AskAsync(caller, new("session", "read", "r", "two", NoWait: true),
            clock.Now + FakeClock.Lease, bound.Token);
        await attempt.FirstLook.WaitAsync(bound.Token);
        Assert.True(attempt.Granted.IsCanceled);
        Assert.Empty(waits);
        first.Dispose();
        using var next = await Ask("three", kind: "session");
        Assert.True(next.Granted.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task An_idle_interval_before_launch_cannot_spend_the_same_processor_twice()
    {
        load.MemoryAvailable = 100;
        load.Processors = 1;
        using var first = await Ask("one", processors: 1);
        clock.Now += AdmissionService.Beat;
        using var next = await Ask("two", processors: 1);
        Assert.Equal(0, Assert.IsType<RoomWait>(next.Wait).Available);
        first.Dispose();
        await next.Granted.WaitAsync(bound.Token);
    }

    [Fact]
    public async Task A_span_crossed_while_publishing_the_wait_is_due_immediately()
    {
        using var program = await Ask("program");
        using var session = await Ask("session", kind: "session");
        using var waiting = await Ask("waiting", kind: "session");
        var span = AdmissionService.Beat / 2;
        load.MemoryAvailable = 21;
        displayed = () => { displayed = null; clock.Now += span; };
        using var due = await Ask("due", span: span);
        Assert.True((await due.Granted.WaitAsync(bound.Token)).Squeezed);
        Assert.False(waiting.Granted.IsCompleted);
    }

    [Fact]
    public async Task The_earliest_span_wakes_before_the_beat()
    {
        using var held = await Ask("one");
        using var later = await Ask("two", span: AdmissionService.Beat * 2);
        var span = AdmissionService.Beat / 3;
        using var sooner = await Ask("three", span: span);
        Assert.Equal(clock.Now + span, clock.NextDue);
        clock.Now += span;
        Assert.True((await sooner.Granted.WaitAsync(bound.Token)).Squeezed);
        Assert.False(later.Granted.IsCompleted);
    }

    [Fact]
    public async Task An_old_session_blocks_later_sessions_but_programs_still_go_first_on_fit_or_at_expiry()
    {
        using var held = await Ask("one", kind: "session");
        using var large = await Ask("two", kind: "session", memory: 100);
        load.MemoryAvailable = 30;
        using var passing = await Ask("before", kind: "session");
        Assert.True(passing.Granted.IsCompletedSuccessfully);
        for (var elapsed = TimeSpan.Zero; elapsed < Demand.SessionPatience; elapsed += AdmissionService.Beat)
            await Beat(AdmissionService.Beat);
        using var small = await Ask("three", "other", "session");
        using var program = await Ask("four", memory: 100);
        Assert.True(program.Granted.IsCompletedSuccessfully);
        Assert.True((await program.Granted).Squeezed);
        using var expires = await Ask("five", memory: 200, span: AdmissionService.Beat);
        Assert.Equal(200, expires.Wait!.Need);
        load.MemoryAvailable = 130;
        using var fits = await Ask("six");
        Assert.True(fits.Granted.IsCompletedSuccessfully);
        await Beat(AdmissionService.Beat);
        Assert.True((await expires.Granted.WaitAsync(bound.Token)).Squeezed);
        Assert.False(small.Granted.IsCompleted);
        Assert.Contains("two", small.Wait!.Behind);
        Assert.Equal(large.Wait!.Need, small.Wait.Need);
        passing.Dispose();
        held.Dispose();
        Assert.True((await large.Granted.WaitAsync(bound.Token)).Squeezed);
        Assert.False(small.Granted.IsCompleted);
    }

    [Fact]
    public async Task Withdrawal_while_the_wait_is_cleared_beats_the_pending_grant()
    {
        using var held = await Ask("held", kind: "session");
        using var waiting = await Ask("waiting", kind: "session");
        cleared = id => { if (id == waiting.Ask.Session) waiting.Dispose(); };
        held.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.Granted.WaitAsync(bound.Token));
        Assert.True(waiting.Granted.IsCanceled);
        using var next = await Ask("next", kind: "session");
        await next.Granted.WaitAsync(bound.Token);
        next.Dispose();
        Assert.True(next.Granted.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Without_a_load_port_every_ask_goes_without_a_squeeze()
    {
        await kernel.DisposeAsync();
        await services.WaitAsync(bound.Token);
        await Open(null);
        using var first = await Ask("one");
        using var second = await Ask("two");
        Assert.False((await second.Granted.WaitAsync(bound.Token)).Squeezed);
    }

    [Fact]
    public async Task A_fault_preserves_a_nearer_span_and_retries_an_expired_span_on_the_next_beat()
    {
        using var held = await Ask("one");
        var span = AdmissionService.Beat / 2;
        using var waiting = await Ask("two", span: span);
        await clock.UntilWaiting(clock.Now + span, bound.Token);
        port.Broken = true;
        using var later = await Ask("three");
        Assert.Equal(clock.Now + span, clock.NextDue);
        clock.Now += span;
        await clock.UntilWaiting(clock.Now + AdmissionService.Beat, bound.Token);
        Assert.False(waiting.Granted.IsCompleted);
        port.Broken = false;
        clock.Now += AdmissionService.Beat;
        Assert.True((await waiting.Granted.WaitAsync(bound.Token)).Squeezed);
    }

    [Fact]
    public async Task A_failed_load_keeps_even_the_first_ask_until_a_good_beat()
    {
        port.Broken = true;
        using var place = await Ask("one");
        Assert.False(place.Granted.IsCompleted);
        await Beat(AdmissionService.Beat);
        await clock.UntilWaiting(clock.Now + AdmissionService.Beat, bound.Token);
        port.Broken = false;
        clock.Now += AdmissionService.Beat;
        Assert.True((await place.Granted.WaitAsync(bound.Token)).Squeezed);
    }

    [Fact]
    public async Task A_failed_cost_write_keeps_the_sample_and_the_service()
    {
        using var place = await Ask("one");
        await files.CreateFolderAsync(FilePath.Parse("/agent-home/admission/costs.json"));
        place.Learn(place.Ask.Key, new(100, 0));
        place.Dispose();
        using var held = await Ask("two", key: "other");
        using var learned = await Ask("three");
        Assert.Equal(110, learned.Wait!.Need);
    }

    [Fact]
    public async Task Learning_improves_the_next_estimate_without_repricing_a_holder()
    {
        load.MemoryAvailable = 50;
        using var held = await Ask("one", memory: 40);
        held.Learn(held.Ask.Key, new(15, 0));
        using var waiting = await Ask("two");
        Assert.Equal(17, waiting.Wait!.Need);
        Assert.Equal(10, waiting.Wait.Available);
    }

    [Fact]
    public async Task Unchanged_counters_keep_new_grants_charged_then_busy_time_and_the_asks_own_span_decide()
    {
        load.MemoryAvailable = 1000;
        load.Processors = 2;
        using var busy = await Ask("1", processors: 1.5);
        using var next = await Ask("2", processors: 1, span: AdmissionService.Beat * 2);
        Assert.Equal("processors", next.Wait?.Reading);
        Assert.Equal(0.5, next.Wait!.Available);
        load.Busy = 1;
        await Beat(AdmissionService.Beat);
        using var other = await Ask("3");
        Assert.Equal(0, other.Wait!.Available);
        Assert.False(next.Granted.IsCompleted);
        await Beat(AdmissionService.Beat);
        var grant = await next.Granted.WaitAsync(bound.Token);
        Assert.True(grant.Squeezed);
        Assert.Equal(AdmissionService.Beat * 6, grant.Bound);
        Assert.False(other.Granted.IsCompleted);
    }

    [Fact]
    public async Task Only_completed_measurements_return_after_restart_with_the_largest_of_the_last_three_per_key()
    {
        foreach (var peak in new[] { 900, 200, 100, 50, 800 })
        {
            using var ticket = await Ask("s");
            if (peak != 800) ticket.Learn(ticket.Ask.Key, new(peak, 0.5));
        }
        await kernel.DisposeAsync();
        await services.WaitAsync(bound.Token);
        await InitializeAsync();
        using var first = await Ask("one", key: "other");
        using var learned = await Ask("two");
        Assert.Equal(220, learned.Wait!.Need, 6);
        using var different = await Ask("three", key: "lint");
        Assert.Equal(10, different.Wait!.Need);
        using var session = await Ask("four", kind: "session");
        Assert.True(session.Granted.IsCompletedSuccessfully);
        load.MemoryAvailable = 1000;
        load.Busy = 0.95;
        await Beat(AdmissionService.Beat);
        using var small = await Ask("five", key: "lint");
        Assert.Equal(0.55, Assert.IsType<RoomWait>(learned.Wait).Need, 6);
        Assert.True(small.Granted.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Live_usage_offsets_only_the_matching_charge_over_the_same_interval()
    {
        const long mib = 1L << 20;
        load.Processors = 2;
        load.Busy = 0.25;
        using var held = await Ask("one", memory: 10 * mib, processors: 1);
        var hal = new HalClient(caller);
        var deadline = clock.Now + FakeClock.Lease;
        var group = (await hal.OpenGroupAsync("job", deadline, cancel: bound.Token)).Value!.Group;
        held.Track(group);
        programs.Register("work", (io, ct) =>
        {
            // Grow as Hal reads the machine. Only the next look may credit these bytes.
            port.AtReading = () => { io.Commit(mib); port.AtReading = null; };
            return Behaviour.Run(io, ct);
        });
        await files.CreateFolderAsync(FilePath.Parse("/work"));
        var started = await hal.StartAsync("work", ["alloc 7; busy 250; print ready; hang"], "/work", new Dictionary<string, string>(),
            deadline, group: group, cancel: bound.Token);
        using var streams = started.Value!.Streams!;
        Assert.Equal("ready", await new StreamReader(streams.Output).ReadLineAsync(bound.Token));
        load.MemoryAvailable = 13 * mib;
        var shortGap = TimeSpan.FromMilliseconds(1);
        clock.Now += shortGap;
        using var large = await Ask("large", memory: 12 * mib);
        Assert.Equal(10 * mib, large.Wait!.Available);
        using var early = await Ask("early", processors: 2);
        Assert.Equal(1, early.Wait!.Available);
        clock.Now += AdmissionService.Beat - shortGap;
        using var cpu = await Ask("cpu", processors: 1);
        Assert.Equal(0.75, cpu.Wait!.Available);
        Assert.Equal(11 * mib, large.Wait!.Available);
        using var fits = await Ask("fits", memory: 11 * mib, processors: 0.75);
        Assert.True(fits.Granted.IsCompletedSuccessfully);
        fits.Dispose();
        using var fence = await Ask("fence", memory: 100 * mib);
        await clock.UntilWaiting(clock.Now + shortGap, bound.Token);
        clock.Now += shortGap;
        await clock.UntilWaiting(clock.Now + AdmissionService.Beat, bound.Token);
        Assert.Equal(0.75, cpu.Wait!.Available);
        await Beat(AdmissionService.Beat);
        await clock.UntilWaiting(clock.Now + AdmissionService.Beat, bound.Token);
        Assert.Equal(0.5, cpu.Wait!.Available); // No more processor time in the second interval.
        await hal.EndGroupAsync(group, deadline, bound.Token);
        held.Finished(group);
    }
}
