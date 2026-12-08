using System.Globalization;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Kernel.Tests;

public class SchedulerTests
{
    const long GB = TestMachine.GB;

    static CancellationToken Bound() => new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token;
    static string Gb(long bytes) => (bytes / (double)GB).ToString("F1", CultureInfo.InvariantCulture);

    sealed class Rig : IDisposable
    {
        public readonly Scratch Scratch = new();
        public readonly TestMachine Machine = new();
        public readonly FakeClock Clock = new();
        public readonly Scheduler Scheduler;

        public Rig(long? memory = null)
        {
            Machine.Memory = memory ?? Machine.Memory;
            Scheduler = new Scheduler(Machine, Clock, new FileStore(Scratch.Sub("costs")));
        }

        public Scheduler Again() => new(Machine, Clock, new FileStore(Scratch.Sub("costs")));

        public void Dispose() => Scratch.Dispose();
    }

    static AdmissionRequest Check(string name, string repo = "r", string? session = null, int minutes = 15) =>
        new(AdmissionRequest.Check, session ?? name, name, TimeSpan.FromMinutes(minutes)) { Repo = repo };

    static AdmissionRequest Session(string name, string repo = "r", string? session = null, int minutes = 30) =>
        new(AdmissionRequest.Session, session ?? name, name, TimeSpan.FromMinutes(minutes)) { Repo = repo };

    static AdmissionRequest Copy(string name, string repo = "r", int minutes = 15) => new(AdmissionRequest.Copy, "copies", name, TimeSpan.FromMinutes(minutes)) { Repo = repo, Path = "somewhere" };

    /// <summary>What the scheduler judges the ask to need, as it says it to a waiting ask: asked beside something held, on a machine that reads no room, then withdrawn.</summary>
    static async Task<string> Need(Scheduler scheduler, TestMachine machine, AdmissionRequest ask)
    {
        var room = machine.Memory;
        machine.Memory = 1;
        await using var held = await scheduler.TakeAsync(Check("held-while-asking"), Bound());   // never taught, so it costs nothing to learn
        using var withdraw = new CancellationTokenSource();
        var waiting = scheduler.TakeAsync(ask, withdraw.Token);
        var need = scheduler.Wait(ask.Kind, ask.Holder)!.Value.Why.Args!["need"];
        withdraw.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        machine.Memory = room;
        return need;
    }

    static async Task Ran(Scheduler scheduler, AdmissionRequest ask, Cost used)
    {
        await using var run = await scheduler.TakeAsync(ask, Bound());
        run.Spent(used);
        run.Teach();
    }

    [Fact]
    public async Task With_nothing_held_an_ask_is_admitted_whatever_the_reading_and_with_something_held_it_waits_on_memory_until_the_reading_rises()
    {
        using var rig = new Rig(memory: GB / 2);
        await using var first = await rig.Scheduler.TakeAsync(Check("a"), Bound());   // nothing of Daoris's held: admitted on a reading far under its cost

        var ask = Check("b");
        var second = rig.Scheduler.TakeAsync(ask, Bound());
        Assert.False(second.IsCompleted);
        var why = rig.Scheduler.Wait(ask.Kind, ask.Holder)!.Value.Why;
        Assert.Equal(MachineWords.WaitsMemory, why.Key);
        Assert.Equal(Gb(Scheduler.CheckPrior.Memory), why.Args!["need"]);
        Assert.Equal("0.0", why.Args["free"]);   // the free memory less what the first has yet to climb, never the raw reading

        rig.Machine.Memory = 8 * GB;
        rig.Scheduler.Look();
        await using var got = await second.WaitAsync(Bound());
        Assert.False(got.Squeezed);
    }

    [Fact]
    public async Task The_scheduler_lists_what_runs_and_what_waits_with_its_reason_and_its_bound_and_the_reading_it_judged_on_and_leaves_its_keys_out()
    {
        using var rig = new Rig(memory: GB / 2);
        await using var first = await rig.Scheduler.TakeAsync(Session("one", "alpha"), Bound());
        await using var key = await rig.Scheduler.TakeAsync(AdmissionRequest.Key("landing:main", "one"), Bound());
        var second = rig.Scheduler.TakeAsync(Session("two", "beta", minutes: 20), Bound());

        var (items, reading) = rig.Scheduler.Items();

        Assert.Equal([("session", "one", false), ("session", "two", true)], items.Select(i => (i.Kind, i.Name, i.Waiting)));   // the keys are the landing's own words
        var waiting = items[1];
        Assert.Equal((MachineWords.WaitsMemory, rig.Clock.Now.AddMinutes(20), "beta"), (waiting.Why!.Key, waiting.Until, waiting.Repo));   // the bound it starts anyway at
        Assert.Null(items[0].Why);
        Assert.Equal(GB / 2, reading.MemoryFree);
        rig.Machine.Memory = 8 * GB;
        rig.Scheduler.Look();
        await using var got = await second.WaitAsync(Bound());
        Assert.All(rig.Scheduler.Items().Items, i => Assert.False(i.Waiting));
    }

    [Fact]
    public async Task Two_asks_on_one_reading_are_not_both_admitted_where_the_first_has_still_to_climb()
    {
        using var rig = new Rig(memory: Scheduler.CheckPrior.Memory * 7 / 4);
        await using var first = await rig.Scheduler.TakeAsync(Check("a"), Bound());
        var second = rig.Scheduler.TakeAsync(Check("b"), Bound());
        Assert.False(second.IsCompleted);   // what the reading shows free is not all free: the first has yet to reach its peak

        first.Spent(Scheduler.CheckPrior);   // it has reached it, and the reading has it already
        rig.Scheduler.Look();
        await using var got = await second.WaitAsync(Bound());
    }

    [Fact]
    public async Task A_runs_peak_is_the_next_asks_cost_a_tenth_over_and_a_key_never_run_takes_the_prior_never_another_keys_cost()
    {
        using var rig = new Rig();
        Assert.Equal(Gb(Scheduler.CheckPrior.Memory), await Need(rig.Scheduler, rig.Machine, Check("tests")));   // nothing has run

        foreach (var peak in new[] { 6L, 1, 1, 1 }) await Ran(rig.Scheduler, Check("tests"), new Cost(peak * GB, 3));
        Assert.Equal("1.1", await Need(rig.Again(), rig.Machine, Check("tests")));   // the largest of the last three, a tenth over, kept in the home

        await Ran(rig.Scheduler, Check("slow", repo: "elsewhere"), new Cost(40 * GB, 1));
        Assert.Equal(Gb(Scheduler.CheckPrior.Memory), await Need(rig.Scheduler, rig.Machine, Check("never-run")));   // 40 GB is another key's
    }

    [Fact]
    public async Task Runs_that_were_not_taught_leave_the_learned_cost_as_it_was()
    {
        using var rig = new Rig();
        await Ran(rig.Scheduler, Check("tests"), new Cost(3 * GB, 2));
        for (var killed = 0; killed < 3; killed++)
            await using (var run = await rig.Scheduler.TakeAsync(Check("tests"), Bound())) run.Spent(new Cost(60 * GB, 16));   // a stop, a kill, an early red: it ended on no answer of its own
        Assert.Equal("3.3", await Need(rig.Scheduler, rig.Machine, Check("tests")));
    }

    [Fact]
    public async Task A_small_repositorys_copy_is_admitted_beside_a_large_ones_history()
    {
        using var rig = new Rig();
        await Ran(rig.Scheduler, Copy("slot", repo: "large"), new Cost(0, 0, 40 * GB));

        rig.Machine.Disk = GB;
        await using var small = await rig.Scheduler.TakeAsync(Copy("slot", repo: "small") with { Estimate = new Cost(0, 0, 1000) }, Bound());   // the repository's own size, not 40 GB
    }

    [Fact]
    public async Task A_failing_cost_write_still_wakes_the_next_waiter()
    {
        using var rig = new Rig();
        Directory.CreateDirectory(Path.Combine(rig.Scratch.Sub("costs"), "costs.json"));
        var holder = await rig.Scheduler.TakeAsync(AdmissionRequest.Key("k", "holder"), Bound());
        var next = rig.Scheduler.TakeAsync(AdmissionRequest.Key("k", "next"), Bound());
        var run = await rig.Scheduler.TakeAsync(Check("tests"), Bound());
        run.Spent(new Cost(GB, 1));
        run.Teach();

        await run.DisposeAsync();   // the write fails and is dropped
        await holder.DisposeAsync();
        await using var got = await next.WaitAsync(Bound());
    }

    [Fact]
    public async Task A_wait_past_its_patience_is_admitted_squeezed_and_says_so()
    {
        using var rig = new Rig(memory: GB / 2);
        await using var first = await rig.Scheduler.TakeAsync(Check("a"), Bound());
        var second = rig.Scheduler.TakeAsync(Check("b", minutes: 10), Bound());

        rig.Clock.Now += TimeSpan.FromMinutes(11);
        rig.Scheduler.Look();
        await using var got = await second.WaitAsync(Bound());
        Assert.True(got.Squeezed);
    }

    [Fact]
    public async Task A_disk_wait_past_its_patience_counted_from_its_own_ask_is_refused_with_the_disk_words()
    {
        using var rig = new Rig();
        rig.Machine.Disk = 0;
        var start = rig.Clock.Now;
        var first = rig.Scheduler.TakeAsync(Copy("k-1", minutes: 10) with { Since = start }, Bound());
        rig.Clock.Now += TimeSpan.FromMinutes(11);
        var late = rig.Scheduler.TakeAsync(Copy("k-2", minutes: 10) with { Since = start }, Bound());   // asked later, but its take began with the first's

        var refused = await Assert.ThrowsAsync<Scheduler.Refused>(() => late);
        Assert.Equal(MachineWords.WaitsDisk, refused.Reason.Key);
        await Assert.ThrowsAsync<Scheduler.Refused>(() => first);
    }

    [Fact]
    public async Task A_short_stretch_of_the_processors_stretches_a_checks_span_to_at_most_three_times_its_minutes()
    {
        using var rig = new Rig();
        var span = TimeSpan.FromMinutes(10);
        rig.Machine.Idle = 100;
        await using (var roomy = await rig.Scheduler.TakeAsync(Check("a"), Bound())) Assert.Equal(span, roomy.Stretch(span));
        rig.Machine.Idle = Scheduler.CheckPrior.Processors / 2;   // half of what it needs: twice the time
        await using (var half = await rig.Scheduler.TakeAsync(Check("b"), Bound())) Assert.Equal(span * 2, half.Stretch(span));
        rig.Machine.Idle = 0.01;
        await using (var starved = await rig.Scheduler.TakeAsync(Check("c"), Bound())) Assert.Equal(span * 3, starved.Stretch(span));
    }

    [Fact]
    public async Task The_stretch_is_taken_from_the_shortfall_the_judge_saw_not_the_raw_reading()
    {
        using var rig = new Rig();
        rig.Machine.Idle = Scheduler.CheckPrior.Processors * 3 / 2;   // 3 idle: room for one, and the raw reading would say room for this one too
        rig.Machine.At = rig.Clock.Now - TimeSpan.FromSeconds(1);   // read before the first was admitted
        await using var first = await rig.Scheduler.TakeAsync(Check("a"), Bound());
        var second = rig.Scheduler.TakeAsync(Check("b", minutes: 10), Bound());
        Assert.False(second.IsCompleted);

        rig.Clock.Now += TimeSpan.FromMinutes(11);
        rig.Scheduler.Look();
        await using var got = await second.WaitAsync(Bound());
        Assert.True(got.Squeezed);
        Assert.Equal(TimeSpan.FromMinutes(20), got.Stretch(TimeSpan.FromMinutes(10)));   // 1 idle of the 2 it needs
    }

    [Fact]
    public async Task Of_two_repositories_waiting_the_one_holding_less_goes_first()
    {
        using var rig = new Rig(memory: GB);
        await using var held = await rig.Scheduler.TakeAsync(Check("held", repo: "a"), Bound());
        held.Spent(Scheduler.CheckPrior);
        var older = rig.Scheduler.TakeAsync(Check("older", repo: "a"), Bound());
        rig.Clock.Now += TimeSpan.FromSeconds(1);
        var other = rig.Scheduler.TakeAsync(Check("newer", repo: "b"), Bound());

        rig.Machine.Memory = Scheduler.CheckPrior.Memory * 3 / 2;   // room for one more, not two
        rig.Scheduler.Look();
        Assert.True(other.IsCompleted);
        Assert.False(older.IsCompleted);
        await (await other).DisposeAsync();
    }

    [Fact]
    public async Task Of_two_sessions_of_one_repository_waiting_the_one_holding_less_goes_first_and_then_the_oldest()
    {
        using var rig = new Rig(memory: GB);
        await using var held = await rig.Scheduler.TakeAsync(Check("held", session: "s1"), Bound());
        held.Spent(Scheduler.CheckPrior);
        var older = rig.Scheduler.TakeAsync(Check("older", session: "s1"), Bound());
        rig.Clock.Now += TimeSpan.FromSeconds(1);
        var newer = rig.Scheduler.TakeAsync(Check("newer", session: "s2"), Bound());
        rig.Clock.Now += TimeSpan.FromSeconds(1);
        var newest = rig.Scheduler.TakeAsync(Check("newest", session: "s3"), Bound());

        rig.Machine.Memory = Scheduler.CheckPrior.Memory * 3 / 2;   // room for one more, not two
        rig.Scheduler.Look();
        Assert.True(newer.IsCompleted);   // s2 and s3 hold nothing and s1 holds one; of those two, the older ask
        Assert.False(newest.IsCompleted);
        Assert.False(older.IsCompleted);
        await (await newer).DisposeAsync();
    }

    [Fact]
    public async Task A_key_has_one_holder_is_served_in_the_order_asked_a_since_keeps_a_place_across_a_restart_and_a_cancelled_wait_leaves_the_queue()
    {
        using var rig = new Rig();
        var start = rig.Clock.Now;
        var holder = await rig.Scheduler.TakeAsync(AdmissionRequest.Key("land.r.main", "holder"), Bound());
        rig.Clock.Now += TimeSpan.FromMinutes(1);
        var late = rig.Scheduler.TakeAsync(AdmissionRequest.Key("land.r.main", "late"), Bound());
        using var cancel = new CancellationTokenSource();
        var restarted = rig.Scheduler.TakeAsync(AdmissionRequest.Key("land.r.main", "restarted") with { Since = start + TimeSpan.FromSeconds(1) }, cancel.Token);
        Assert.Equal([("holder", 0), ("restarted", 1), ("late", 2)], rig.Scheduler.Of("land.r.main").Select(v => (v.Holder, v.Position)));

        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => restarted);
        Assert.Equal([("holder", 0), ("late", 1)], rig.Scheduler.Of("land.r.main").Select(v => (v.Holder, v.Position)));
        Assert.False(late.IsCompleted);

        await holder.DisposeAsync();   // the release wakes the next: no look is asked for
        await using var got = await late.WaitAsync(Bound());
        Assert.Equal([("late", 0)], rig.Scheduler.Of("land.r.main").Select(v => (v.Holder, v.Position)));
    }

    [Fact]
    public async Task A_wait_on_the_measure_reads_it_again_at_the_beat_with_nothing_else_to_wake_it()
    {
        using var rig = new Rig(memory: GB / 2);
        await using var first = await rig.Scheduler.TakeAsync(Check("a"), Bound());
        var second = rig.Scheduler.TakeAsync(Check("b"), Bound());
        await rig.Clock.UntilWaiting(rig.Clock.Now + Scheduler.Beat, Bound());   // the one timer, set because something waits on the measure

        rig.Machine.Memory = 8 * GB;   // other load ended: no event says so
        rig.Clock.Now += Scheduler.Beat;
        await using var got = await second.WaitAsync(Bound());
    }

    [Fact]
    public async Task A_ticket_waits_in_its_place_unawaited_is_granted_at_a_release_and_withdrawn_gives_its_place_back()
    {
        using var rig = new Rig(memory: GB / 2);
        var held = await rig.Scheduler.TakeAsync(Session("held"), Bound());   // nothing of sessions held: admitted on a reading far under its cost
        var ticket = rig.Scheduler.Queue(Session("s"));
        Assert.Null(ticket.Lease);
        Assert.Equal((MachineWords.WaitsMemory, rig.Clock.Now + TimeSpan.FromMinutes(30)), (rig.Scheduler.Wait(AdmissionRequest.Session, "s")!.Value.Why.Key, rig.Scheduler.Wait(AdmissionRequest.Session, "s")!.Value.Until));

        await held.DisposeAsync();
        Assert.NotNull(ticket.Lease);   // granted at the release: nobody awaited it
        Assert.Null(rig.Scheduler.Wait(AdmissionRequest.Session, "s"));
        var next = rig.Scheduler.Queue(Session("next"));
        Assert.Null(next.Lease);   // the granted ticket holds its place

        ticket.Withdraw();
        Assert.NotNull(next.Lease);
    }

    [Fact]
    public async Task With_only_a_session_held_a_check_is_admitted_at_once_and_a_second_session_waits()
    {
        using var rig = new Rig(memory: GB / 2);
        await using var builder = await rig.Scheduler.TakeAsync(Session("builder"), Bound());   // a session's builder mid-turn
        await using var landing = await rig.Scheduler.TakeAsync(Check("landing"), Bound());   // nothing of checks held: admitted on a reading far under its cost
        var other = rig.Scheduler.TakeAsync(Session("other"), Bound());
        Assert.False(other.IsCompleted);   // a session is judged against the sessions held
    }

    [Fact]
    public void The_windows_reading_gives_memory_and_disk_in_range()
    {
        if (!OperatingSystem.IsWindows()) return;
        var machine = new WindowsMachine();
        var reading = machine.Read();
        Assert.True(reading.MemoryFree > 0 && reading.Processors > 0, "memory and the processor count are read");
        Assert.True(machine.DiskFree(AppContext.BaseDirectory) > 0);
    }

    [Fact]
    public void The_windows_idle_share_is_read_between_two_samplings_of_the_system_times_and_never_closer_than_half_a_second()
    {
        if (!OperatingSystem.IsWindows()) return;
        ulong idle = 1000, total = 4000;
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var machine = new WindowsMachine(() => (idle, total / 2, total / 2), () => now);

        Assert.Null(machine.Read().ProcessorsIdle);   // the first sampling has nothing to compare with
        idle += 600; total += 1000;
        now += TimeSpan.FromMilliseconds(100);
        Assert.Null(machine.Read().ProcessorsIdle);   // too soon to sample again
        now += TimeSpan.FromSeconds(1);
        var reading = machine.Read();
        Assert.Equal(0.6 * Environment.ProcessorCount, reading.ProcessorsIdle!.Value, 6);
        Assert.Equal(now, reading.At);
    }
}
