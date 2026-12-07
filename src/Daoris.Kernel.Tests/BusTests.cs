using System.Collections.Concurrent;
using Xunit;

namespace Daoris.Kernel.Tests;

public class BusTests
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);

    sealed class Rig : IDisposable
    {
        public readonly Scratch Scratch = new();
        public readonly FakeClock Clock = new();
        public readonly Actors Actors;
        public readonly Actor Job;

        public Rig()
        {
            Actors = new Actors(Scratch.Sub("actors"), Clock);
            Job = Actors.Mint(ActorKind.Job, null, new ActorScope("bus"));
        }

        public Bus Bus(Action<string>? log = null) => new(Scratch.Sub("bus"), Clock, Job, log);

        public FactLog<string> Notes() => new(Scratch.Sub("unit"), "notes", Clock);

        public Actor Agent() => Actors.Mint(ActorKind.Agent, null, new ActorScope());

        public void Dispose() => Scratch.Dispose();
    }

    static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task A_fact_whose_journal_line_a_kill_lost_is_journaled_once_when_its_log_is_opened_again_and_reaches_a_subscriber()
    {
        using var rig = new Rig();
        var maker = rig.Agent();
        rig.Notes().Append("written before the bus saw it", new Envelope("note.written@1", "n-1", maker.Id));   // killed before its journal line

        var bus = rig.Bus();
        var seen = Signal<Pointer>();
        using var reader = bus.Subscribe(new Subscriber("reader", ["note.written"], (p, _) => { seen.TrySetResult(p); return Task.CompletedTask; }));
        bus.Attach("unit", rig.Notes());
        bus.Attach("unit", rig.Notes());   // the log opened twice: one line per fact

        var line = Assert.Single(bus.Journal());
        Assert.Equal(("unit", "notes", 1L, "note.written@1", "n-1", maker.Id, "unit/notes/1"),
            (line.Unit, line.Stream, line.Seq, line.Kind, line.Subject, line.Actor, line.Correlation));
        Assert.Equal(line, await seen.Task.WaitAsync(Bound));
        var again = rig.Bus();
        again.Attach("unit", rig.Notes());
        Assert.Single(again.Journal());
    }

    [Fact]
    public async Task Delivery_is_serial_per_subject_and_parallel_across_subjects_and_a_fact_whose_handler_had_not_returned_comes_again_after_a_restart()
    {
        using var rig = new Rig();
        var maker = rig.Agent();
        var seen = new ConcurrentQueue<string>();
        var hold = Signal<bool>();
        var b3 = Signal<bool>();
        Task Handle(Pointer p, CancellationToken ct)
        {
            seen.Enqueue($"{p.Subject}{p.Seq}");
            if (p.Seq == 3) b3.TrySetResult(true);
            return p.Seq == 2 ? hold.Task.WaitAsync(ct) : Task.CompletedTask;   // a2 does not return
        }
        var bus = rig.Bus();
        var notes = rig.Notes();
        bus.Attach("unit", notes);
        var reader = bus.Subscribe(new Subscriber("reader", ["note.written"], Handle));
        foreach (var subject in new[] { "b", "a", "b", "a" }) notes.Append(subject, new Envelope("note.written@1", subject, maker.Id));

        await b3.Task.WaitAsync(Bound);   // b3 came while a2 was held
        Assert.DoesNotContain("a4", seen);   // a4 waits for a2
        reader.Dispose();   // the kill: a2 never returned

        seen.Clear();
        var restarted = rig.Bus();
        restarted.Attach("unit", rig.Notes());
        var a4 = Signal<bool>();
        using var again = restarted.Subscribe(new Subscriber("reader", ["note.written"], (p, ct) => { seen.Enqueue($"{p.Subject}{p.Seq}"); if (p.Seq == 4) a4.TrySetResult(true); return Task.CompletedTask; }));
        await a4.Task.WaitAsync(Bound);
        Assert.Equal(["a2", "a4"], seen.Where(s => s.StartsWith('a')));
        Assert.DoesNotContain("b1", seen);   // handled before the kill: its cursor was written
    }

    [Fact]
    public async Task A_retry_that_comes_while_a_later_fact_is_still_on_its_way_to_the_stall_never_delivers_it_before_the_stalled_one()
    {
        using var rig = new Rig();
        var maker = rig.Agent();
        var logged = Signal<bool>();
        using var release = new ManualResetEventSlim();
        var bus = rig.Bus(line => { if (line.Contains("stalled")) { logged.TrySetResult(true); release.Wait(Bound); } });   // the stall is told after it stands and its retry is set: the later fact waits behind that
        var notes = rig.Notes();
        bus.Attach("unit", notes);
        var seen = new ConcurrentQueue<string>();
        var both = Signal<bool>();
        var first = 1;
        Task Handle(Pointer p, CancellationToken ct)
        {
            if (Interlocked.Exchange(ref first, 0) == 1) throw new InvalidOperationException("a broken handler");
            seen.Enqueue($"{p.Subject}{p.Seq}");
            if (seen.Count == 2) both.TrySetResult(true);
            return Task.CompletedTask;
        }
        using var reader = bus.Subscribe(new Subscriber("reader", ["note.written"], Handle));
        using var life = new CancellationTokenSource(Bound);
        var running = bus.RunAsync(life.Token);
        foreach (var _ in new[] { 1, 2 }) notes.Append("a", new Envelope("note.written@1", "a", maker.Id));

        await logged.Task.WaitAsync(Bound);
        rig.Clock.Now += TimeSpan.FromSeconds(61);   // the retry's timer fires while the second fact is still behind the first's delivery
        Assert.True(SpinWait.SpinUntil(() => bus.Journal().Any(p => p.Kind == "bus.retry@1"), Bound));   // the retry fact is journaled
        _ = bus.Stalled;   // the bus's gate: the retry has been handled when it returns
        release.Set();

        await both.Task.WaitAsync(Bound);
        Assert.Equal(["a1", "a2"], seen);
        life.Cancel();
        await running.WaitAsync(Bound);
    }

    [Theory]
    [InlineData("throws")]
    [InlineData("overruns")]
    public async Task A_handler_that_throws_or_overruns_stalls_its_subject_alone_logged_and_shown_and_a_minute_later_its_facts_come_again_in_order(string how)
    {
        using var rig = new Rig();
        var maker = rig.Agent();
        var stalled = Signal<string>();
        var bus = rig.Bus(line => { if (line.Contains("stalled")) stalled.TrySetResult(line); });
        var notes = rig.Notes();
        bus.Attach("unit", notes);
        var entered = Signal<bool>();
        var a3 = Signal<bool>();
        var seen = new ConcurrentQueue<string>();
        var first = 1;
        async Task Handle(Pointer p, CancellationToken ct)
        {
            if (p.Subject == "a" && Interlocked.Exchange(ref first, 0) == 1)
            {
                if (how == "throws") throw new InvalidOperationException("a broken handler");
                entered.TrySetResult(true);
                await Task.Delay(Timeout.Infinite, ct);
            }
            seen.Enqueue($"{p.Subject}{p.Seq}");
            if (seen.Count == 3) a3.TrySetResult(true);   // b2 too: another subject's handler runs on its own thread and may not have run yet
        }
        using var reader = bus.Subscribe(new Subscriber("reader", ["note.written"], Handle));
        using var life = new CancellationTokenSource(Bound);
        var running = bus.RunAsync(life.Token);
        foreach (var subject in new[] { "a", "b", "a" }) notes.Append(subject, new Envelope("note.written@1", subject, maker.Id));

        if (how == "overruns")
        {
            await entered.Task.WaitAsync(Bound);
            rig.Clock.Now += TimeSpan.FromMinutes(3);   // past a handler's bound
        }
        var said = await stalled.Task.WaitAsync(Bound);
        Assert.Contains(how == "throws" ? "a broken handler" : "overran", said);
        Assert.Equal(("reader", "a", 1L), bus.Stalled.Select(p => (p.Subscriber, p.Subject, p.N)).Single());
        rig.Clock.Now += TimeSpan.FromSeconds(61);   // the retry's timer

        await a3.Task.WaitAsync(Bound);
        Assert.Equal(["a1", "a3"], seen.Where(s => s.StartsWith('a')));
        Assert.Contains("b2", seen);
        Assert.Empty(bus.Stalled);
        life.Cancel();
        await running.WaitAsync(Bound);
    }

    [Fact]
    public async Task A_timer_set_before_a_kill_is_kept_and_fires_after_the_restart_when_its_time_comes()
    {
        using var rig = new Rig();
        var first = rig.Bus();
        using (var killed = new CancellationTokenSource())
        {
            var waiter = first.RunAsync(killed.Token);
            first.Set("retry.due@1", "line-1", rig.Clock.Now.AddMinutes(2), rig.Job);
            killed.Cancel();
            await waiter.WaitAsync(Bound);
        }

        var second = rig.Bus();
        var fired = Signal<Pointer>();
        using var lines = second.Subscribe(new Subscriber("lines", ["retry.due"], (p, _) => { fired.TrySetResult(p); return Task.CompletedTask; }));
        using var life = new CancellationTokenSource(Bound);
        var running = second.RunAsync(life.Token);
        rig.Clock.Now = rig.Clock.Now.AddMinutes(3);

        var p = await fired.Task.WaitAsync(Bound);
        Assert.Equal(("retry.due@1", "line-1", rig.Job.Id), (p.Kind, p.Subject, p.Actor));
        life.Cancel();
        await running.WaitAsync(Bound);
    }

    [Fact]
    public void A_subjects_wake_is_one_timer_the_sooner_standing_and_a_restart_finds_it_and_ends_a_chain_an_earlier_build_left()
    {
        using var rig = new Rig();
        var bus = rig.Bus();
        var now = rig.Clock.Now;
        bus.Set("line.due@1", "l1", now.AddMinutes(9), rig.Job);   // a chain an earlier build left
        bus.Set("line.due@1", "l1", now.AddMinutes(7), rig.Job);

        bus.Wake("line.due@1", "l1", now.AddMinutes(5), rig.Job);   // sooner: it replaces both
        bus.Wake("line.due@1", "l1", now.AddMinutes(8), rig.Job);   // later: the sooner one stands
        bus.Wake("line.due@1", "l2", now.AddMinutes(8), rig.Job);   // another subject's is its own
        rig.Bus().Wake("line.due@1", "l1", now.AddMinutes(6), rig.Job);   // a restart finds the one there is

        Assert.Equal([now.AddMinutes(5)], rig.Bus().Pending("line.due@1", "l1"));
        Assert.Equal([now.AddMinutes(8)], rig.Bus().Pending("line.due@1", "l2"));
    }

    [Fact]
    public async Task A_due_item_that_cannot_be_acted_on_is_logged_and_the_waiter_goes_on_to_fire_the_next()
    {
        using var rig = new Rig();
        Directory.CreateDirectory(rig.Scratch.Sub("bus"));
        var at = rig.Clock.Now.ToString("O");
        File.WriteAllText(Path.Combine(rig.Scratch.Sub("bus"), "due.jsonl"),   // a timer whose kind is no kind, as a damaged file holds one
            $$$"""{"seq":1,"at":"{{{at}}}","fact":{"type":"set","id":"tm-damaged","due":"{{{at}}}","subject":"s","kind":"no-version"}}""" + "\n");
        var said = new ConcurrentQueue<string>();
        var bus = rig.Bus(said.Enqueue);
        var fired = Signal<Pointer>();
        using var reader = bus.Subscribe(new Subscriber("reader", ["retry.due"], (p, _) => { fired.TrySetResult(p); return Task.CompletedTask; }));
        using var life = new CancellationTokenSource(Bound);
        var running = bus.RunAsync(life.Token);

        bus.Set("retry.due@1", "line-1", rig.Clock.Now.AddMinutes(1), rig.Job);
        rig.Clock.Now = rig.Clock.Now.AddMinutes(2);

        Assert.Equal("line-1", (await fired.Task.WaitAsync(Bound)).Subject);
        Assert.Contains(said, line => line.Contains("tm-damaged"));
        life.Cancel();
        await running.WaitAsync(Bound);
    }

    /// <summary>A clock whose waits never end by themselves, as a machine that slept: it says what time the waiter asked to wake at.</summary>
    sealed class SleepingClock(DateTimeOffset now, TaskCompletionSource<DateTimeOffset> asked) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            asked.TrySetResult(now + dueTime);
            return System.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);   // it never fires
        }
    }

    [Fact]
    public async Task The_waiter_never_sleeps_past_a_minute_so_a_clock_that_jumped_or_a_machine_that_slept_delays_a_due_time_by_at_most_one()
    {
        using var rig = new Rig();
        var asked = Signal<DateTimeOffset>();
        var bus = new Bus(rig.Scratch.Sub("bus"), new SleepingClock(rig.Clock.Now, asked), rig.Job);
        bus.Set("retry.due@1", "line-1", rig.Clock.Now.AddHours(1), rig.Job);
        using var life = new CancellationTokenSource(Bound);

        var running = bus.RunAsync(life.Token);

        Assert.InRange(await asked.Task.WaitAsync(Bound), rig.Clock.Now, rig.Clock.Now.AddMinutes(1));
        life.Cancel();
        await running.WaitAsync(Bound);
    }

    [Fact]
    public async Task A_request_nobody_answers_by_its_deadline_is_ended_timed_out_by_the_bus_and_a_late_answer_changes_nothing()
    {
        using var rig = new Rig();
        var bus = rig.Bus();
        using var life = new CancellationTokenSource(Bound);
        var running = bus.RunAsync(life.Token);
        var opened = rig.Clock.Now;
        var deadline = opened.AddSeconds(30);   // within the waiter's minute (it never sleeps past one), so the timer it sets once it has read the request is the deadline's own
        var id = bus.Open(new Request("role:reader", deadline, "q-1"), rig.Agent());
        var waited = bus.WaitAsync(new Wait(Request: id), life.Token);

        await rig.Clock.UntilWaiting(deadline, life.Token);   // the waiter reads the request on its own task, after the open
        rig.Clock.Now = deadline;   // to the deadline and no further: the waiter wakes on its own task and reads the clock there, so a move past it would race that reading
        await waited.WaitAsync(Bound);

        var end = bus.Request(id)!.End!;
        Assert.Equal((Outcome.TimedOut, rig.Job.Id, opened, deadline), (end.Outcome, end.By, bus.Request(id)!.Opened, end.At));   // when it was asked and when it ended, its deadline, which the window shows
        Assert.False(bus.End(id, Outcome.Pass, "too late", rig.Agent()));

        var overdue = bus.Open(new Request("role:reader", deadline.AddSeconds(-10), "q-2"), rig.Agent());   // already past its deadline when asked: a deadline before now ends it too, not only one equal to now
        await bus.WaitAsync(new Wait(Request: overdue), life.Token).WaitAsync(Bound);
        Assert.Equal((Outcome.TimedOut, rig.Clock.Now), (bus.Request(overdue)!.End!.Outcome, bus.Request(overdue)!.End!.At));
        life.Cancel();
        await running.WaitAsync(Bound);
    }

    [Fact]
    public void A_request_keeps_its_kind_and_its_reply_the_evidence_across_a_restart_and_is_found_by_its_kind_and_subject()
    {
        using var rig = new Rig();
        var bus = rig.Bus();
        var id = bus.Open(new Request("part:other", rig.Clock.Now.AddDays(1), "q-7", "part"), rig.Agent());
        Assert.Equal(id, bus.Find("part", "q-7")!.Id);
        Assert.Null(bus.Find("check", "q-7"));   // a subject is asked under a kind
        Assert.True(bus.End(id, Outcome.Pass, "landed", rig.Agent(), evidence: "main@abc123"));

        var again = rig.Bus();   // a restart reads what the log holds
        var state = again.Find("part", "q-7")!;
        Assert.Equal(("part", Outcome.Pass, "main@abc123"), (state.Asked.Kind, state.End!.Outcome, state.End.Evidence));
    }

    [Fact]
    public async Task A_wait_on_a_timer_and_a_fact_ends_when_that_fact_about_its_subject_is_journaled_and_its_timer_still_runs()
    {
        using var rig = new Rig();
        var maker = rig.Agent();
        var bus = rig.Bus();
        var notes = rig.Notes();
        bus.Attach("unit", notes);
        var timer = bus.Set("note.due@1", "n-1", rig.Clock.Now.AddDays(1), rig.Job);
        using var life = new CancellationTokenSource(Bound);
        var waited = bus.WaitAsync(new Wait(Timer: timer, Fact: ("note.written", "n-1")), life.Token);

        notes.Append("about another subject", new Envelope("note.written@1", "n-2", maker.Id));
        notes.Append("the answer", new Envelope("note.written@1", "n-1", maker.Id));

        await waited.WaitAsync(Bound);   // a day before its timer: the clock never moved
    }

    [Fact]
    public void A_wait_that_names_neither_a_request_nor_a_timer_is_refused_at_construction() =>
        Assert.Throws<ArgumentException>(() => new Wait());
}
