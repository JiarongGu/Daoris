using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Copies;

/// <summary>Immutable objects under a read lease on the main checkout's .git directory.
/// The process door cannot supply snapshots to a reader that must never start a program.</summary>
public sealed class CommitTree(ILease git, CancellationToken ct)
{
    static readonly UTF8Encoding Utf8 = new(false, true);
    int width;
    readonly Dictionary<string, byte[]> indexes = [];

    public async Task<string> TipAsync(string line)
    {
        var name = $"refs/heads/{line}";
        string? id = null;
        if (await git.ReadAsync(name, ct) is { } loose) id = Utf8.GetString(loose).TrimEnd();
        else if (await git.ReadAsync("packed-refs", ct) is { } packed)
            id = Utf8.GetString(packed).Split('\n').Select(r => r.TrimEnd().Split(' '))
                .FirstOrDefault(parts => parts is [_, var key] && key == name)?[0];
        if (id is null) throw new InvalidDataException($"No branch {line}.");
        if (id.Length is not (40 or 64) || !id.All(char.IsAsciiHexDigit)) throw new InvalidDataException($"Invalid branch {line}.");
        width = id.Length / 2;
        return id;
    }

    public async Task<Dictionary<string, string>> FilesAsync(string commit)
    {
        var bytes = await ObjectAsync(commit);
        if (!bytes.AsSpan().StartsWith("tree "u8)) throw new InvalidDataException("The line does not name a commit.");
        var files = new Dictionary<string, string>();
        var trees = new Stack<(string Prefix, string Id)>();
        trees.Push(("", Utf8.GetString(bytes, 5, 2 * width)));
        while (trees.TryPop(out var tree))
        {
            var entries = await ObjectAsync(tree.Id);
            for (var at = 0; at < entries.Length;)
            {
                var end = Array.IndexOf(entries, (byte)0, at);
                var parts = Utf8.GetString(entries, at, end - at).Split(' ', 2);
                var path = tree.Prefix + parts[1];
                var id = Convert.ToHexStringLower(entries.AsSpan(end + 1, width));
                at = end + 1 + width;
                if (parts[0] == "40000") trees.Push((path + "/", id));
                else if (parts[0] != "160000") files.Add(path, id);
            }
        }
        return files;
    }

    public async Task<string> TextAsync(string blob) => Utf8.GetString(await ObjectAsync(blob)).TrimStart('\uFEFF');

    async Task<byte[]> ObjectAsync(string id, int depth = 0)
    {
        ct.ThrowIfCancellationRequested();
        if (id.Length != 2 * width || !id.All(char.IsAsciiHexDigit)) throw new InvalidDataException("Invalid object id.");
        if (await git.ReadAsync($"objects/{id[..2]}/{id[2..]}", ct) is { } loose)
        {
            using var stream = new MemoryStream(loose);
            var bytes = await Inflate(stream);
            var end = Array.IndexOf(bytes, (byte)0);
            if (end < 0) throw new InvalidDataException("Missing Git object header.");
            return bytes[(end + 1)..];
        }

        if (indexes.Count == 0 && await git.StatAsync("objects/pack") is { Folder: true })
            foreach (var (path, _) in await git.ListAsync("objects/pack"))
                if (path.EndsWith(".idx", StringComparison.Ordinal) && await git.ReadAsync(path, ct) is { } index)
                    indexes.Add(path[..^3] + "pack", index);
        foreach (var (path, index) in indexes)
        {
            if (Offset(index, Convert.FromHexString(id)) is not { } offset) continue;
            await using var pack = await git.OpenReadAsync(path);
            return await Packed(pack, offset, depth);
        }
        throw new InvalidDataException($"Missing Git object {id}.");
    }

    // A v2 index puts sorted ids after the 256 fanout counts, then CRCs and offsets.
    static long? Offset(byte[] index, byte[] id)
    {
        int Word(int at) => BinaryPrimitives.ReadInt32BigEndian(index.AsSpan(at));
        if (Word(0) != unchecked((int)0xff744f63) || Word(4) != 2) throw new InvalidDataException("Unsupported Git pack index.");
        const int start = 8 + 256 * 4;
        int Count(int last) => last < 0 ? 0 : Word(8 + last * 4);
        int lo = Count(id[0] - 1), hi = Count(id[0]), count = Count(255);
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            var order = index.AsSpan(start + mid * id.Length, id.Length).SequenceCompareTo(id);
            if (order > 0) hi = mid;
            else if (order < 0) lo = mid + 1;
            else
            {
                var offsets = start + count * (id.Length + 4);
                var value = Word(offsets + mid * 4);
                return value >= 0 ? value : BinaryPrimitives.ReadInt64BigEndian(index.AsSpan(offsets + count * 4 + (value & int.MaxValue) * 8));
            }
        }
        return null;
    }

    async Task<byte[]> Inflate(Stream source)
    {
        using var zlib = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        using var buffer = new MemoryStream();
        await zlib.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    async Task<byte[]> Packed(Stream pack, long offset, int depth)
    {
        ct.ThrowIfCancellationRequested();
        if (depth > 128) throw new InvalidDataException("Git delta chain too deep.");
        pack.Position = offset;
        int Next() => pack.ReadByte() is var b and >= 0 ? b : throw new EndOfStreamException();
        var header = Next();
        var type = (header >> 4) & 7;
        while ((header & 128) != 0) header = Next();
        if (type is >= 1 and <= 4) return await Inflate(pack);
        if (type == 7)
        {
            var id = new byte[width];
            await pack.ReadExactlyAsync(id, ct);
            var delta = await Inflate(pack);
            return Apply(await ObjectAsync(Convert.ToHexStringLower(id), depth + 1), delta);
        }
        if (type != 6) throw new InvalidDataException("Unknown packed Git object.");
        var part = Next();
        long distance = part & 127;
        while ((part & 128) != 0) distance = checked((distance + 1) * 128 + ((part = Next()) & 127));
        var patch = await Inflate(pack);
        return Apply(await Packed(pack, offset - distance, depth + 1), patch);
    }

    // Two variable-length sizes, followed by literal inserts and copies from the base.
    static byte[] Apply(byte[] source, byte[] patch)
    {
        int at = 0, written = 0;
        int Size()
        {
            var size = 0;
            for (int shift = 0; ; shift += 7)
            {
                var b = patch[at++];
                size |= (b & 127) << shift;
                if (b < 128) return size;
            }
        }
        if (Size() != source.Length) throw new InvalidDataException("Wrong Git delta base.");
        var result = new byte[Size()];
        while (at < patch.Length)
        {
            var op = patch[at++];
            if (op == 0) throw new InvalidDataException("Invalid Git delta.");
            int Field(int bit) => (op & bit) == 0 ? 0 : patch[at++];
            var copy = op >= 128;
            var start = copy ? Field(1) | Field(2) << 8 | Field(4) << 16 | Field(8) << 24 : at;
            var length = copy ? Field(16) | Field(32) << 8 | Field(64) << 16 : op;
            if (length == 0) length = 65536;
            (copy ? source : patch).AsSpan(start, length).CopyTo(result.AsSpan(written));
            written += length;
            if (!copy) at += length;
        }
        if (written != result.Length) throw new InvalidDataException("Incomplete Git delta.");
        return result;
    }
}
