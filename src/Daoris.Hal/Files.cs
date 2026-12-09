namespace Daoris.Hal;

public enum EntryKind { File, Folder }

/// <summary>What is at a place: a file with its length, or a folder (length 0), and when it last changed.</summary>
public readonly record struct Entry(FilePath Path, EntryKind Kind, long Length, DateTimeOffset Modified);

/// <summary>The machine's files, for the layers above. A read never blocks a write: a reader keeps what it opened, and a
/// whole write lands as one step, so the file is the old content or the new one, never a mixture, even across a crash.</summary>
public interface IFiles
{
    /// <summary>The whole content; none where nothing is. A folder is refused.</summary>
    ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default);

    /// <summary>The content as a stream, for a large file; one that is absent is refused.</summary>
    Stream OpenRead(FilePath path);

    /// <summary>Writes the file whole beside it (<see cref="TempNames"/>), then puts it in place in one step. Its folder must
    /// exist. A temp of this file a dead writer left is removed first; one a live writer holds stays.</summary>
    ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default);

    /// <summary>What is at the place; none where nothing is.</summary>
    ValueTask<Entry?> StatAsync(FilePath path);

    /// <summary>Each entry of the folder once, in no set order; not what its folders hold. A folder that is not there is refused.</summary>
    IAsyncEnumerable<Entry> ListAsync(FilePath folder);

    /// <summary>Makes the folder and any parent it lacks; one already there is left as it is.</summary>
    ValueTask CreateFolderAsync(FilePath folder);

    /// <summary>Moves a file over whatever file is at the target, or a folder with all it holds to a free target.</summary>
    ValueTask MoveAsync(FilePath from, FilePath to);

    /// <summary>Removes a file, or a folder: one that holds anything only as a <paramref name="tree"/>. Nothing there is nothing to do.</summary>
    ValueTask DeleteAsync(FilePath path, bool tree = false);

    /// <summary>The place as the file system spells it: its case, its long names, its links followed. One that is absent is refused.</summary>
    ValueTask<FilePath> TrueNameAsync(FilePath path);
}

/// <summary>The names whole writes give their temps, one rule for every implementation: `.{file}.{random}.tmp` beside the
/// file, so the next whole write of that file knows what a dead writer left of it.</summary>
public static class TempNames
{
    public static string For(string fileName) => $".{fileName}.{Guid.NewGuid():N}.tmp";

    public static bool IsTempOf(string name, string fileName) =>
        name.Length > fileName.Length + 6 && name.StartsWith("." + fileName + ".", StringComparison.Ordinal) && name.EndsWith(".tmp", StringComparison.Ordinal);
}
