using System.Security.Cryptography;
using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Copies;

public sealed record BrowseRequest(string Folder, string? Lease, string? Identity, string? Destination, CopyRead Read);
public sealed record CopyRead(string Path, long Offset = 0, string? Stamp = null, string Mode = "file", int? Line = null);
public sealed record CopyItem(string Path, bool Folder, long? Bytes = null, bool Untracked = false);
public sealed record CopyPage(string? Issue = null, string? Stamp = null, long? Next = null, string? Text = null,
    IReadOnlyList<CopyItem>? Items = null, string? Image = null, long? Bytes = null, DateTimeOffset? Modified = null,
    string? Base = null, string? Candidate = null, string? Destination = null, string? Head = null, string? Reason = null);

/// <summary>One bounded read on a Hal lease. Recheck the directory and file after the read.
/// The continuation belongs to this folder, file version and checkout.</summary>
public static class CopyFiles
{
    internal const int Size = 64 << 10;
    static readonly UTF8Encoding Utf8 = new(false, true);
    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static bool Relative(string path) => path == "" || !path.AsSpan().ContainsAny('\\', ':', '\0') &&
        path.Split('/').All(p => p is not ("" or "." or "..") && !p.Equals(".git", StringComparison.OrdinalIgnoreCase));

    public static async Task<CopyPage> ReadAsync(ILease files, CopyRead read, CancellationToken ct, string checkout = "")
    {
        if (!Relative(read.Path) || read.Offset < 0) return new("invalid");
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
            var key = $"{checkout}/{root.Identity}/{path}/{entry.Identity}/{entry.Length}/{entry.Modified.UtcTicks}";
            CopyPage page;
            if (entry.Folder)
            {
                var entries = await files.ListAsync(path, 32769);
                if (entries.Count > 32768) return new("large");
                var items = entries.Where(e => !e.Entry.Link && Relative(e.Path))
                    .Select(e => new CopyItem(e.Path, e.Entry.Folder, e.Entry.Length))
                    .OrderByDescending(e => e.Folder).ThenBy(e => e.Path, StringComparer.Ordinal).ToArray();
                page = List(items, read, key);
            }
            else page = await FileAsync(files, read, key, entry, ct);
            if (await files.StatAsync(path) != entry || (await files.StatAsync(""))?.Identity != root.Identity)
                return new("changed");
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

    static async Task<CopyPage> FileAsync(ILease files, CopyRead read, string key, FileEntry entry, CancellationToken ct)
    {
        var mime = read.Mode != "preview" ? null : Path.GetExtension(read.Path).ToLowerInvariant() switch
        {
            ".png" => "png", ".jpg" or ".jpeg" => "jpeg", ".webp" => "webp", ".gif" => "gif",
            _ => null,
        };
        if (mime is not null && entry.Length > 2 << 20) return new("large");
        var buffer = new byte[mime is null ? Size + 1 : (int)entry.Length];
        var count = await files.ReadRangeAsync(read.Path, 0, buffer, ct);
        var stamp = Hash(key + Convert.ToHexString(SHA256.HashData(buffer.AsSpan(0, count))));
        if (read.Stamp is not null && stamp != read.Stamp || read.Offset > entry.Length) return new("changed");
        if (mime is not null)
            return new(Stamp: stamp, Image: $"data:image/{mime};base64,{Convert.ToBase64String(buffer, 0, count)}",
                Bytes: entry.Length, Modified: entry.Modified);

        long start = 0;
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
        }
        else start = read.Offset;
        if (start != 0) count = await files.ReadRangeAsync(read.Path, start, buffer, ct);
        return Text(buffer.AsSpan(0, count), start, stamp) with { Bytes = entry.Length, Modified = entry.Modified };
    }

    internal static CopyPage Text(ReadOnlySpan<byte> bytes, long start, string stamp, bool diff = false)
    {
        var end = bytes.Length;
        if (end > Size)
        {
            var newline = bytes[..Size].LastIndexOf((byte)'\n');
            end = newline >= Size / 2 ? newline + 1 : Size;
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
