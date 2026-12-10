using System.Runtime.ExceptionServices;

namespace Daoris.Hal;

/// <summary>A group over the place the system gives it (<see cref="IGroupPlace"/>), each group inside it over a place inside
/// that one, so every program started in a group is known to each group around it and counted by each. Its kill ends each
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
    readonly IProcesses? origin;
    Task? ending;
    Usage? last;
    bool released;

    /// <summary>A group on a place, answering <see cref="Find"/> and <see cref="RequiredEnvironment"/> as the processes it was
    /// opened from; with none, nothing is found and nothing is required.</summary>
    public Group(IGroupPlace place, IProcesses? origin = null) : this(place, null, origin) { }

    Group(IGroupPlace place, Group? around, IProcesses? origin) => (this.place, this.around, this.origin) = (place, around, origin);

    public FilePath? Find(string program, IReadOnlyDictionary<string, string> environment, FilePath workingFolder) =>
        origin?.Find(program, environment, workingFolder);

    public IReadOnlyDictionary<string, string> RequiredEnvironment => origin?.RequiredEnvironment ?? new Dictionary<string, string>();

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

    /// <summary>Its reading; once it has ended, the one it read then, and where that failed, none from its released place.</summary>
    public Usage Measure()
    {
        lock (gate) return last ?? (released ? throw new InvalidOperationException("the group has ended and its last reading failed") : place.Measure());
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

    public Task StopAsync(TimeSpan grace)
    {
        Stopping.Checked(grace);   // refused as a tree refuses it, though none runs
        return Task.WhenAll(Running().Select(tree => tree.StopAsync(grace)));   // asked together: one deadline
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) ending ??= Task.Run(() => End(Running()));   // once it is set no start joins; the kills run outside the lock
        return new(ending);
    }

    /// <summary>Each program killed, though another's kill failed, those killed waited for, then its places released; the
    /// first kill that failed is what the disposal tells.</summary>
    async Task End(ITree[] running)
    {
        Exception? failed = null;
        var killed = new List<ITree>();
        foreach (var tree in running)
            try
            {
                tree.Kill();
                killed.Add(tree);
            }
            catch (Exception e) { failed ??= e; }
        try
        {
            foreach (var tree in killed) await tree.Exited;
        }
        finally { await Release(); }
        if (failed is not null) ExceptionDispatchInfo.Throw(failed);
    }

    async Task Release()
    {
        Group[] inner;
        lock (gate) inner = [.. inside];
        foreach (var group in inner)   // their places, nested in this one's, go first
            try { await group.DisposeAsync(); }
            catch (Exception) { }   // its own failure, told to whoever ends it
        try
        {
            lock (gate)
            {
                try { last = place.Measure(); }
                finally
                {
                    place.Dispose();   // released though its reading failed, which the disposal then tells
                    released = true;
                }
            }
        }
        finally { around?.Forget(this); }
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
