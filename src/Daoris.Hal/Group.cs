namespace Daoris.Hal;

/// <summary>A group over the place it starts in: the machine's own place, or the group around it, so every program started
/// in a group is known to each group around it. It holds nothing of the system's: its kill ends each of its programs as
/// <see cref="ITree.Kill"/> does, and what it starts after goes on at once. Each system and the stand-in open their groups
/// as this one; a group with caps of its own will start in a place the system gives it.
/// A start holds the group it starts in and each group around it, so starts under one outermost group run one at a time,
/// and a group's kill and disposal wait for a start in progress in it or inside it.</summary>
public sealed class Group(IProcesses place) : IGroup
{
    readonly object gate = new();
    readonly HashSet<ITree> trees = [];
    Task? ending;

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

    public IGroup OpenGroup() => new Group(this);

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

    static async Task End(ITree[] running)
    {
        foreach (var tree in running) tree.Kill();
        foreach (var tree in running) await tree.Exited;
    }

    ITree[] Running()
    {
        lock (gate) return [.. trees];
    }
}
