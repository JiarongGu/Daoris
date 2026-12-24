using System.Text.Unicode;

namespace Daoris.Passages;

/// <summary>What one reading of a whole file tells about it: the name of its content, whether it is text, how many lines it has and about where each is.
/// With it a line, a page or a passage is found without reading what comes before.</summary>
public sealed class TextIndex
{
    // The number of lines that ended before each stretch is kept, so finding a line reads one stretch.
    internal const int Stretch = 64 << 10;
    const int Block = 4 * Stretch;

    readonly long[] ended;

    TextIndex(string id, long length, bool isText, long lines, long[] ended) => (Id, Length, IsText, Lines, this.ended) = (id, length, isText, lines, ended);

    /// <summary>Git's name for the content (<see cref="GitBlob"/>).</summary>
    public string Id { get; }
    public long Length { get; }
    /// <summary>UTF-8 with no zero byte.</summary>
    public bool IsText { get; }
    /// <summary>A line's end begins no other line where nothing follows it.</summary>
    public long Lines { get; }

    /// <summary>What the lines of each stretch take in memory.</summary>
    internal long Size => ended.LongLength * sizeof(long);

    /// <summary>Reads the text from where the stream is to its end. None where it does not have the length it was said to have: it is being written.</summary>
    public static async Task<TextIndex?> ReadAsync(Stream source, long length, int digits = 40, CancellationToken ct = default)
    {
        using var hash = GitBlob.Begin(length, digits);
        var buffer = new byte[Block + 3];
        var ended = new List<long>();
        long offset = 0, lines = 0;
        var (carried, text, last) = (0, true, (byte)'\n');
        for (int count; ; offset += count)
        {
            count = await source.ReadAtLeastAsync(buffer.AsMemory(carried, Block), Block, throwOnEndOfStream: false, ct).ConfigureAwait(false);
            var fresh = buffer.AsSpan(carried, count);
            hash.AppendData(fresh);
            if (count > 0) last = fresh[^1];
            if (text)
            {
                for (var at = 0; at < count; at += Stretch)
                {
                    ended.Add(lines);
                    lines += fresh.Slice(at, Math.Min(Stretch, count - at)).Count((byte)'\n');
                }
                // The block's last character can go on in the next one.
                var held = buffer.AsSpan(0, carried + count);
                var whole = count < Block ? held.Length : Characters(held);
                text = !fresh.Contains((byte)0) && Utf8.IsValid(held[..whole]);
                held[whole..].CopyTo(buffer);
                carried = held.Length - whole;
            }
            if (count < Block) { offset += count; break; }
        }
        return offset != length ? null : new(GitBlob.End(hash), length, text, text && last != '\n' ? lines + 1 : lines, text ? [.. ended] : []);
    }

    /// <summary>The length of these bytes without a last character that is not all here.</summary>
    internal static int Characters(ReadOnlySpan<byte> bytes)
    {
        for (var back = 1; back <= Math.Min(3, bytes.Length); back++)
        {
            var one = bytes[^back];
            if ((one & 0xC0) == 0x80) continue;
            return (one >= 0xF0 ? 4 : one >= 0xE0 ? 3 : one >= 0xC0 ? 2 : 1) > back ? bytes.Length - back : bytes.Length;
        }
        return bytes.Length;
    }

    /// <summary>The stretch the line begins in, and how many lines end there before it does.</summary>
    internal (long Offset, int Skip) Before(long line)
    {
        var (low, high) = (0, ended.Length - 1);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (ended[middle] < line - 1) low = middle;
            else high = middle - 1;
        }
        return ((long)low * Stretch, (int)(line - 1 - ended[low]));
    }

    /// <summary>The start of the stretch an offset is in, and how many lines ended before that.</summary>
    internal (long Offset, long Ended) At(long offset) => (offset / Stretch * Stretch, ended[offset / Stretch]);
}
