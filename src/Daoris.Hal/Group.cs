using System.Runtime.ExceptionServices;

namespace Daoris.Hal;

/// <summary>One monotonic second for a whole end, including the groups inside and cleanup of rejected starts.</summary>
public sealed class GroupDeadline(TimeProvider clock)
{
    readonly long began = clock.GetTimestamp();

    TimeSpan Left => TimeSpan.FromSeconds(1) - clock.GetElapsedTime(began);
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

/// <summary>A group over the place the system gives it (<see cref="IGroupPlace"/>), each group inside it over a place inside
/// that one, so every program started in a group is known to each group around it and counted by each. Its ask to stop asks
/// each of its programs as <see cref="ITree.RequestStop"/> does. Its kill ends each
/// of its programs as <see cref="ITree.Kill"/> does, and what it starts after goes on at once: the system's place is
/// terminated only at disposal. Each system and the stand-in open their groups as this one.
/// A start holds the group it starts in and each group around it, so starts under one outermost group run one at a time,
/// and a group's kill and disposal wait for a start in progress in it or inside it. Its end ends each group inside it, and
/// their places, before its own; once it has ended it reads what its programs had used then, and its place is released.</summary>
public sealed class Group : IGroup
{
    readonly object gate = new();
    readonly HashSet<ITree> trees = [];
    readonly HashSet<Group> inside = [];
    readonly IGroupPlace place;
    readonly Group? around;
    readonly IProcesses origin;
    readonly TimeProvider clock;
    Task worker = Task.CompletedTask;
    Task? ending;
    Usage? last;
    bool released;

    public Group(IGroupPlace place, IProcesses origin, TimeProvider clock) : this(place, null, origin, clock) { }

    Group(IGroupPlace place, Group? around, IProcesses origin, TimeProvider clock) =>
        (this.place, this.around, this.origin, this.clock) = (place, around, origin, clock);

    public IReadOnlyDictionary<string, string> RequiredEnvironment => origin.RequiredEnvironment;

    public StartResult Start(StartSpec spec) => StartIn(place, spec);

    /// <summary>A start in this group or in a group inside it: held here, then in each group around, then made by the place
    /// it starts in.</summary>
    StartResult StartIn(IGroupPlace where, StartSpec spec)
    {
        lock (gate)
        {
            if (ending is not null) return new StartResult.NotStarted(StartFailure.GroupEnded, "the group has ended");
            var result = around is null ? where.Start(spec) : around.StartIn(where, spec);
            if (result is StartResult.Started { Tree: var tree } && trees.Add(tree))
                _ = tree.Exited.ContinueWith(_ => { lock (gate) trees.Remove(tree); }, TaskScheduler.Default);   // it keeps only what runs
            return result;
        }
    }

    /// <summary>A group inside it; once it has ended, one that refuses everything and takes no place of the system's.</summary>
    public IGroup OpenGroup()
    {
        lock (gate)
        {
            if (ending is not null) return new Group(Nowhere.Place, this, origin, clock) { ending = Task.CompletedTask, last = default(Usage) };
            var group = new Group(place.Open(), this, origin, clock);
            inside.Add(group);
            return group;
        }
    }

    /// <summary>The place of a group that never began: nothing reaches it, the group having ended before.</summary>
    sealed class Nowhere : IGroupPlace
    {
        public static readonly Nowhere Place = new();

        public StartResult Start(StartSpec spec) => throw new InvalidOperationException("a group that ended starts nothing");
        public IGroupPlace Open() => throw new InvalidOperationException("a group that ended opens nothing");
        public Usage Measure() => default;
        public Caps Cap(Caps caps) => throw new InvalidOperationException("a group that ended holds no caps");
        public event Action<CapReached>? Reached { add { } remove { } }
        public void Dispose() { }
    }

    /// <summary>Its reading, kept once the place has drained and been released.</summary>
    public Usage Measure()
    {
        lock (gate) return last ?? place.Measure();
    }

    public Caps Cap(Caps caps)
    {
        if (caps.Invalid() is { } why) throw new ArgumentOutOfRangeException(nameof(caps), why);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(ending is not null, this);
            return place.Cap(caps);
        }
    }

    public event Action<CapReached>? Reached
    {
        add => place.Reached += value;
        remove => place.Reached -= value;
    }

    public void RequestStop()
    {
        foreach (var tree in Running()) tree.RequestStop();
    }

    public void Kill() => KillTrees(Running());

    /// <summary>Kill even the trees after one whose kill failed. Also the end of a place with no job of its own.</summary>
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

    internal Func<Task>? Terminated { get; init; }

    async Task End(GroupDeadline deadline)
    {
        if (last is null)
        {
            var roots = Running();
            place.Terminate(roots);   // even when the last root has already exited
            if (Terminated is { } terminated) await terminated().ConfigureAwait(false);
            await deadline.WaitAsync(Task.WhenAll(roots.Select(tree => tree.Exited)));

            Group[] inner;
            lock (gate) inner = [.. inside];
            await deadline.WaitAsync(Task.WhenAll(inner.Select(group => group.EndAsync(deadline))));
            await Drain(deadline);
        }
        // A failed release may already have closed the place. Retry only the release, never read it again.
        if (!released)
        {
            place.Dispose();
            released = true;
        }
        around?.Forget(this);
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

    /// <summary>A group inside it that has ended, no longer one to end with it.</summary>
    void Forget(Group group)
    {
        lock (gate) inside.Remove(group);
    }

    ITree[] Running()
    {
        lock (gate) return [.. trees];
    }
}
