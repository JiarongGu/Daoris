using Daoris.Kernel;

namespace Daoris.Kernel.Tests;

/// <summary>A clock a test sets: a wait until a time completes when the clock is set at or past it, so nothing sleeps.</summary>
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

static class Category
{
    public const string Name = "Category";
    public const string Process = "Process";
}

sealed class Scratch : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "scratch", Guid.NewGuid().ToString("N"));

    public Scratch() => Directory.CreateDirectory(Path);

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (IOException) { }
    }
}
