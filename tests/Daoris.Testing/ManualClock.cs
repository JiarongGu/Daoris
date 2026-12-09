namespace Daoris.Testing;

/// <summary>A clock the test moves: time stands until <see cref="Advance"/>, and each timer whose time came fires then, in
/// order. <see cref="Waiting"/> tells when each timer still set is due, and <see cref="NextSet"/> when the next one to be
/// set will be, so a case reads what a clock user waits for without letting any real time pass. Its timers are one-shot,
/// as Task.Delay's and WaitAsync's are: a period is not kept, a timer due at once fires as it is set, and one set again
/// while it fires fires once more at its new time.</summary>
public sealed class ManualClock : TimeProvider
{
    readonly object gate = new();
    readonly List<SetTimer> timers = [];
    readonly Queue<TaskCompletionSource<TimeSpan>> watchers = [];
    long now;

    /// <summary>When the next timer set after this call is due, from the clock's start.</summary>
    public Task<TimeSpan> NextSet()
    {
        var watcher = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate) watchers.Enqueue(watcher);
        return watcher.Task;
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        lock (gate) return now;
    }

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + TimeSpan.FromTicks(GetTimestamp());

    /// <summary>The times, from the clock's start, at which the timers still set are due, earliest first.</summary>
    public IReadOnlyList<TimeSpan> Waiting
    {
        get
        {
            lock (gate) return [.. timers.Select(t => TimeSpan.FromTicks(t.Due)).Order()];
        }
    }

    public void Advance(TimeSpan by)
    {
        List<SetTimer> due;
        lock (gate)
        {
            now += by.Ticks;
            due = [.. timers.Where(t => t.Due <= now).OrderBy(t => t.Due)];
            foreach (var timer in due) timers.Remove(timer);
        }
        foreach (var timer in due) timer.Fire();
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new SetTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    sealed class SetTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
    {
        public long Due { get; private set; }

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            TaskCompletionSource<TimeSpan>[] told;
            lock (clock.gate)
            {
                clock.timers.Remove(this);
                if (dueTime == Timeout.InfiniteTimeSpan) return true;
                Due = clock.now + dueTime.Ticks;
                clock.timers.Add(this);
                told = [.. clock.watchers];
                clock.watchers.Clear();
            }
            foreach (var watcher in told) watcher.TrySetResult(TimeSpan.FromTicks(Due));
            if (dueTime == TimeSpan.Zero) clock.Advance(TimeSpan.Zero);
            return true;
        }

        public void Dispose()
        {
            lock (clock.gate) clock.timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return default;
        }
    }
}
