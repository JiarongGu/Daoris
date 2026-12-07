using Daoris.Kernel;

namespace Daoris.Kernel.Tests;

/// <summary>Time a test sets: the BCL's clock (<see cref="TimeProvider"/>) standing still until the test moves it. Every timer made on it (a delay, a periodic beat, a
/// token cancelled after a span) fires once when the clock is set at or past its due time, its callback on the thread pool as a real timer's, so nothing sleeps.
/// One file, linked into each test project: the test projects reference no common project, and a file linked is what they already share (TestMachine).</summary>
sealed class FakeClock : TimeProvider, IClock
{
    readonly object gate = new();
    readonly List<Timer> timers = [];
    DateTimeOffset now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    TaskCompletionSource armed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The time; setting it fires each timer due by then, once (a periodic one is due again a period after the new time).</summary>
    public DateTimeOffset Now
    {
        get { lock (gate) return now; }
        set
        {
            List<Timer> due;
            lock (gate)
            {
                now = value;
                due = [.. timers.Where(t => t.Due <= value)];
                foreach (var t in due)
                {
                    if (t.Period is { } every) t.Due = value + every;
                    else { t.Due = null; timers.Remove(t); }
                }
            }
            if (due.Count > 0) Armed();
            foreach (var t in due) t.Queue();
        }
    }

    public override DateTimeOffset GetUtcNow() => Now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Now.UtcTicks;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    Task IClock.UntilAsync(DateTimeOffset at, CancellationToken ct)
    {
        var left = at - Now;
        return left <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(left < TimeSpan.FromDays(1) ? left : TimeSpan.FromDays(1), this, ct);
    }

    void Armed() => Interlocked.Exchange(ref armed, new(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();

    /// <summary>Until a timer is due at <paramref name="at"/> or later: a test sets the clock past a wait only once the wait it means is there, and knows a loop
    /// that waits again after its work has done that work.</summary>
    public async Task UntilWaiting(DateTimeOffset at, CancellationToken ct)
    {
        while (true)
        {
            Task next;
            lock (gate)
            {
                if (timers.Any(t => t.Due >= at)) return;
                next = armed.Task;
            }
            await next.WaitAsync(ct);
        }
    }

    sealed class Timer(FakeClock clock, TimerCallback callback, object? state) : ITimer
    {
        readonly TimerCallback callback = callback;
        readonly object? state = state;
        public DateTimeOffset? Due;
        public TimeSpan? Period;
        bool disposed;

        public void Queue() => ThreadPool.UnsafeQueueUserWorkItem(static t => t.callback(t.state), this, preferLocal: false);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            var now = false;
            lock (clock.gate)
            {
                if (disposed) return false;
                Period = period == Timeout.InfiniteTimeSpan || period == TimeSpan.Zero ? null : period;
                clock.timers.Remove(this);
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : clock.now + dueTime;
                if (dueTime == TimeSpan.Zero) { now = true; Due = Period is { } every ? clock.now + every : null; }
                if (Due is not null) clock.timers.Add(this);
            }
            clock.Armed();
            if (now) Queue();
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
