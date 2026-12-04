using System.Globalization;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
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

    static Ask Check(string name, string repo = "r", string? session = null, int minutes = 15) =>
        new(Ask.Check, session ?? name, name, TimeSpan.FromMinutes(minutes)) { Repo = repo, Session = session };

    static Ask Copy(string name, int minutes = 15) => new(Ask.Copy, "copies", name, TimeSpan.FromMinutes(minutes)) { Repo = "r", Path = "somewhere" };

    [Fact]
    public async Task With_nothing_held_an_ask_is_admitted_whatever_the_reading_and_with_something_held_it_waits_on_memory_until_the_reading_rises()
    {
        using var rig = new Rig(memory: GB / 2);
        await using var first = await rig.Scheduler.TakeAsync(Check("a"), Bound());   // nothing of Daoris's held: admitted on a reading far under its cost

        var ask = Check("b");
        var second = rig.Scheduler.TakeAsync(ask, Bound());
        Assert.False(second.IsCompleted);
        var why = rig.Scheduler.Why(ask)!;
        Assert.Equal((MachineWords.WaitsMemory, Gb(GB / 2), Gb(Scheduler.CheckPrior.Memory)), (why.Key, why.Args!["free"], why.Args["need"]));

        rig.Machine.Memory = 8 * GB;
        rig.Scheduler.Look();
        await using var got = await second.WaitAsync(Bound());
        Assert.Null(got.Squeezed);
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
    public async Task A_runs_peak_is_the_next_asks_cost_a_tenth_over_a_key_never_run_takes_its_kinds_and_then_the_prior()
    {
        using var rig = new Rig();
        Assert.Equal(Scheduler.CheckPrior, rig.Scheduler.CostOf(Check("tests")));   // nothing has run

        foreach (var peak in new[] { 6L, 1, 1, 1 })
            await using (var run = await rig.Scheduler.TakeAsync(Check("tests"), Bound())) run.Spent(new Cost(peak * GB, 3));
        var learned = rig.Again().CostOf(Check("tests"));   // kept in the home: a restart reads it
        Assert.Equal((long)Math.Ceiling(1L * GB * 1.1), learned.Memory);   // the largest of the last three
        Assert.Equal(3.3, learned.Processors, 6);

        await using (var run = await rig.Scheduler.TakeAsync(Check("slow", repo: "elsewhere"), Bound())) run.Spent(new Cost(4 * GB, 1));
        Assert.Equal((long)Math.Ceiling(4L * GB * 1.1), rig.Scheduler.CostOf(Check("never-run")).Memory);   // the largest learned of its kind in the home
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
        Assert.Equal((MachineWords.Squeezed, "11"), (got.Squeezed!.Key, got.Squeezed.Args!["minutes"]));
    }

    [Fact]
    public async Task A_disk_wait_past_its_patience_is_refused_with_the_disk_words_where_a_memory_wait_would_be_admitted()
    {
        using var rig = new Rig();
        rig.Machine.Disk = 0;
        var waiting = rig.Scheduler.TakeAsync(Copy("k-1", minutes: 10), Bound());
        Assert.False(waiting.IsCompleted);

        rig.Clock.Now += TimeSpan.FromMinutes(11);
        rig.Scheduler.Look();
        var refused = await Assert.ThrowsAsync<Scheduler.Refused>(() => waiting);
        Assert.Equal(MachineWords.WaitsDisk, refused.Reason.Key);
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
        var holder = await rig.Scheduler.TakeAsync(Ask.Key("land.r.main", "holder"), Bound());
        rig.Clock.Now += TimeSpan.FromMinutes(1);
        var late = rig.Scheduler.TakeAsync(Ask.Key("land.r.main", "late"), Bound());
        using var cancel = new CancellationTokenSource();
        var restarted = rig.Scheduler.TakeAsync(Ask.Key("land.r.main", "restarted") with { Since = start + TimeSpan.FromSeconds(1) }, cancel.Token);
        Assert.Equal([("holder", 0), ("restarted", 1), ("late", 2)], rig.Scheduler.Of("land.r.main").Select(v => (v.Holder, v.Place)));

        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => restarted);
        Assert.Equal([("holder", 0), ("late", 1)], rig.Scheduler.Of("land.r.main").Select(v => (v.Holder, v.Place)));
        Assert.False(late.IsCompleted);

        await holder.DisposeAsync();   // the release wakes the next: no look is asked for
        await using var got = await late.WaitAsync(Bound());
        Assert.Equal([("late", 0)], rig.Scheduler.Of("land.r.main").Select(v => (v.Holder, v.Place)));
    }

    [Fact]
    public async Task A_wait_on_the_measure_reads_it_again_at_the_beat_with_nothing_else_to_wake_it()
    {
        using var rig = new Rig(memory: GB / 2);
        await using var first = await rig.Scheduler.TakeAsync(Check("a"), Bound());
        var second = rig.Scheduler.TakeAsync(Check("b"), Bound());
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Scheduler.Beat, Bound());   // the one timer, set because something waits on the measure

        rig.Machine.Memory = 8 * GB;   // other load ended: no event says so
        rig.Clock.Now += rig.Scheduler.Beat;
        await using var got = await second.WaitAsync(Bound());
    }

    [Fact]
    public async Task A_held_and_a_waiting_check_are_rows_of_the_machine_the_waiting_one_saying_why()
    {
        using var rig = new Rig(memory: GB / 2);
        await using var first = await rig.Scheduler.TakeAsync(Check("a", session: "land-1"), Bound());
        var second = rig.Scheduler.TakeAsync(Check("b", session: "land-2"), Bound());

        var rows = new Dictionary<string, Row>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var change in rig.Scheduler.Watch(stop.Token))
        {
            if (change is Upserted u) rows[u.Row.Id] = u.Row;
            if (rows.Count == 2) break;
        }
        var waiting = rows.Values.Single(r => r.State == RowState.Waiting);
        var working = rows.Values.Single(r => r.State == RowState.Working);
        Assert.Equal(("machine", "land-2", MachineWords.WaitsMemory), (waiting.Kind, waiting.Subject, waiting.WaitsOn!.Words!.Key));
        Assert.Equal("land-1", working.Subject);
        rig.Machine.Memory = 8 * GB;
        rig.Scheduler.Look();
        await (await second).DisposeAsync();
    }

    [Fact]
    public async Task A_press_on_a_machine_row_is_refused()
    {
        using var rig = new Rig();
        var answer = await rig.Scheduler.PressAsync(new Press("machine/1", "anything", null), Bound());
        Assert.Equal(MachineWords.RefusedPress, answer.Refusal!.Key);
    }

    [Fact]
    public void The_windows_reading_gives_memory_processors_and_disk_in_range()
    {
        if (!OperatingSystem.IsWindows()) return;
        var machine = new WindowsMachine();
        var reading = machine.Read();
        Assert.True(reading.MemoryFree > 0 && reading.Processors > 0, "memory and the processor count are read");
        Assert.True(machine.DiskFree(AppContext.BaseDirectory) > 0);
    }
}
