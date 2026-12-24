namespace Daoris.Hal.Protocol;

/// <summary>A program's three streams, beside a start's reply and never in the record: bytes flow straight between its caller and the program. Disposing
/// them lets the program go: where it still runs the Hal service ends it, given its grace, and reads what it says meanwhile, which is dropped.</summary>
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

    /// <summary>A file opened to read several parts of it: on a share or in a distribution every opening is a trip there. It stays the file that was at the path.
    /// Its reader disposes it soon, for until then no program of Windows can put another in its place there. A stand-in that keeps no file open gives all of
    /// it at once.</summary>
    async ValueTask<Stream> OpenReadAsync(string path) => await ReadAsync(path).ConfigureAwait(false) is { } all
        ? new MemoryStream(all, writable: false) : throw new HalFault(Fault.NotFound, $"'{path}' is not there");

    /// <summary>One part: at most the supplied buffer from a byte offset. Zero at EOF.</summary>
    async ValueTask<int> ReadRangeAsync(string path, long offset, Memory<byte> buffer, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var file = await OpenReadAsync(path).ConfigureAwait(false);
        await using var closing = file.ConfigureAwait(false);
        file.Position = offset;
        return await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct).ConfigureAwait(false);
    }

    ValueTask<FileEntry?> StatAsync(string path);

    /// <summary>What the folder named holds, each path under the lease's folder.</summary>
    ValueTask<IReadOnlyList<(string Path, FileEntry Entry)>> ListAsync(string path = "", int most = int.MaxValue);

    ValueTask WriteWholeAsync(string path, ReadOnlyMemory<byte> content, CancellationToken ct = default);

    /// <summary>Only on a write lease: holds a file until the hold is disposed, which removes it, or the process that holds it ends. The file is a JSON
    /// object, that process's id as `pid` beside what the caller says, and a program outside Daoris that shares the file keeps the same rule
    /// (`tools/receipt.ts`). Held by another: no hold, and what that holder wrote.</summary>
    ValueTask<(IDisposable? Hold, string? Holder)> TryHoldAsync(string path, IReadOnlyDictionary<string, string> says);

    ValueTask CreateFolderAsync(string path = "");
}

/// <summary>A folder's changes as the platform tells them, beside a `watch.open@1` reply: one reader, and past the open's `most` waiting untaken, one
/// rescan of the folder. Disposing it lets the watch go, and its changes end.</summary>
public sealed class FolderWatch(string name, IAsyncEnumerable<FolderChange> changes, Task ready, Action release) : IAsyncEnumerable<FolderChange>, IDisposable
{
    int released;

    /// <summary>Its generated name, `~` followed by the open's sequence number.</summary>
    public string Name => name;

    /// <summary>Done once every change from then on is told, which on a system that has to start first is later than the open's answer. It fails with a
    /// <see cref="HalFault"/> where the folder cannot be watched, and the watch has ended.</summary>
    public Task Ready => ready;

    public IAsyncEnumerator<FolderChange> GetAsyncEnumerator(CancellationToken ct = default) => changes.GetAsyncEnumerator(ct);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref released, 1) == 0) release();
    }
}

/// <summary>A path to look at again, or a folder to look at whole (a rescan), relative to the watched folder as a lease's paths are (empty: the folder
/// itself).</summary>
public readonly record struct FolderChange(string Path, bool Rescan);
