namespace Daoris.Hal;

public enum EntryKind { File, Folder }

/// <summary>A folder's length is 0. Link describes the entry itself, even in a listing.
/// A folder stat can give its resolved path and an identity that follows it through a rename.</summary>
public readonly record struct Entry(FilePath Path, EntryKind Kind, long Length, DateTimeOffset Modified,
    FilePath? Resolved = null, bool Link = false, string? Identity = null);

public enum FileFaultKind { NotFound, Taken, Denied, Busy, NoSpace, BadName, Other }

public sealed class FileFault(FileFaultKind kind, FilePath path, string message, Exception? inner = null) : IOException(message, inner)
{
    public FileFaultKind Kind { get; } = kind;

    public FilePath Path { get; } = path;
}

/// <summary>A read never blocks a write or a move, and a whole write lands as one step; no wait is promised. A refusal is
/// a <see cref="FileFault"/> of a kind below; a cancel stays an <see cref="OperationCanceledException"/>.
/// NotFound: the place, or a folder on the way, is not there.
/// Taken: the place holds what the act cannot take (a folder where a file is wanted; a folder with entries, deleted without `tree`).
/// Denied: the system will not open it to Daoris, or a hold outlasted what the implementation absorbs.
/// Busy: another program holds it past what is absorbed; the act is safe to send again unchanged, though not at once.
/// NoSpace: the volume is full.
/// BadName: a name the system cannot hold.
/// Other: the rest (another volume for a move, a folder moved into itself).</summary>
public interface IFiles
{
    /// <summary>None where nothing is; a folder is refused.</summary>
    ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default);

    Stream OpenRead(FilePath path);

    /// <summary>Create a readable file exclusively or return null if occupied. Disposing the hold removes only its own file.</summary>
    IDisposable? TryHold(FilePath path, ReadOnlyMemory<byte> content);

    /// <summary>Its folder must exist and a folder at the place is refused. A cancel before the content is in place
    /// changes nothing; after it, the write is done.</summary>
    ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default);

    /// <summary>None where nothing is.</summary>
    ValueTask<Entry?> StatAsync(FilePath path);

    /// <summary>Each entry once, in no set order, not what its folders hold; a folder not there is refused.</summary>
    IAsyncEnumerable<Entry> ListAsync(FilePath folder);

    /// <summary>Makes any parent it lacks; one already there is left as it is.</summary>
    ValueTask CreateFolderAsync(FilePath folder);

    /// <summary>One step on one volume: a file over any file at the target, a folder only to a free one. Refused: another
    /// volume, a folder at a file's target, a folder into itself.</summary>
    ValueTask MoveAsync(FilePath from, FilePath to);

    /// <summary>Removes a file, or a folder: one that holds anything only as a <paramref name="tree"/>, which takes all of it,
    /// read-only entries too. Nothing there is nothing to do. A cancel stops its waits, and a tree before each entry, the first included: the tree perhaps part gone.
    /// With an identity, only one pass over that directory is authorized. Another pass needs the caller's own checks again.</summary>
    ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default, string? identity = null);

    /// <summary>At most <paramref name="most"/> changes wait untaken, more are told as one rescan; a file is refused as taken.</summary>
    IWatch Watch(FilePath folder, int most);
}

/// <summary>Nothing but a whole write's temp matches: not `.a.txt.old.tmp`, nor another file's temp.</summary>
public static class TempNames
{
    const int Random = 32;

    public static string For(string fileName) => $".{fileName}.{Guid.NewGuid():N}.tmp";

    /// <summary>Any file's whole-write temp, its own or another Daoris's: what a watch drops.</summary>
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
