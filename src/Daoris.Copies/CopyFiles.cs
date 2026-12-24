using System.Security.Cryptography;
using System.Text;
using Daoris.Hal.Protocol;
using Daoris.Passages;

namespace Daoris.Copies;

public sealed record BrowseRequest(string Folder, string? Lease, string? Identity, string? Destination, CopyRead Read, string? Blob = null);
public sealed record CopyRead(string Path, long Offset = 0, string? Stamp = null, string Mode = "file", int? Line = null);
/// <summary>One file or folder of a listing. A list of changes counts the lines of each, except a new file and one that is not text.</summary>
public sealed record CopyItem(string Path, bool Folder, long? Bytes = null, bool Untracked = false, int? Added = null, int? Removed = null);
public sealed record CopyPage(string? Issue = null, string? Stamp = null, long? Next = null, string? Text = null,
    IReadOnlyList<CopyItem>? Items = null, string? Image = null, long? Bytes = null, DateTimeOffset? Modified = null,
    string? Base = null, string? Candidate = null, string? Destination = null, string? Head = null, string? Reason = null,
    string? Data = null);

/// <summary>A bounded page on a Hal lease. Check the folder and checkout separately from the blob
/// so replacing a folder also invalidates continuations into otherwise identical files.</summary>
sealed class CopyFiles(Func<string, string> portable)
{
    // The times of files are the system's own, whatever clock the record keeps.
    readonly SourceFiles sources = new(TimeProvider.System);
    internal const int Size = 64 << 10;
    // A file taken as it is comes in parts. Each is a whole number of base64 groups and small enough for one message.
    internal const int Part = 3 << 20;
    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    // What else a name cannot hold is the system's to refuse, at its own door.
    internal static bool Relative(Func<string, string> portable, string path) => path == "" ||
        portable(path) == path && !path.Contains('\0') &&
        path.Split('/').All(p => p is not ("" or "." or "..") && !p.Equals(".git", StringComparison.OrdinalIgnoreCase));

    /// <summary>A file of a folder no checkout holds, on a lease of the reader's own. It names no occupant and starts no program, so it takes no turn
    /// among the checkouts being made, cleared and compared.</summary>
    public async Task<CopyPage> OpenAsync(HalClient hal, BrowseRequest ask, DateTimeOffset by, CancellationToken ct)
    {
        if (!Sound(ask.Read)) return new("invalid");
        try
        {
            using var files = (await hal.OpenLeaseAsync(ask.Folder, by, cancel: ct)).Required();
            return await ReadAsync(files, ask, "", ct);
        }
        catch (HalFault e) when (e.Fault == Fault.BadName) { return new("invalid"); }
    }

    public bool Sound(CopyRead read) => read.Offset >= 0 && Relative(portable, read.Path);

    public async Task<CopyPage> ReadAsync(ILease files, BrowseRequest ask, string checkout, CancellationToken ct)
    {
        var read = ask.Read;
        try
        {
            ct.ThrowIfCancellationRequested();
            var root = await files.StatAsync("");
            if (root is not { Folder: true, Link: false }) return new("missing");
            if (ask.Identity is not null && ask.Identity != root.Identity) return new("changed");
            var path = "";
            var entry = root;
            foreach (var part in read.Path.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                path = path.Length == 0 ? part : $"{path}/{part}";
                entry = await files.StatAsync(path);
                if (entry is null) return new("missing");
                if (entry.Link) return new("link");
            }
            var key = $"{checkout}/{root.Identity}/{path}";
            CopyPage page;
            if (entry.Folder)
            {
                if (ask.Blob is not null) return new("changed");
                var entries = await files.ListAsync(path, 32769);
                if (entries.Count > 32768) return new("large");
                var items = entries.Where(e => !e.Entry.Link && Relative(portable, e.Path))
                    .Select(e => new CopyItem(e.Path, e.Entry.Folder, e.Entry.Length))
                    .OrderByDescending(e => e.Folder).ThenBy(e => e.Path, StringComparer.Ordinal).ToArray();
                page = List(items, read, $"{key}/{entry.Identity}");
                if (await files.StatAsync(path) is not { Folder: true, Link: false } current || current.Identity != entry.Identity)
                    return new("changed");
            }
            else if (read.Mode == "save") page = await PartAsync(files, read, path, $"{key}/save", entry, ct);
            else
            {
                if (await sources.OpenAsync(files, path, entry, ask.Blob, ct) is not { } source) return new("changed");
                var stamp = $"{Hash(key)}/{source.Id}";
                if (ask.Blob is not null && ask.Blob != source.Id || read.Stamp is not null && read.Stamp != stamp) return new("changed");
                page = (read.Mode == "preview" ? ImageType(path) : null) is { } mime ? await ImageAsync(files, path, mime, entry, ct)
                    : source.IsText ? await TextAsync(source, read, ct) : new("binary");
                if (!await source.HoldsAsync(ct)) return new("changed");
                if (page.Issue is null) page = page with { Stamp = stamp, Bytes = entry.Length, Modified = entry.Modified };
            }
            if ((await files.StatAsync(""))?.Identity != root.Identity) return new("changed");
            return page;
        }
        catch (HalFault fault) when (fault.Fault == Fault.NotFound) { return new("missing"); }
    }

    internal static CopyPage List(CopyItem[] items, CopyRead read, string key)
    {
        var stamp = Hash(key + "\0" + string.Join('\0', items.Select(i => $"{i.Folder}/{i.Untracked}/{i.Bytes}/{i.Path}")));
        if (read.Offset < 0 || read.Offset > items.Length || read.Stamp is not null && read.Stamp != stamp) return new("changed");
        var start = (int)read.Offset;
        var end = Math.Min(start + 100, items.Length);
        return new(Stamp: stamp, Items: items[start..end], Next: end < items.Length ? end : null);
    }

    static string? ImageType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".webp" => "image/webp", ".gif" => "image/gif",
        _ => null,
    };

    /// <summary>One part of a file's own bytes, whatever its format or size. Hashing the whole file again for every part would cost
    /// more than reading it, so the parts are held together by the file itself, its length and when it was last written and changed. None is taken while a later
    /// write could leave all of those as they are.</summary>
    async Task<CopyPage> PartAsync(ILease files, CopyRead read, string path, string key, FileEntry entry, CancellationToken ct)
    {
        var version = FileVersion.Of(entry);
        var stamp = Hash($"{key}/{version.Identity}/{version.Length}/{version.Modified.UtcTicks}/{version.Changed?.UtcTicks}");
        if (read.Stamp is not null && read.Stamp != stamp || read.Offset > entry.Length) return new("changed");
        await sources.SettleAsync(files, path, entry, ct);
        var buffer = new byte[(int)Math.Min(Part, entry.Length - read.Offset)];
        var count = await files.ReadRangeAsync(path, read.Offset, buffer, ct);
        if (count != buffer.Length || await files.StatAsync(path) is not { Folder: false, Link: false } now || FileVersion.Of(now) != version) return new("changed");
        var end = read.Offset + count;
        return new(Stamp: stamp, Next: end < entry.Length ? end : null, Bytes: entry.Length, Modified: entry.Modified,
            Data: $"data:application/octet-stream;base64,{Convert.ToBase64String(buffer)}");
    }

    static async Task<CopyPage> ImageAsync(ILease files, string path, string mime, FileEntry entry, CancellationToken ct)
    {
        if (entry.Length > 2 << 20) return new("large");
        var buffer = new byte[(int)entry.Length];
        var count = await files.ReadRangeAsync(path, 0, buffer, ct);
        return new(Image: $"data:{mime};base64,{Convert.ToBase64String(buffer, 0, count)}");
    }

    static async Task<CopyPage> TextAsync(SourceFile source, CopyRead read, CancellationToken ct)
    {
        var start = read.Offset;
        if (start > source.Length) return new("changed");
        if (read is { Line: > 1 and var line, Offset: 0 })
        {
            if (await source.StartOfAsync(line, ct) is not { } found) return new("line");
            start = found;
        }
        return await source.PageAsync(start, Size, ct) is { } page ? new(Text: page.Text, Next: page.Next) : new("binary");
    }

    /// <summary>A page of a diff, always whole lines.</summary>
    internal static CopyPage Diff(ReadOnlySpan<byte> bytes, long start, string stamp)
    {
        var end = bytes.Length;
        if (end > Size && (end = bytes[..Size].LastIndexOf((byte)'\n') + 1) == 0) return new("large");
        // Its lines each carry a selection control. Bound their count as well as the bytes.
        var left = 400;
        for (int i = 0; i < end; i++)
            if (bytes[i] == '\n' && --left == 0) { end = i + 1; break; }
        return TextPage.Read(bytes[..end]) is { } text ? new(Stamp: stamp, Text: text, Next: end < bytes.Length ? start + end : null) : new("binary");
    }
}
