namespace Daoris.Hal;

public enum EntryKind { File, Folder }

/// <summary>What is at a place: a file with its length, or a folder (length 0), and when it last changed.</summary>
public readonly record struct Entry(FilePath Path, EntryKind Kind, long Length, DateTimeOffset Modified);

/// <summary>The machine's files, for the layers above. A read never blocks a write or a move: a reader keeps what it opened,
/// and a whole write lands as one step, so the file is the old content or the new one, never a mixture, even across a
/// crash. Refusals: an absent file is a <see cref="FileNotFoundException"/>, an absent folder on the way a
/// <see cref="DirectoryNotFoundException"/>, a place of the wrong kind an <see cref="IOException"/>, and what the system
/// will not open to Daoris (a read-only file to write, a folder it may not read) an <see cref="UnauthorizedAccessException"/>.</summary>
public interface IFiles
{
    /// <summary>The whole content; none where nothing is. A folder is refused.</summary>
    ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default);

    /// <summary>The content as a stream, for a large file.</summary>
    Stream OpenRead(FilePath path);

    /// <summary>Writes the file whole beside it (<see cref="TempNames"/>), then puts it in place in one step. Its folder must
    /// exist, and a folder at the place is refused. A temp of this file a dead writer left is removed first; one a live
    /// writer holds stays. A cancel before the content is in place changes nothing; once it is, the write is done.</summary>
    ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default);

    /// <summary>A whole write that lands only where nothing is, in one step: false, and nothing changed, where a file is in
    /// the place, so of writers racing to one place exactly one lands. The rest is as a whole write.</summary>
    ValueTask<bool> CreateWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default);

    /// <summary>A turn at the place, among every program of this user on this machine: held until it is let go or its
    /// holder ends, so no turn outlives its holder. Another's turn is waited out a while (about a second), then refused (an
    /// <see cref="IOException"/>), as a folder at the place is. Its folder must exist; the place is the turn's alone, and
    /// nothing else is kept there.</summary>
    ValueTask<IDisposable> HoldAsync(FilePath path, CancellationToken ct = default);

    /// <summary>What is at the place; none where nothing is.</summary>
    ValueTask<Entry?> StatAsync(FilePath path);

    /// <summary>Each entry of the folder once, in no set order; not what its folders hold. A folder that is not there is refused.</summary>
    IAsyncEnumerable<Entry> ListAsync(FilePath folder);

    /// <summary>Makes the folder and any parent it lacks; one already there is left as it is.</summary>
    ValueTask CreateFolderAsync(FilePath folder);

    /// <summary>Moves a file over whatever file is at the target, or a folder with all it holds to a free target, in one step
    /// on one volume: a move to another volume is refused, as a folder at a file's target, or a folder moved into itself, is.</summary>
    ValueTask MoveAsync(FilePath from, FilePath to);

    /// <summary>Removes a file, or a folder: one that holds anything only as a <paramref name="tree"/>, which takes all of it,
    /// read-only entries too. Nothing there is nothing to do.</summary>
    ValueTask DeleteAsync(FilePath path, bool tree = false);

    /// <summary>The place as the file system resolves it: its case, its long names, its links followed. Two hard links to one
    /// file keep two names. One that is absent is refused.</summary>
    ValueTask<FilePath> TrueNameAsync(FilePath path);

    /// <summary>Watches the folder's whole tree from now on (<see cref="Watching"/>): what changes in it is told as the system
    /// tells it, never looked for again and again, so a reader that watches and then reads the folder misses nothing.
    /// <paramref name="most"/> is how many paths may wait untaken before they are told as lost, the caller's to choose;
    /// <paramref name="skip"/> what the caller does not want told (a build's output, say), passed over before it counts. A
    /// folder that is not there is refused, as a bound below one is.</summary>
    IWatch Watch(FilePath folder, int most, Func<FilePath, bool>? skip = null);
}

/// <summary>The names whole writes give their temps, one rule for every implementation: `.{file}.{32 hex digits}.tmp` beside
/// the file, so the next whole write of that file knows what a dead writer left of it, and nothing else matches: not a
/// file of someone's own (`.a.txt.old.tmp`), nor the temp of another file (`a.txt.backup`'s).</summary>
public static class TempNames
{
    const int Random = 32;

    public static string For(string fileName) => $".{fileName}.{Guid.NewGuid():N}.tmp";

    /// <summary>Whether the name is any whole write's temp, of whatever file: what a watch drops, its own and another Daoris's.</summary>
    public static bool IsTemp(string name)
    {
        var file = name.Length - 1 - 1 - Random - ".tmp".Length;   // `.`, the file's name, `.`, the digits, `.tmp`
        return file > 0 && name[0] == '.' && IsTempOf(name, name.Substring(1, file));
    }

    public static bool IsTempOf(string name, string fileName)
    {
        var prefix = "." + fileName + ".";
        if (name.Length != prefix.Length + Random + ".tmp".Length || !name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".tmp", StringComparison.Ordinal)) return false;
        foreach (var c in name.AsSpan(prefix.Length, Random)) if (!char.IsAsciiHexDigitLower(c)) return false;
        return true;
    }
}
