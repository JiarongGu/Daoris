using System.Runtime.ExceptionServices;

namespace Daoris.Hal;

/// <summary>One monotonic bound for a whole end, cleanup of rejected starts included. A killed program is gone only once the system has taken its memory
/// back, which on Windows was measured at about a second for every 5 GiB. What needs longer than this is stuck.</summary>
public sealed class GroupDeadline(TimeProvider clock)
{
    public static readonly TimeSpan Span = TimeSpan.FromSeconds(10);

    readonly long began = clock.GetTimestamp();

    TimeSpan Left => Span - clock.GetElapsedTime(began);
    static TimeoutException Expired() => new("the group did not drain in time");
    internal TimeSpan Remaining() => Left is var left && left > TimeSpan.Zero ? left : throw Expired();

    public async Task WaitAsync(Task work)
    {
        using var bound = new CancellationTokenSource(Remaining(), clock);
        var waiting = work.WaitAsync(bound.Token);
        // The clock can advance while the timer is being armed. Cancel and observe that same wait.
        if (!waiting.IsCompleted && Left <= TimeSpan.Zero) bound.Cancel();
        try { await waiting; }
        catch (OperationCanceledException) when (bound.IsCancellationRequested) { throw Expired(); }
        Remaining();   // a completed task wins WaitAsync even if the deadline has already passed
    }

    internal Task Delay(int milliseconds) => WaitAsync(Task.Delay(TimeSpan.FromMilliseconds(milliseconds), clock));
}

/// <summary>A group over the place the system gives it (<see cref="IGroupPlace"/>): each system and the stand-in open their
/// groups as this one. Its starts run one at a time, and its end waits for one in progress. The end terminates the place
/// itself, so what a program left behind it goes too; once nothing runs there it reads what its programs had used, and
/// the place is released.</summary>
public sealed class Group(IGroupPlace place, TimeProvider clock) : IGroup
{
    readonly object gate = new();
    readonly HashSet<ITree> trees = [];
    Task worker = Task.CompletedTask;
    Task? ending;
    Usage? last;
    bool released;

    public StartResult Start(StartSpec spec)
    {
        lock (gate)
        {
            if (ending is not null) return new StartResult.NotStarted(StartFailure.GroupEnded, "the group has ended");
            var result = place.Start(spec);
            if (result is StartResult.Started { Tree: var tree } && trees.Add(tree))
                _ = tree.Exited.ContinueWith(_ => { lock (gate) trees.Remove(tree); }, TaskScheduler.Default);   // it keeps only what runs
            return result;
        }
    }

    /// <summary>Its reading, kept once the place has drained and been released.</summary>
    public Usage Measure()
    {
        lock (gate) return last ?? place.Measure();
    }

    /// <summary>Kill even the trees after one whose kill failed.</summary>
    public static void KillTrees(IReadOnlyList<ITree> roots)
    {
        Exception? failed = null;
        foreach (var tree in roots)
            try { tree.Kill(); }
            catch (Exception e) { failed ??= e; }
        if (failed is not null) ExceptionDispatchInfo.Throw(failed);
    }

    public ValueTask DisposeAsync() => new(EndAsync(new GroupDeadline(clock)));

    public Task EndAsync(GroupDeadline deadline)
    {
        lock (gate)
        {
            if (ending is { IsFaulted: false, IsCanceled: false }) return deadline.WaitAsync(ending);
            // A timeout can beat the worker unwinding. Share the bounded answer but serialize work on the place.
            var previous = worker;
            worker = Task.Run(async () =>
            {
                await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                deadline.Remaining();
                await End(deadline);
            });
            return ending = deadline.WaitAsync(worker);
        }
    }

    async Task End(GroupDeadline deadline)
    {
        if (last is null)
        {
            ITree[] roots;
            lock (gate) roots = [.. trees];
            place.Terminate(roots);   // even when the last root has already exited
            await deadline.WaitAsync(Task.WhenAll(roots.Select(tree => tree.Exited)));
            await Drain(deadline);
        }
        // A failed release may already have closed the place. Retry only the release, never read it again.
        if (!released)
        {
            place.Dispose();
            released = true;
        }
    }

    async Task Drain(GroupDeadline deadline)
    {
        for (var delay = 1; ; delay = Math.Min(512, delay * 2))
        {
            deadline.Remaining();
            if (Measure().Processes == 0)
            {
                await deadline.WaitAsync(place.FlushAsync());
                lock (gate)
                {
                    var reading = place.Measure();
                    deadline.Remaining();
                    if (reading.Processes == 0 && place.TrySeal())
                    {
                        last = reading;
                        return;
                    }
                }
            }
            await deadline.Delay(delay);
        }
    }
}
