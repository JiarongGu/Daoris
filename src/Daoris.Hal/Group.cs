using System.Runtime.ExceptionServices;

namespace Daoris.Hal;

/// <summary>A group over the place the system gives it (<see cref="IGroupPlace"/>), each group inside it over a place inside
/// that one, so every program started in a group is known to each group around it and counted by each. Its ask to stop asks
/// each of its programs as <see cref="ITree.RequestStop"/> does. Its kill ends each
/// of its programs as <see cref="ITree.Kill"/> does, and what it starts after goes on at once: the system's place is
/// never ended. Each system and the stand-in open their groups as this one.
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
    Task? ending;
    Usage? last;

    public Group(IGroupPlace place, IProcesses origin) : this(place, null, origin) { }

    Group(IGroupPlace place, Group? around, IProcesses origin) => (this.place, this.around, this.origin) = (place, around, origin);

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
            if (ending is not null) return new Group(Nowhere.Place, this, origin) { ending = Task.CompletedTask, last = default(Usage) };
            var group = new Group(place.Open(), this, origin);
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

    public void Kill()
    {
        foreach (var tree in Running()) tree.Kill();
    }

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            // Share an end in flight. A failed end leaves starts barred and the same place available to check again.
            if (ending is null or { IsFaulted: true } or { IsCanceled: true }) ending = Task.Run(End);
            return new(ending);
        }
    }

    /// <summary>Kill every tree even if one kill fails. Root exits alone cannot account for descendants, including
    /// those left by a root that exited before this end began.</summary>
    async Task End()
    {
        Exception? failed = null;
        var killed = new List<Task>();
        foreach (var tree in Running())
            try
            {
                tree.Kill();
                killed.Add(tree.Exited);
            }
            catch (Exception e) { failed ??= e; }
        await Task.WhenAll(killed).WaitAsync(TimeSpan.FromSeconds(1));
        if (failed is not null) ExceptionDispatchInfo.Throw(failed);

        Group[] inner;
        lock (gate) inner = [.. inside];
        await Task.WhenAll(inner.Select(group => group.DisposeAsync().AsTask()));

        // As for a passing file hold, ten waits from 1 to 512 ms. Only an empty reading releases the place.
        for (var delay = 1; ; delay *= 2)
        {
            if (Measure().Processes == 0)
            {
                await place.FlushAsync().WaitAsync(TimeSpan.FromSeconds(1));
                lock (gate)
                {
                    var reading = place.Measure();
                    if (reading.Processes == 0 && place.TrySeal())
                    {
                        place.Dispose();
                        last = reading;
                        break;
                    }
                }
            }
            if (delay > 512) throw new TimeoutException("the group's processes have not exited");
            await Task.Delay(delay);
        }
        around?.Forget(this);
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
