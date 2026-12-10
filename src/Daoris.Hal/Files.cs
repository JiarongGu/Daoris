namespace Daoris.Hal;

public enum EntryKind { File, Folder }

/// <summary>What is at a place: a file with its length, or a folder (length 0), and when it last changed.</summary>
public readonly record struct Entry(FilePath Path, EntryKind Kind, long Length, DateTimeOffset Modified);

/// <summary>Why a file act was refused.</summary>
public enum FileFaultKind { NotFound, Taken, Denied, Busy, NoSpace, BadName, Other }

/// <summary>A file act's refusal: what, and where. The kind is what a layer above acts on, the message what a reader sees.</summary>
public sealed class FileFault(FileFaultKind kind, FilePath path, string message, Exception? inner = null) : IOException(message, inner)
{
    public FileFaultKind Kind { get; } = kind;

    /// <summary>The place refused.</summary>
    public FilePath Path { get; } = path;
}

/// <summary>The machine's files, for the layers above. A read never blocks a write or a move: a reader keeps what it opened,
/// and a whole write lands as one step, so the file is the old content or the new one, never a mixture, even across a
/// crash. The contract promises no wait: whatever an implementation absorbs inside one act is its own, and the time to try
/// again is the caller's. Every refusal is a <see cref="FileFault"/> (a cancel stays an
/// <see cref="OperationCanceledException"/>; a file never written reads as none, no fault), of a kind:
/// NotFound, the place or a folder on the way is not there. Taken, the place holds what the act cannot take (a folder where
/// a file is read, written or moved over; a folder that still holds entries, deleted without `tree`). Denied, the system will
/// not open it to Daoris (a read-only file to write or delete, an access list), or a hold that outlasted what the
/// implementation absorbs and shows as a denial. Busy, another program holds it past what the implementation absorbs:
/// trying again at once is pointless, and the act is safe to send again unchanged (a whole write leaves the old content,
/// and a temp of its own it could not remove is swept by the next whole write of the file; a tree delete may be part done
/// and goes on where it stopped), whether and when being the caller's. NoSpace, the volume is full. BadName, a name the
/// system cannot hold. Other, the rest (another volume for a move, a folder moved into itself), with the system's message.
/// A caller's own mistake (a watch's bound below one) stays an argument exception, and a stream <see cref="OpenRead"/>
/// gave fails later as streams do.</summary>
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
