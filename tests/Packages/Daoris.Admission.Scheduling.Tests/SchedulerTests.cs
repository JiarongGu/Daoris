using Daoris.Hal.Protocol;
using Daoris.Testing;

namespace Daoris.Admission.Tests;

/// <summary>What starts when, on a machine a test sets. Its readings come straight from the stand-in, as those of a host without the bus would.</summary>
public sealed class SchedulerTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(15));
    readonly List<string> waits = [];
    readonly Kept costs = new();
    readonly FakeLoad load;
    Scheduler scheduler = null!;
    Task running = null!;
    bool broken, unread;
    Action? atReading, afterReading, displayed;
    Action<string>? cleared;

    sealed class Kept : ICostStore
    {
        public byte[]? Text;
        public bool Locked;
        public Task<byte[]?> ReadAsync(CancellationToken until) =>
            Locked ? Task.FromException<byte[]?>(new IOException("the file is held")) : Task.FromResult(Text);
        public Task WriteAsync(ReadOnlyMemory<byte> costs, CancellationToken until)
        {
            Text = costs.ToArray();
            return Task.CompletedTask;
        }
    }

    public SchedulerTests()
    {
        load = new(clock) { MemoryAvailable = 0, Busy = 0 };
        Open(clock);
    }

    void Open(TimeProvider time)
    {
        scheduler?.Stop();
        scheduler = new((_, _) => Task.Run(Read), time, FakeClock.Lease, costs, (id, why) =>
        {
            if (why is null) cleared?.Invoke(id);
            else { waits.Add(id); displayed?.Invoke(); }
        });
        running = scheduler.RunAsync();
    }

    MachineReading? Read()
    {
        atReading?.Invoke();
        if (broken) throw new IOException("load unavailable");
        if (unread) return null;
        var now = load.Machine();
        MachineReading reading = new(now.MemoryTotal, now.MemoryAvailable, now.ProcessorBusy, now.ProcessorTime, now.Processors,
            new Dictionary<string, GroupUsage>(), clock.Now - DateTimeOffset.UnixEpoch);
        afterReading?.Invoke();
        return reading;
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        scheduler.Stop();
        await running.WaitAsync(bound.Token);
        bound.Dispose();
    }

    async Task<Ticket> Ask(string session, string repository = "r", string kind = "program", string key = "compile",
        long memory = 10, double processors = 0.1, TimeSpan? span = null)
    {
        var ticket = scheduler.Ask(new(kind, key, repository, session, new(memory, processors), span));
        await ticket.FirstLook.WaitAsync(bound.Token);
        return ticket;
    }

    async Task Beat(TimeSpan span)
    {
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, bound.Token);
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
        await Beat(Scheduler.Beat);
        await small.Granted.WaitAsync(bound.Token);
        Assert.False(large.Granted.IsCompleted);
        Assert.Equal(0, large.Wait!.Available);
    }

    [Fact]
    public async Task The_stop_withdraws_every_ticket_and_one_that_comes_after_it()
    {
        using var held = await Ask("one");
        using var waiting = await Ask("two");
        scheduler.Stop();
        await running.WaitAsync(bound.Token);
        using var late = scheduler.Ask(new("session", "driver", "r", "three"));
        await late.FirstLook.WaitAsync(bound.Token);
        Assert.True(waiting.Granted.IsCanceled && late.Granted.IsCanceled);
        Assert.Throws<ObjectDisposedException>(() => { _ = scheduler.InspectAsync(bound.Token); });
    }

    [Fact]
    public async Task Delay_delivering_the_baseline_does_not_shorten_the_interval_between_samples()
    {
        load.MemoryAvailable = 100;
        load.Processors = 1;
        load.Busy = 1;
        var sampled = clock.Now;
        afterReading = () => { afterReading = null; clock.Now += Scheduler.Beat / 2; };
        using var held = await Ask("one", processors: 0);
        clock.Now = sampled + Scheduler.Beat;
        using var waiting = await Ask("two", processors: 1);
        Assert.Equal(0, Assert.IsType<RoomWait>(waiting.Wait).Available);
        Assert.False(waiting.Granted.IsCompleted);
    }

    [Fact]
    public async Task A_failed_timer_change_leaves_the_judge_and_the_waiter_live()
    {
        Open(new FaultingClock(clock));
        using var held = await Ask("one");
        using var waiting = await Ask("two");
        load.MemoryAvailable = 20;
        await Beat(Scheduler.Beat);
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
                if (failed || due != Scheduler.Beat) return inner.Change(due, period);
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
        var due = clock.Now + Scheduler.Beat;
        await clock.UntilWaiting(due, bound.Token);
        clock.Now += Scheduler.Beat / 2;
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
        await Beat(Scheduler.Beat);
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
        using var attempt = scheduler.Ask(new("session", "read", "r", "two", NoWait: true));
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
        clock.Now += Scheduler.Beat;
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
        var span = Scheduler.Beat / 2;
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
        using var later = await Ask("two", span: Scheduler.Beat * 2);
        var span = Scheduler.Beat / 3;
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
        for (var elapsed = TimeSpan.Zero; elapsed < Demand.SessionPatience; elapsed += Scheduler.Beat)
            await Beat(Scheduler.Beat);
        using var small = await Ask("three", "other", "session");
        using var program = await Ask("four", memory: 100);
        Assert.True(program.Granted.IsCompletedSuccessfully);
        Assert.True((await program.Granted).Squeezed);
        using var expires = await Ask("five", memory: 200, span: Scheduler.Beat);
        Assert.Equal(200, expires.Wait!.Need);
        load.MemoryAvailable = 130;
        using var fits = await Ask("six");
        Assert.True(fits.Granted.IsCompletedSuccessfully);
        await Beat(Scheduler.Beat);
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
        unread = true;
        using var first = await Ask("one");
        using var second = await Ask("two");
        Assert.False((await second.Granted.WaitAsync(bound.Token)).Squeezed);
    }

    [Fact]
    public async Task A_fault_preserves_a_nearer_span_and_retries_an_expired_span_on_the_next_beat()
    {
        using var held = await Ask("one");
        var span = Scheduler.Beat / 2;
        using var waiting = await Ask("two", span: span);
        await clock.UntilWaiting(clock.Now + span, bound.Token);
        broken = true;
        using var later = await Ask("three");
        Assert.Equal(clock.Now + span, clock.NextDue);
        clock.Now += span;
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, bound.Token);
        Assert.False(waiting.Granted.IsCompleted);
        broken = false;
        clock.Now += Scheduler.Beat;
        Assert.True((await waiting.Granted.WaitAsync(bound.Token)).Squeezed);
    }

    [Fact]
    public async Task A_failed_load_keeps_even_the_first_ask_until_a_good_beat()
    {
        broken = true;
        using var place = await Ask("one");
        Assert.False(place.Granted.IsCompleted);
        await Beat(Scheduler.Beat);
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, bound.Token);
        broken = false;
        clock.Now += Scheduler.Beat;
        Assert.True((await place.Granted.WaitAsync(bound.Token)).Squeezed);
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
        using var next = await Ask("2", processors: 1, span: Scheduler.Beat * 2);
        Assert.Equal("processors", next.Wait?.Reading);
        Assert.Equal(0.5, next.Wait!.Available);
        load.Busy = 1;
        await Beat(Scheduler.Beat);
        using var other = await Ask("3");
        Assert.Equal(0, other.Wait!.Available);
        Assert.False(next.Granted.IsCompleted);
        await Beat(Scheduler.Beat);
        var grant = await next.Granted.WaitAsync(bound.Token);
        Assert.True(grant.Squeezed);
        Assert.Equal(Scheduler.Beat * 6, grant.Bound);
        Assert.False(other.Granted.IsCompleted);
    }

    [Fact]
    public async Task The_same_check_keeps_a_cost_for_each_project_and_borrows_one_only_until_it_has_run()
    {
        using var held = await Ask("held", key: "other");
        using (var large = await Ask("a", "large", key: "test")) large.Learn("test", new(1000, 1));
        for (var i = 0; i < 3; i++)
            using (var small = await Ask("b", "small", key: "test")) small.Learn("test", new(10, 0));
        using var again = await Ask("c", "large", key: "test");
        Assert.Equal(1100, again.Wait!.Need);
        using var small2 = await Ask("d", "small", key: "test");
        Assert.Equal(11, small2.Wait!.Need);
        using var expected = await Ask("e", "new", key: "test", memory: 40);
        Assert.Equal(40, expected.Wait!.Need);
        using var unknown = scheduler.Ask(new("program", "test", "new", "f"));
        await unknown.FirstLook.WaitAsync(bound.Token);
        Assert.Equal(11, unknown.Wait!.Need);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_session_that_goes_on_with_another_maker_keeps_its_place_or_its_turn(bool holds)
    {
        using var other = await Ask("other", kind: "session");
        if (holds) other.Dispose();
        using var moving = await Ask("moving", kind: "session", key: "one");
        Assert.Equal(holds, moving.Granted.IsCompletedSuccessfully);
        using var waiting = await Ask("waiting", kind: "session", key: "one");
        var moved = scheduler.Ask(new("session", "two", "r", "moving", new(30, 0.1)));
        moving.GiveWayTo(moved);
        await moved.FirstLook.WaitAsync(bound.Token);
        if (!holds)
        {
            Assert.Equal(30, moved.Wait!.Need);
            other.Dispose();
        }
        await moved.Granted.WaitAsync(bound.Token);
        Assert.False(waiting.Granted.IsCompleted);
        var now = (await scheduler.InspectAsync(bound.Token))!;
        Assert.Equal(["moving", "waiting"], now.Places.Select(p => p.Session));
        Assert.Equal(30, now.Places[0].Reserved!.Memory);
        moved.Dispose();
        await waiting.Granted.WaitAsync(bound.Token);
    }

    [Fact]
    public async Task Asks_that_arrive_during_a_reading_share_the_next()
    {
        using var held = await Ask("held");
        using var gate = new ManualResetEventSlim();
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readings = 0;
        atReading = () => { if (++readings == 1) { reading.SetResult(); gate.Wait(bound.Token); } };
        List<Ticket> tickets = [scheduler.Ask(new("program", "build", "r", "s0", new(10, 0.1)))];
        await reading.Task.WaitAsync(bound.Token);
        for (var i = 1; i <= 8; i++) tickets.Add(scheduler.Ask(new("program", "build", "r", $"s{i}", new(10, 0.1))));
        gate.Set();
        await Task.WhenAll(tickets.Select(t => t.FirstLook)).WaitAsync(bound.Token);
        Assert.Equal(2, readings);
        Assert.All(tickets, t => Assert.NotNull(t.Wait));
        foreach (var ticket in tickets) ticket.Dispose();
    }

    [Fact]
    public async Task Costs_nobody_can_read_are_learned_again_and_an_owner_that_leaves_holds_nothing()
    {
        costs.Text = "{"u8.ToArray();
        var first = scheduler.Ask(new("program", "compile", "r", "one"), owner: 7);
        await first.Granted.WaitAsync(bound.Token);
        first.Learn("compile", new(20, 0));
        using var waiting = await Ask("two");
        Assert.Equal(22, waiting.Wait!.Need);
        Assert.Contains("\"Memory\":20", System.Text.Encoding.UTF8.GetString(costs.Text));
        scheduler.Leave(7);
        await waiting.Granted.WaitAsync(bound.Token);
    }

    [Fact]
    public async Task Work_starts_while_the_costs_cannot_be_read_and_what_it_took_joins_the_kept_ones_once_they_can()
    {
        var kept = """{"program/compile":[{"Repository":"r","Memory":40,"Processors":0}]}"""u8.ToArray();
        (costs.Text, costs.Locked) = (kept, true);
        using var first = await Ask("one");
        Assert.True(first.Granted.IsCompletedSuccessfully);
        first.Learn("compile", new(20, 0));
        using (var unread = await Ask("two")) Assert.Equal(22, unread.Wait!.Need);
        Assert.Same(kept, costs.Text);
        costs.Locked = false;
        using var read = await Ask("three");
        Assert.Equal(44, read.Wait!.Need);
        var text = System.Text.Encoding.UTF8.GetString(costs.Text!);
        Assert.True(text.IndexOf("\"Memory\":40", StringComparison.Ordinal) is >= 0 and var before
            && before < text.IndexOf("\"Memory\":20", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Work_waits_its_own_span_only_for_a_program_that_has_to_end()
    {
        var span = Demand.SessionPatience * 4;
        using var server = await Ask("one", key: "serve");
        Assert.Null((await server.Granted.WaitAsync(bound.Token)).Bound);
        using var build = await Ask("two", span: span);
        Assert.NotNull(build.Wait);
        await Beat(Demand.SessionPatience);
        Assert.Equal((true, span), await build.Granted.WaitAsync(bound.Token) is var grant ? (grant.Squeezed, grant.Bound) : default);
        using var behind = await Ask("three", span: span);
        await Beat(Demand.SessionPatience);
        await Beat(Scheduler.Beat);
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, bound.Token);
        Assert.False(behind.Granted.IsCompleted);
    }

    [Fact]
    public void A_cost_is_known_only_where_all_of_the_work_was_measured()
    {
        GroupUsage one = new(5, 40, TimeSpan.FromSeconds(3), 0), two = new(0, 60, TimeSpan.FromSeconds(1), 0);
        var wall = TimeSpan.FromSeconds(8);
        Assert.Equal(new Cost(100, 0.5), Cost.Of([one, two], wall));
        Assert.Null(Cost.Of([one, null], wall));
        Assert.Null(Cost.Of([one, two with { Partial = true }], wall));
        Assert.Null(Cost.Of([one], TimeSpan.Zero));
        Assert.Null(Cost.Of([], wall));
    }
}
