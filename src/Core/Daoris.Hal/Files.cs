using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Hal;

public enum EntryKind { File, Folder }

/// <summary>A folder's length is 0. Link describes the entry itself, even in a listing.
/// A stat can give an identity shared by hard links and kept through a rename. A folder can also give its resolved path.
/// A file's stat can give when the system last changed it (<paramref name="Changed"/>), which a program that puts <paramref name="Modified"/> back does not set.
/// <paramref name="Now"/> is what the clock that gives that time said as this was told. There is none where another system keeps the file, for its clock is not the one here.</summary>
public readonly record struct Entry(FilePath Path, EntryKind Kind, long Length, DateTimeOffset Modified,
    FilePath? Resolved = null, bool Link = false, string? Identity = null, DateTimeOffset? Changed = null, DateTimeOffset? Now = null);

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

    /// <summary>Holds a file for this process until the hold is disposed, which removes its own file only, or the process ends. The
    /// file says who holds it (<see cref="HeldFile"/>), and is held as long as that process runs: one it left behind, or
    /// that names none, is taken over. Held by another: no hold, and what that holder wrote.</summary>
    ValueTask<(IDisposable? Hold, string? Holder)> TryHoldAsync(FilePath path, IReadOnlyDictionary<string, string> says);

    /// <summary>Its folder must exist and a folder at the place is refused. A cancel before the content is in place
    /// changes nothing; after it, the write is done.</summary>
    ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default);

    /// <summary>None where nothing is.</summary>
    ValueTask<Entry?> StatAsync(FilePath path);

    /// <summary>Each entry once, in no set order, not what its folders hold; a folder not there is refused.</summary>
    IAsyncEnumerable<Entry> ListAsync(FilePath folder);

    /// <summary>Makes any parent it lacks; one already there is left as it is.</summary>
    ValueTask CreateFolderAsync(FilePath folder);

    /// <summary>Makes a folder, where nothing is yet, that leads to <paramref name="folder"/>, on another drive too: a path through it reaches what is there.
    /// A stat and a listing tell it as a link, and a move and a delete take it alone. What it leads to is not listed through it, so a program that
    /// clears or copies a tree stays out. Other: the system, or the volume, keeps none.</summary>
    ValueTask LinkFolderAsync(FilePath path, FilePath folder) =>
        ValueTask.FromException(new FileFault(FileFaultKind.Other, path, $"'{path}' cannot be a link: this system makes none"));

    /// <summary>Brings a file's bytes to a place where nothing is yet, on another volume too, and with them the time it was last written where the system keeps one.
    /// It is not one step: a copy cut short can leave part of a file. A link is followed.</summary>
    async ValueTask CopyAsync(FilePath from, FilePath to, CancellationToken ct = default)
    {
        if (await StatAsync(to).ConfigureAwait(false) is not null) throw new FileFault(FileFaultKind.Taken, to, $"'{to}' is there already");
        await WriteWholeAsync(to, await ReadAsync(from, ct).ConfigureAwait(false) ?? throw new FileFault(FileFaultKind.NotFound, from, $"'{from}' is not there"), ct).ConfigureAwait(false);
    }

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

/// <summary>What a held file says: a JSON object, its holder's process id as `pid` beside what else the holder gives. A program outside
/// Daoris that shares the file writes and reads the same (`tools/receipt.ts`).</summary>
public static class HeldFile
{
    public static byte[] By(int pid, IReadOnlyDictionary<string, string> says)
    {
        var file = new JsonObject { ["pid"] = pid };
        foreach (var (name, value) in says) file.Add(name, value);
        return Encoding.UTF8.GetBytes(file.ToJsonString());
    }

    /// <summary>None where the file names no process.</summary>
    public static int? Pid(string? file)
    {
        try { return (string.IsNullOrEmpty(file) ? null : JsonNode.Parse(file)) is JsonObject held && held["pid"] is JsonValue pid && pid.TryGetValue<int>(out var id) ? id : null; }
        catch (JsonException) { return null; }
    }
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
