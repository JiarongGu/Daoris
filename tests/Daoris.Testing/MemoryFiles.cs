using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The files contract in memory, for the layers above to test on with no disk: the same rules as the system's
/// (held to them by <see cref="FilesChecks"/>), every root already there, names compared ordinally. A watch is told each
/// change as it is made: a whole write as its file (it makes no temp), a move as both its places, a delete as its place;
/// what a change tells is told once the change is made and the stand-in's lock let go, so a watch's reader, or its skip,
/// may use the files meanwhile. A turn is held in memory and makes no file; another's is waited out a second on its clock,
/// as long as the system's patience.</summary>
public sealed class MemoryFiles(TimeProvider? time = null) : IFiles
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    readonly TimeProvider time = time ?? TimeProvider.System;
    readonly object gate = new();
    readonly Dictionary<FilePath, Node> nodes = [];
    readonly Dictionary<FilePath, SemaphoreSlim> turns = [];
    readonly List<(FilePath Folder, Watching Watch)> watches = [];

    sealed record Node(byte[]? Content, DateTimeOffset Modified)
    {
        public bool IsFolder => Content is null;
    }

    public ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (IsFolder(path)) throw new IOException($"'{path}' is a folder");
            return ValueTask.FromResult<byte[]?>(nodes.TryGetValue(path, out var node) ? [.. node.Content!] : null);
        }
    }

    public Stream OpenRead(FilePath path)
    {
        lock (gate)
        {
            if (path.Parent is { } folder && !IsFolder(folder)) throw new DirectoryNotFoundException($"'{folder}' is not a folder");
            return new MemoryStream(ReadAsync(path).Result ?? throw new FileNotFoundException($"'{path}' is not there", path.Text), writable: false);
        }
    }

    public ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        List<Action> told = [];
        lock (gate) Write(path, content, told);
        Tell(told);
        return ValueTask.CompletedTask;
    }

    void Write(FilePath path, ReadOnlyMemory<byte> content, List<Action> told)
    {
        var folder = path.Parent ?? throw new IOException($"'{path}' is a root");
        if (!IsFolder(folder)) throw new DirectoryNotFoundException($"'{folder}' is not a folder");
        if (nodes.TryGetValue(path, out var there) && there.IsFolder) throw new IOException($"'{path}' is a folder");
        ClearTemps(path);
        nodes[path] = new Node(content.ToArray(), time.GetUtcNow());
        Changing(path, told);
    }

    public ValueTask<bool> CreateWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        List<Action> told = [];
        lock (gate)
        {
            if (nodes.TryGetValue(path, out var there) && !there.IsFolder)
            {
                ClearTemps(path);
                return ValueTask.FromResult(false);
            }
            Write(path, content, told);   // a folder there refused as a whole write refuses it
        }
        Tell(told);
        return ValueTask.FromResult(true);
    }

    public async ValueTask<IDisposable> HoldAsync(FilePath path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        SemaphoreSlim turn;
        lock (gate)
        {
            if (IsFolder(path)) throw new IOException($"'{path}' is a folder");
            if (path.Parent is { } folder && !IsFolder(folder)) throw new DirectoryNotFoundException($"'{folder}' is not a folder");
            if (!turns.TryGetValue(path, out turn!)) turns[path] = turn = new SemaphoreSlim(1, 1);
        }
        using var patience = new CancellationTokenSource(Patience, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, patience.Token);
        try { await turn.WaitAsync(either.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException($"'{path}' is another's turn"); }
        return new Turn(turn);
    }

    sealed class Turn(SemaphoreSlim turn) : IDisposable
    {
        int gone;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref gone, 1) == 0) turn.Release();
        }
    }

    public ValueTask<Entry?> StatAsync(FilePath path)
    {
        lock (gate)
        {
            Entry? entry = path.IsRoot ? new Entry(path, EntryKind.Folder, 0, default)
                : nodes.TryGetValue(path, out var node) ? Of(path, node) : null;
            return ValueTask.FromResult(entry);
        }
    }

    public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => List(folder).ToAsyncEnumerable();

    // An iterator, so a missing folder is refused when the listing is read, as the system's is.
    IEnumerable<Entry> List(FilePath folder)
    {
        List<Entry> entries;
        lock (gate)
        {
            if (!IsFolder(folder)) throw new DirectoryNotFoundException($"'{folder}' is not a folder");
            entries = [.. Children(folder).Select(c => Of(c, nodes[c]))];
        }
        foreach (var entry in entries) yield return entry;
    }

    public ValueTask CreateFolderAsync(FilePath folder)
    {
        List<Action> told = [];
        lock (gate)
        {
            var missing = new Stack<FilePath>();
            for (FilePath? at = folder; at is { } place && !place.IsRoot && !nodes.ContainsKey(place); at = place.Parent) missing.Push(place);
            for (FilePath? at = folder; at is { } place && !place.IsRoot; at = place.Parent)
                if (nodes.TryGetValue(place, out var node) && !node.IsFolder) throw new IOException($"'{place}' is a file");
            foreach (var place in missing)
            {
                nodes[place] = new Node(null, time.GetUtcNow());
                Changing(place, told);
            }
        }
        Tell(told);
        return ValueTask.CompletedTask;
    }

    public ValueTask MoveAsync(FilePath from, FilePath to)
    {
        List<Action> told = [];
        lock (gate)
        {
            if (!nodes.TryGetValue(from, out var node)) throw new FileNotFoundException($"'{from}' is not there", from.Text);
            if (!IsFolder(to.Parent ?? throw new IOException($"'{to}' is a root"))) throw new DirectoryNotFoundException($"'{to.Parent}' is not a folder");
            if (nodes.TryGetValue(to, out var there) && (node.IsFolder || there.IsFolder)) throw new IOException($"'{to}' is taken");
            if (node.IsFolder && to.IsUnder(from)) throw new IOException($"'{from}' cannot move into itself");
            if (!to.IsUnder(RootOf(from))) throw new IOException($"'{to}' is on another volume: a move is one step on one volume");
            foreach (var place in nodes.Keys.Where(k => k.IsUnder(from)).ToList())
            {
                var moved = nodes[place];
                nodes.Remove(place);
                nodes[place == from ? to : to / place.RelativeTo(from)] = moved;
            }
            Changing(from, told);
            Changing(to, told);
        }
        Tell(told);
        return ValueTask.CompletedTask;
    }

    public ValueTask DeleteAsync(FilePath path, bool tree = false)
    {
        List<Action> told = [];
        lock (gate)
        {
            if (!nodes.TryGetValue(path, out var node)) return ValueTask.CompletedTask;
            var inside = nodes.Keys.Where(k => k != path && k.IsUnder(path)).ToList();
            if (node.IsFolder && inside.Count > 0 && !tree) throw new IOException($"'{path}' holds {inside.Count} entries");
            foreach (var place in inside) nodes.Remove(place);
            nodes.Remove(path);
            Changing(path, told);
        }
        Tell(told);
        return ValueTask.CompletedTask;
    }

    public ValueTask<FilePath> TrueNameAsync(FilePath path)
    {
        lock (gate)
        {
            if (!path.IsRoot && !nodes.ContainsKey(path)) throw new FileNotFoundException($"'{path}' is not there", path.Text);
            return ValueTask.FromResult(path);
        }
    }

    public IWatch Watch(FilePath folder, int most, Func<FilePath, bool>? skip = null)
    {
        var watch = new Watching(most, skip);
        lock (gate)
        {
            if (!IsFolder(folder))
                throw nodes.ContainsKey(folder) ? new IOException($"'{folder}' is a file") : new DirectoryNotFoundException($"'{folder}' is not a folder");
            watches.Add((folder, watch));
        }
        watch.Hold(new Unwatch(this, watch));
        return watch;
    }

    /// <summary>A change at the place, for each watch over it, to tell once the lock is let go; a watch whose folder it was,
    /// or held, is gone.</summary>
    void Changing(FilePath place, List<Action> told)
    {
        foreach (var (folder, watch) in watches)
            if (folder.IsUnder(place)) told.Add(watch.Leave);
            else if (place.IsUnder(folder)) told.Add(() => watch.Changed(place));
        watches.RemoveAll(w => w.Folder.IsUnder(place));   // gone now: a folder made again in its place is not its own
    }

    static void Tell(List<Action> told)
    {
        foreach (var tell in told) tell();
    }

    sealed class Unwatch(MemoryFiles files, Watching watch) : IDisposable
    {
        public void Dispose()
        {
            lock (files.gate) files.watches.RemoveAll(w => w.Watch == watch);
        }
    }

    static FilePath RootOf(FilePath path)
    {
        while (path.Parent is { } up) path = up;
        return path;
    }

    /// <summary>What a dead writer left of the file: the files beside it named as its temps, never a folder.</summary>
    void ClearTemps(FilePath path)
    {
        if (path.Parent is { } folder)
            foreach (var stale in Children(folder).Where(c => TempNames.IsTempOf(c.Name, path.Name) && !nodes[c].IsFolder).ToList()) nodes.Remove(stale);
    }

    bool IsFolder(FilePath path) => path.IsRoot || nodes.TryGetValue(path, out var node) && node.IsFolder;

    IEnumerable<FilePath> Children(FilePath folder) => nodes.Keys.Where(k => k.Parent == folder);

    static Entry Of(FilePath path, Node node) =>
        node.IsFolder ? new(path, EntryKind.Folder, 0, node.Modified) : new(path, EntryKind.File, node.Content!.Length, node.Modified);
}
