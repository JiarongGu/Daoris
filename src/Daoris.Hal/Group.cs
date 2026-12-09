namespace Daoris.Hal;

/// <summary>A group over the place the system gives it (<see cref="IGroupPlace"/>), each group inside it over a place inside
/// that one, so every program started in a group is known to each group around it and counted by each. Its kill ends each
/// of its programs as <see cref="ITree.Kill"/> does, and what it starts after goes on at once: the system's place is
/// never ended. Each system and the stand-in open their groups as this one.
/// A start holds the group it starts in and each group around it, so starts under one outermost group run one at a time,
/// and a group's kill and disposal wait for a start in progress in it or inside it. Once it has ended it reads what its
/// programs had used then, and its place is released.</summary>
public sealed class Group : IGroup
{
    readonly object gate = new();
    readonly HashSet<ITree> trees = [];
    readonly IGroupPlace place;
    readonly Group? around;
    Task? ending;
    Usage? last;

    public Group(IGroupPlace place) : this(place, null) { }

    Group(IGroupPlace place, Group? around) => (this.place, this.around) = (place, around);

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
        lock (gate) return ending is null ? new Group(place.Open(), this) : new Group(Nowhere.Place, this) { ending = Task.CompletedTask, last = default(Usage) };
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

    public void Kill()
    {
        foreach (var tree in Running()) tree.Kill();
    }

    public Task StopAsync(TimeSpan grace) => Task.WhenAll(Running().Select(tree => tree.StopAsync(grace)));   // asked together: one deadline

    public ValueTask DisposeAsync()
    {
        lock (gate) ending ??= Task.Run(() => End(Running()));   // once it is set no start joins; the kills run outside the lock
        return new(ending);
    }

    async Task End(ITree[] running)
    {
        foreach (var tree in running) tree.Kill();
        foreach (var tree in running) await tree.Exited;
        lock (gate)
        {
            try { last = place.Measure(); }
            finally { place.Dispose(); }   // released though its reading failed, which the disposal then tells
        }
    }

    ITree[] Running()
    {
        lock (gate) return [.. trees];
    }
}
