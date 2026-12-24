namespace Daoris.Testing;

/// <summary>Time a test sets: the BCL's clock (<see cref="TimeProvider"/>) standing still until the test moves it. Moving it forward runs time as it passes, as a virtual-time
/// scheduler does (Rx's <c>AdvanceTo</c>): each timer due by the new time fires in the order of its due time (two due at once in the order they were set), the clock
/// reading that due time while its callback runs, each callback run to its end on the mover's thread before the next, a timer a callback sets within the span firing in
/// it too, and a periodic one once for each period passed; so a deadline set before the work it bounds never beats work due first, and nothing sleeps.
/// What a callback only releases (an await's continuation, which the test's synchronization context runs on another thread) goes on beside the move and reads the
/// clock whenever it runs: a test that asserts the time such work read moves the clock only to the time that work waits on (<see cref="UntilWaiting"/>), never
/// past it; a test that only waits for a state may move further, as long as nothing but the final time can produce that state.
/// It is the test stub's, for every test project that references it.</summary>
public sealed class FakeClock : TimeProvider
{
    /// <summary>The retry span and the lease every test opens the kernel with: one value each, so no test holds a number of its own. The lease outlasts every
    /// span a test passes with a take held, save one that means it to lapse.</summary>
    public static readonly TimeSpan Retry = TimeSpan.FromSeconds(5), Lease = TimeSpan.FromHours(1);

    readonly object gate = new();
    readonly List<FakeTimer> timers = [];
    DateTimeOffset now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    long set;   // how many timers have been set: the order two due at once fire in
    TaskCompletionSource armed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The time; set, it fires each timer due by then as the summary says and ends at the time set, or later where a callback moved it on. It never runs back.</summary>
    public DateTimeOffset Now
    {
        get { lock (gate) return now; }
        set
        {
            lock (gate) ArgumentOutOfRangeException.ThrowIfLessThan(value, now);
            while (true)
            {
                FakeTimer? next = null;
                lock (gate)
                {
                    foreach (var t in timers)
                        if (t.Due <= value && (next is null || t.Due < next.Due || (t.Due == next.Due && t.Order < next.Order))) next = t;
                    if (next is null) { if (value > now) now = value; break; }
                    var due = next.Due!.Value;
                    if (due > now) now = due;
                    if (next.Period is { } every) next.Due = due + every;
                    else { next.Due = null; timers.Remove(next); }
                }
                Armed();
                next.Fire();
            }
        }
    }

    public DateTimeOffset? NextDue { get { lock (gate) return timers.Min(t => t.Due); } }

    public override DateTimeOffset GetUtcNow() => Now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Now.UtcTicks;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>The machine slept: the time went on and no timer counted it, so each is due that much later, as .NET's timers on Windows are.</summary>
    public void Sleep(TimeSpan span)
    {
        lock (gate)
        {
            now += span;
            foreach (var timer in timers) timer.Due += span;
        }
        Armed();
    }

    void Armed() => Interlocked.Exchange(ref armed, new(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();

    /// <summary>Until a timer is due at exactly <paramref name="at"/>: a test names the wait it means by its due time and moves the clock past it only once it is set,
    /// and knows a loop that sets its next wait after its work has done that work. A timer due at another time is not that wait.</summary>
    public Task UntilWaiting(DateTimeOffset at, CancellationToken ct) => UntilWaiting(due => due == at, ct);

    /// <summary>Until some timer is due within the span, for a wait whose length is the code's own business.</summary>
    public Task UntilWaitingWithin(TimeSpan span, CancellationToken ct) => UntilWaiting(due => due <= now + span, ct);

    async Task UntilWaiting(Func<DateTimeOffset, bool> meant, CancellationToken ct)
    {
        while (true)
        {
            Task next;
            lock (gate)
            {
                if (timers.Any(t => t.Due is { } due && meant(due))) return;
                next = armed.Task;
            }
            await next.WaitAsync(ct);
        }
    }

    sealed class FakeTimer(FakeClock clock, TimerCallback callback, object? state) : ITimer
    {
        readonly TimerCallback callback = callback;
        readonly object? state = state;
        public DateTimeOffset? Due;
        public TimeSpan? Period;
        public long Order;
        bool disposed;

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            var now = false;
            lock (clock.gate)
            {
                if (disposed) return false;
                Period = period == Timeout.InfiniteTimeSpan || period == TimeSpan.Zero ? null : period;
                clock.timers.Remove(this);
                Order = ++clock.set;
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : clock.now + dueTime;
                if (dueTime == TimeSpan.Zero) { now = true; Due = Period is { } every ? clock.now + every : null; }
                if (Due is not null) clock.timers.Add(this);
            }
            clock.Armed();
            if (now) ThreadPool.UnsafeQueueUserWorkItem(static t => t.Fire(), this, preferLocal: false);   // due at once: fired off the setter's thread, as a real timer's
            return true;
        }

        public void Dispose()
        {
            lock (clock.gate) { disposed = true; Due = null; clock.timers.Remove(this); }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
