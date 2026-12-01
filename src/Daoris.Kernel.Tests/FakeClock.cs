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
            return due.Task.WaitAsync(ct);
        }
    }
}
