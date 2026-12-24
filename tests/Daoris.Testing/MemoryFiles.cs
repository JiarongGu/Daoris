using System.Text;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The files contract in memory, for the layers above to test on with no disk: the same rules as the system's
/// (held to them by <see cref="FilesChecks"/>), every root already there, names compared ordinally. A watch is told each
/// change as it is made: a whole write as its file (it makes no temp), a move as both its places, a folder made or moved in as a
/// rescan of it, a delete as its place, a watched folder deleted as its end; told once the change is made and the stand-in's
/// lock let go.</summary>
public sealed class MemoryFiles(TimeProvider? time = null) : IFiles
{
    readonly TimeProvider time = time ?? new FakeClock();
    readonly object gate = new();
    readonly Dictionary<FilePath, Node> nodes = [];
    readonly List<(FilePath Folder, Watching Watch)> watches = [];

    // No two writes share a change time, as a disk's own clock has it for writes far enough apart. So a stat finds the time of the last one over.
    long writes;

    sealed record Node(byte[]? Content, DateTimeOffset Modified, DateTimeOffset? Changed = null)
    {
        public bool IsFolder => Content is null;
        public string? Identity { get; } = Content is null ? Guid.NewGuid().ToString("N") : null;
    }

    public event Action<FilePath>? ReadFile;
    public Func<FilePath, FilePath?>? ResolveFolder { get; set; }

    public ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        byte[]? bytes;
        lock (gate) bytes = Read(path);
        if (bytes is not null) ReadFile?.Invoke(path);
        return ValueTask.FromResult(bytes);
    }

    byte[]? Read(FilePath path)
    {
        if (IsFolder(path)) throw Taken(path, "is a folder");
        return nodes.TryGetValue(path, out var node) ? [.. node.Content!] : null;
    }

    public Stream OpenRead(FilePath path)
    {
        lock (gate)
        {
            if (path.Parent is { } folder && !IsFolder(folder)) throw NotFound(folder, "is not a folder");
            return new MemoryStream(Read(path) ?? throw NotFound(path, "is not there"), writable: false);
        }
    }

    /// <summary>One process runs in this machine, the test's own.</summary>
    public ValueTask<(IDisposable? Hold, string? Holder)> TryHoldAsync(FilePath path, IReadOnlyDictionary<string, string> says)
    {
        List<Action> told = [];
        Node held;
        lock (gate)
        {
            if (nodes.GetValueOrDefault(path)?.Content is { } there && Encoding.UTF8.GetString(there) is var holder && HeldFile.Pid(holder) == Environment.ProcessId)
                return new((null, holder));
            Write(path, HeldFile.By(Environment.ProcessId, says), told);
            held = nodes[path];
        }
        Tell(told);
        return new((new Hold(this, path, held), null));
    }

    sealed class Hold(MemoryFiles files, FilePath path, Node held) : IDisposable
    {
        public void Dispose()
        {
            List<Action> told = [];
            lock (files.gate)
            {
                if (!ReferenceEquals(files.nodes.GetValueOrDefault(path), held)) return;
                files.nodes.Remove(path);
                files.Changing(path, told, deleted: true);
            }
            Tell(told);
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
        var folder = path.Parent ?? throw Taken(path, "is a root");
        if (!IsFolder(folder)) throw NotFound(folder, "is not a folder");
        if (nodes.TryGetValue(path, out var there) && there.IsFolder) throw Taken(path, "is a folder");
        ClearTemps(path);
        nodes[path] = new Node(content.ToArray(), time.GetUtcNow(), time.GetUtcNow().AddTicks(++writes));
        Changing(path, told);
    }

    public ValueTask<Entry?> StatAsync(FilePath path) => ValueTask.FromResult(Stat(path));

    internal Entry? Stat(FilePath path)
    {
        lock (gate)
        {
            Entry? entry = path.IsRoot ? new Entry(path, EntryKind.Folder, 0, default)
                : nodes.TryGetValue(path, out var node) ? Of(path, node) : null;
            if (entry is not { Kind: EntryKind.Folder } folder) return entry;
            // Another name for a folder shows the folder it leads to, where that one is here.
            var real = ResolveFolder?.Invoke(path);
            return folder with { Resolved = real, Identity = real is { } there && nodes.GetValueOrDefault(there)?.Identity is { } identity ? identity : folder.Identity };
        }
    }

    public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => List(folder).ToAsyncEnumerable();

    // An iterator, so a missing folder is refused when the listing is read, as the system's is.
    IEnumerable<Entry> List(FilePath folder)
    {
        List<Entry> entries;
        lock (gate)
        {
            if (!IsFolder(folder)) throw NotFound(folder, "is not a folder");
            entries = [.. Children(folder).Select(c => Of(c, nodes[c]))];
        }
        foreach (var entry in entries) yield return entry;
    }

    public ValueTask CreateFolderAsync(FilePath folder)
    {
        CreateFolder(folder);
        return ValueTask.CompletedTask;
    }

    public void CreateFolder(FilePath folder)
    {
        List<Action> told = [];
        lock (gate)
        {
            var missing = new Stack<FilePath>();
            for (FilePath? at = folder; at is { } place && !place.IsRoot && !nodes.ContainsKey(place); at = place.Parent) missing.Push(place);
            for (FilePath? at = folder; at is { } place && !place.IsRoot; at = place.Parent)
                if (nodes.TryGetValue(place, out var node) && !node.IsFolder) throw Taken(place, "is a file");
            foreach (var place in missing)
            {
                nodes[place] = new Node(null, time.GetUtcNow());
                Changing(place, told, appeared: true);
            }
        }
        Tell(told);
    }

    public ValueTask MoveAsync(FilePath from, FilePath to)
    {
        List<Action> told = [];
        lock (gate)
        {
            if (!nodes.TryGetValue(from, out var node)) throw NotFound(from, "is not there");
            if (!IsFolder(to.Parent ?? throw Taken(to, "is a root"))) throw NotFound(to.Parent.Value, "is not a folder");
            if (nodes.TryGetValue(to, out var there) && (node.IsFolder || there.IsFolder)) throw Taken(to, "is taken");
            if (node.IsFolder && to.IsUnder(from)) throw Other(from, "cannot move into itself");
            if (!to.IsUnder(RootOf(from))) throw Other(to, "is on another volume: a move is one step on one volume");
            foreach (var place in nodes.Keys.Where(k => k.IsUnder(from)).ToList())
            {
                var moved = nodes[place];
                nodes.Remove(place);
                nodes[place == from ? to : to / place.RelativeTo(from)] = moved;
            }
            Changing(from, told);
            Changing(to, told, appeared: node.IsFolder);
        }
        Tell(told);
        return ValueTask.CompletedTask;
    }

    public ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default, string? identity = null)
    {
        List<Action> told = [];
        lock (gate)
        {
            if (!nodes.TryGetValue(path, out var node)) return ValueTask.CompletedTask;
            if (identity is not null && (!tree || node.Identity != identity)) throw Taken(path, "is a different directory");
            if (tree && node.IsFolder) ct.ThrowIfCancellationRequested();
            var inside = nodes.Keys.Where(k => k != path && k.IsUnder(path)).ToList();
            if (node.IsFolder && inside.Count > 0 && !tree) throw Taken(path, $"holds {inside.Count} entries");
            foreach (var place in inside) nodes.Remove(place);
            nodes.Remove(path);
            Changing(path, told, deleted: true);
        }
        Tell(told);
        return ValueTask.CompletedTask;
    }

    public IWatch Watch(FilePath folder, int most)
    {
        var watch = new Watching(folder, most);
        lock (gate)
        {
            if (!IsFolder(folder))
                throw nodes.ContainsKey(folder) ? Taken(folder, "is a file") : NotFound(folder, "is not a folder");
            watches.Add((folder, watch));
        }
        watch.Hold(new Unwatch(this, watch));
        return watch;
    }

    static FileFault NotFound(FilePath path, string what) => new(FileFaultKind.NotFound, path, $"'{path}' {what}");

    static FileFault Taken(FilePath path, string what) => new(FileFaultKind.Taken, path, $"'{path}' {what}");

    static FileFault Other(FilePath path, string what) => new(FileFaultKind.Other, path, $"'{path}' {what}");

    /// <summary>A change at the place, for each watch over it, to tell once the lock is let go; a watch whose folder it deletes
    /// ends. A folder moved away is not followed: nothing is told of it.</summary>
    void Changing(FilePath place, List<Action> told, bool deleted = false, bool appeared = false)
    {
        foreach (var (folder, watch) in watches)
            if (deleted && folder.IsUnder(place)) told.Add(() => watch.End(NotFound(folder, "is gone")));
            else if (place != folder && place.IsUnder(folder)) told.Add(appeared ? () => watch.Appeared(place) : () => watch.Touched(place));
        if (deleted) watches.RemoveAll(w => w.Folder.IsUnder(place));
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
        node.IsFolder ? new(path, EntryKind.Folder, 0, node.Modified, Identity: node.Identity) : new(path, EntryKind.File, node.Content!.Length, node.Modified, Changed: node.Changed, Now: node.Changed?.AddMinutes(1));
}
