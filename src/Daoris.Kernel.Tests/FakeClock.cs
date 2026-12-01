using Daoris.Kernel;

namespace Daoris.Kernel.Tests;

/// <summary>A clock a test sets: a wait until a time completes when the clock is set at or past it, so nothing sleeps. One file, linked into each
/// test project that needs it.</summary>
sealed class FakeClock : IClock
{
    readonly List<(DateTimeOffset At, TaskCompletionSource Due)> waits = [];
    DateTimeOffset now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    public DateTimeOffset Now
    {
        get { lock (waits) return now; }
        set
        {
            List<TaskCompletionSource> due;
            lock (waits)
            {
                now = value;
                due = [.. waits.Where(w => w.At <= value).Select(w => w.Due)];
                waits.RemoveAll(w => w.At <= value);
            }
            foreach (var d in due) d.TrySetResult();
        }
    }

    public Task UntilAsync(DateTimeOffset at, CancellationToken ct)
    {
        lock (waits)
        {
            if (at <= now) return Task.CompletedTask;
            var due = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            waits.Add((at, due));
            ct.Register(() => { lock (waits) waits.RemoveAll(w => w.Due == due); });   // a wait given up is no longer one
            Interlocked.Exchange(ref added, new(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();
            return due.Task.WaitAsync(ct);
        }
    }

    TaskCompletionSource added = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Until something waits for <paramref name="at"/> or later: a test sets the clock past a wait only once the wait it means is there.</summary>
    public async Task UntilWaiting(DateTimeOffset at, CancellationToken ct)
    {
        while (true)
        {
            Task next;
            lock (waits)
            {
                if (waits.Any(w => w.At >= at)) return;
                next = added.Task;
            }
            await next.WaitAsync(ct);
        }
    }
}
