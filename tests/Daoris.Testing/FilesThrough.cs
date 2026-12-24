using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The files as they are, for a test's stand-in to change only the acts it means; <see cref="Inner"/> reaches them
/// past it.</summary>
public class FilesThrough(IFiles inner) : IFiles
{
    public IFiles Inner => inner;
    public virtual ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default) => inner.ReadAsync(path, ct);
    public virtual Stream OpenRead(FilePath path) => inner.OpenRead(path);
    public virtual ValueTask<(IDisposable? Hold, string? Holder)> TryHoldAsync(FilePath path, IReadOnlyDictionary<string, string> says) => inner.TryHoldAsync(path, says);
    public virtual ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => inner.WriteWholeAsync(path, content, ct);
    public virtual ValueTask<Entry?> StatAsync(FilePath path) => inner.StatAsync(path);
    public virtual IAsyncEnumerable<Entry> ListAsync(FilePath folder) => inner.ListAsync(folder);
    public virtual ValueTask CreateFolderAsync(FilePath folder) => inner.CreateFolderAsync(folder);
    public virtual ValueTask LinkFolderAsync(FilePath path, FilePath folder) => inner.LinkFolderAsync(path, folder);
    public virtual ValueTask CopyAsync(FilePath from, FilePath to, CancellationToken ct = default) => inner.CopyAsync(from, to, ct);
    public virtual ValueTask MoveAsync(FilePath from, FilePath to) => inner.MoveAsync(from, to);
    public virtual ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default, string? identity = null) => inner.DeleteAsync(path, tree, ct, identity);
    public virtual IWatch Watch(FilePath folder, int most) => inner.Watch(folder, most);
}
