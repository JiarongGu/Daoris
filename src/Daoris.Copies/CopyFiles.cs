using System.Security.Cryptography;
using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Copies;

public sealed record BrowseRequest(string Folder, string? Lease, string? Identity, string? Destination, CopyRead Read, string? Blob = null);
public sealed record CopyRead(string Path, long Offset = 0, string? Stamp = null, string Mode = "file", int? Line = null);
public sealed record CopyItem(string Path, bool Folder, long? Bytes = null, bool Untracked = false);
public sealed record CopyPage(string? Issue = null, string? Stamp = null, long? Next = null, string? Text = null,
    IReadOnlyList<CopyItem>? Items = null, string? Image = null, long? Bytes = null, DateTimeOffset? Modified = null,
    string? Base = null, string? Candidate = null, string? Destination = null, string? Head = null, string? Reason = null);

/// <summary>A bounded page on a Hal lease. Check the folder and checkout separately from the blob
/// so replacing a folder also invalidates continuations into otherwise identical files.</summary>
sealed class CopyFiles(Programs programs)
{
    // Only the Copies reader uses this index. Never cache the path-to-blob lookup.
    readonly Dictionary<string, bool> binary = [];
    internal const int Size = 64 << 10;
    static readonly UTF8Encoding Utf8 = new(false, true);
    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static bool Relative(Programs programs, string path) => path == "" ||
        programs.Portable(path) == path && !path.AsSpan().ContainsAny(':', '\0') &&
        path.Split('/').All(p => p is not ("" or "." or "..") && !p.Equals(".git", StringComparison.OrdinalIgnoreCase));

    public async Task<CopyPage> ReadAsync(ILease files, string folder, BrowseRequest ask, string checkout, CancellationToken ct)
    {
        var read = ask.Read;
        try
        {
            ct.ThrowIfCancellationRequested();
            var root = await files.StatAsync("");
            if (root is not { Folder: true, Link: false }) return new("missing");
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
                var items = entries.Where(e => !e.Entry.Link && Relative(programs, e.Path))
                    .Select(e => new CopyItem(e.Path, e.Entry.Folder, e.Entry.Length))
                    .OrderByDescending(e => e.Folder).ThenBy(e => e.Path, StringComparer.Ordinal).ToArray();
                page = List(items, read, $"{key}/{entry.Identity}");
                if (await files.StatAsync(path) is not { Folder: true, Link: false } current || current.Identity != entry.Identity)
                    return new("changed");
            }
            else
            {
                var blob = await programs.BlobAsync(folder, ct, path);
                var stamp = $"{Hash(key)}/{blob}";
                if (ask.Blob is not null && ask.Blob != blob || read.Stamp is not null && read.Stamp != stamp) return new("changed");
                var mime = read.Mode == "preview" ? ImageType(path) : null;
                var check = mime is null && !binary.ContainsKey(blob);
                var isBinary = check ? await BinaryAsync(files, path, ct) : binary.GetValueOrDefault(blob);
                page = isBinary && mime is null ? new("binary") : await FileAsync(files, read, stamp, entry, mime, ct);
                if (await programs.BlobAsync(folder, ct, path) != blob) return new("changed");
                if (check) binary.Add(blob, isBinary);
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
        ".png" => "png", ".jpg" or ".jpeg" => "jpeg", ".webp" => "webp", ".gif" => "gif",
        _ => null,
    };

    static async Task<bool> BinaryAsync(ILease files, string path, CancellationToken ct)
    {
        var buffer = new byte[Size];
        var chars = new char[Utf8.GetMaxCharCount(Size)];
        var decoder = Utf8.GetDecoder();
        try
        {
            for (long offset = 0; ; offset += Size)
            {
                var count = await files.ReadRangeAsync(path, offset, buffer, ct);
                if (buffer.AsSpan(0, count).Contains((byte)0)) return true;
                decoder.GetChars(buffer, 0, count, chars, 0, flush: count < Size);
                if (count < Size) return false;
            }
        }
        catch (DecoderFallbackException) { return true; }
    }

    static async Task<CopyPage> FileAsync(ILease files, CopyRead read, string stamp, FileEntry entry, string? mime, CancellationToken ct)
    {
        if (mime is not null && entry.Length > 2 << 20) return new("large");
        if (read.Offset > entry.Length) return new("changed");
        var buffer = new byte[mime is null ? Size + 1 : (int)entry.Length];
        long start = read.Offset;
        var count = await files.ReadRangeAsync(read.Path, start, buffer, ct);
        if (mime is not null)
            return new(Stamp: stamp, Image: $"data:image/{mime};base64,{Convert.ToBase64String(buffer, 0, count)}",
                Bytes: entry.Length, Modified: entry.Modified);

        if (read.Line is > 1 and var line && read.Offset == 0)
        {
            // A line link can cross page boundaries. Bound even a search for a missing newline.
            while (true)
            {
                for (int i = 0; i < count; i++)
                    if (buffer[i] == '\n' && --line == 1) { start += i + 1; break; }
                if (line == 1) break;
                if (count < buffer.Length) return new("line");
                start += count;
                if (start >= 16 << 20) return new("large");
                count = await files.ReadRangeAsync(read.Path, start, buffer, ct);
            }
            if (start == entry.Length) return new("line");
            count = await files.ReadRangeAsync(read.Path, start, buffer, ct);
        }
        return Text(buffer.AsSpan(0, count), start, stamp) with { Bytes = entry.Length, Modified = entry.Modified };
    }

    internal static CopyPage Text(ReadOnlySpan<byte> bytes, long start, string stamp, bool diff = false)
    {
        var end = bytes.Length;
        if (end > Size)
        {
            var newline = bytes[..Size].LastIndexOf((byte)'\n');
            if (diff && newline < 0) return new("large");
            end = diff || newline >= Size / 2 ? newline + 1 : Size;
            while ((bytes[end] & 0xc0) == 0x80 && end > 0) end--;
        }
        if (bytes[..end].Contains((byte)0) || end == 0 && !bytes.IsEmpty) return new("binary");
        if (diff)
        {
            // Diff lines each carry a selection control. Bound their count as well as the bytes.
            var left = 400;
            for (int i = 0; i < end; i++)
                if (bytes[i] == '\n' && --left == 0) { end = i + 1; break; }
        }
        try { return new(Stamp: stamp, Text: Utf8.GetString(bytes[..end]), Next: end < bytes.Length ? start + end : null); }
        catch (DecoderFallbackException) { return new("binary"); }
    }
}
