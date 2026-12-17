namespace Daoris.Hal.Protocol;

/// <summary>A program's three streams, beside a start's reply and never in the record: bytes flow straight between its caller and the program. Disposing
/// them lets the program go: the Hal service disposes its tree, once, which ends it where it still runs.</summary>
public sealed class ProgramStreams(Stream input, Stream output, Stream error, Action release) : IDisposable
{
    int released;

    public Stream Input => input;
    public Stream Output => output;
    public Stream Error => error;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref released, 1) == 0) release();
    }
}

/// <summary>A service's lease on a folder, beside a `lease.open@1` reply: judged and recorded at its open alone, each use the caller's own call into the
/// platform. A use names a path under the folder (empty: the folder itself); one that leaves it is BadName. A use refused throws <see cref="HalFault"/>:
/// Denied for a change on a lease that only looks, Ended once the lease ended, else the platform's kind. Disposing it lets the lease go.</summary>
public interface ILease : IDisposable
{
    /// <summary>Its generated name, `~` followed by the open's sequence number.</summary>
    string Name { get; }

    /// <summary>None where nothing is.</summary>
    ValueTask<byte[]?> ReadAsync(string path, CancellationToken ct = default);

    /// <summary>Read at most the supplied buffer from a byte offset. Zero at EOF.</summary>
    ValueTask<int> ReadRangeAsync(string path, long offset, Memory<byte> buffer, CancellationToken ct = default);

    ValueTask<FileEntry?> StatAsync(string path);

    /// <summary>What the folder named holds, each path under the lease's folder.</summary>
    ValueTask<IReadOnlyList<(string Path, FileEntry Entry)>> ListAsync(string path = "", int most = int.MaxValue);

    ValueTask WriteWholeAsync(string path, ReadOnlyMemory<byte> content, CancellationToken ct = default);

    /// <summary>Only on a write lease. The caller disposes a successful hold to remove the file.</summary>
    ValueTask<IDisposable?> TryHoldAsync(string path, ReadOnlyMemory<byte> content);

    ValueTask CreateFolderAsync(string path = "");
}

/// <summary>A folder's changes as the platform tells them, beside a `watch.open@1` reply: one reader, and past the open's `most` waiting untaken, one
/// rescan of the folder. Disposing it lets the watch go, and its changes end.</summary>
public sealed class FolderWatch(string name, IAsyncEnumerable<FolderChange> changes, Action release) : IAsyncEnumerable<FolderChange>, IDisposable
{
    int released;

    /// <summary>Its generated name, `~` followed by the open's sequence number.</summary>
    public string Name => name;

    public IAsyncEnumerator<FolderChange> GetAsyncEnumerator(CancellationToken ct = default) => changes.GetAsyncEnumerator(ct);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref released, 1) == 0) release();
    }
}

/// <summary>A path to look at again, or a folder to look at whole (a rescan), relative to the watched folder as a lease's paths are (empty: the folder
/// itself).</summary>
public readonly record struct FolderChange(string Path, bool Rescan);
