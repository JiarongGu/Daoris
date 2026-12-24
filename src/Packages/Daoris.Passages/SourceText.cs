using System.Text;

namespace Daoris.Passages;

/// <summary>A text whose parts are read where it is, however long it is. <paramref name="open"/> gives a stream that can seek. Each question opens the text once and
/// closes it, whatever number of parts it takes to answer.</summary>
public class SourceText(TextIndex index, Func<ValueTask<Stream>> open)
{
    // Of a long line that holds what was looked for: so much before it, and after it.
    const int Lead = 120, Trail = 240;

    public string Id => index.Id;
    public long Length => index.Length;
    public long Lines => index.Lines;
    public bool IsText => index.IsText;

    /// <summary>A text already in memory, as a record holds one.</summary>
    public static SourceText Of(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Stream Opened() => new MemoryStream(bytes, writable: false);
        // Memory answers at once, so nothing here waits.
        return new(TextIndex.ReadAsync(Opened(), bytes.Length).GetAwaiter().GetResult()!, () => new(Opened()));
    }

    async Task<T> AskAsync<T>(Func<Stream, Task<T>> question, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var text = await open().ConfigureAwait(false);
        await using var closing = text.ConfigureAwait(false);
        return await question(text).ConfigureAwait(false);
    }

    static ValueTask<int> ReadAsync(Stream text, long offset, Memory<byte> buffer, CancellationToken ct)
    {
        text.Position = offset;
        return text.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
    }

    /// <summary>Where a line begins, none where the text has no such line.</summary>
    public async Task<long?> StartOfAsync(long line, CancellationToken ct = default) =>
        line < 1 || line > Lines ? null : line == 1 ? 0 : await AskAsync(text => StartOfAsync(text, line, ct), ct).ConfigureAwait(false);

    async Task<long?> StartOfAsync(Stream text, long line, CancellationToken ct)
    {
        if (line < 1 || line > Lines) return null;
        if (line == 1) return 0;
        var (offset, skip) = index.Before(line);
        var buffer = new byte[TextIndex.Stretch];
        var count = await ReadAsync(text, offset, buffer, ct).ConfigureAwait(false);
        var at = 0;
        for (; skip > 0; skip--)
        {
            var end = buffer.AsSpan(at, count - at).IndexOf((byte)'\n');
            if (end < 0) return null;   // it is not what was indexed any more
            at += end + 1;
        }
        return offset + at;
    }

    /// <summary>A page of the text from an offset, none where that is not text or not between two characters.</summary>
    public async Task<TextPage?> PageAsync(long offset, int size, CancellationToken ct = default)
    {
        var buffer = new byte[size + 1];
        var count = await AskAsync(text => ReadAsync(text, offset, buffer, ct).AsTask(), ct).ConfigureAwait(false);
        return TextPage.Of(buffer.AsSpan(0, count), offset, size);
    }

    /// <summary>Whole lines from this one on, at most so many lines and bytes. None where the text has no such line. Of a line longer than that, its beginning.</summary>
    public Task<Passage?> LinesAsync(long line, int lines, int most, CancellationToken ct = default) => AskAsync(async text =>
        await StartOfAsync(text, line, ct).ConfigureAwait(false) is { } start ? await FromAsync(text, line, start, null, lines, most, ct).ConfigureAwait(false) : null, ct);

    /// <summary>The same from a place inside a line, as an earlier answer named it. None past the end.</summary>
    public async Task<Passage?> OnAsync(long at, int lines, int most, CancellationToken ct = default) =>
        at < 0 || at >= Length ? null : await AskAsync(text => OnAsync(text, at, lines, most, ct), ct).ConfigureAwait(false);

    async Task<Passage?> OnAsync(Stream text, long at, int lines, int most, CancellationToken ct)
    {
        var (offset, line) = index.At(at);
        var buffer = new byte[TextIndex.Stretch + 1];
        var count = await ReadAsync(text, offset, buffer, ct).ConfigureAwait(false);
        var place = (int)(at - offset);
        if (place >= count) return null;
        while (place > 0 && (buffer[place] & 0xC0) == 0x80) place--;
        var before = buffer.AsSpan(0, place);
        line += before.Count((byte)'\n') + 1;
        var begins = place == 0 ? offset == 0 : before[^1] == '\n';
        return await FromAsync(text, line, offset + place, begins ? null : offset + place, lines, most, ct).ConfigureAwait(false);
    }

    async Task<Passage?> FromAsync(Stream source, long line, long start, long? inside, int lines, int most, CancellationToken ct)
    {
        var buffer = new byte[most];
        var bytes = buffer.AsMemory(0, await ReadAsync(source, start, buffer, ct).ConfigureAwait(false)).Span;
        var (end, whole) = (0, 0);
        for (; whole < lines && bytes[end..].IndexOf((byte)'\n') is >= 0 and var next; whole++) end += next + 1;
        Onward? onward = null;
        // The last line may have no end, and a line may be longer than all there is room for.
        if (whole < lines && start + bytes.Length == Length) end = bytes.Length;
        else if (whole == 0)
        {
            end = TextIndex.Characters(bytes);
            onward = new(line, start + end);
        }
        else if (start + end < Length) onward = new(line + whole);
        return TextPage.Read(bytes[..end]) is { } text ? new(line, onward?.At is null && text.EndsWith('\n') ? text[..^1] : text, inside, onward) : null;
    }

    /// <summary>The lines that hold these words from a line on, at most so many lines and bytes. The letters A to Z match in either case. It reads on only
    /// until it has them, and never keeps more than a block of the text.</summary>
    public Task<Findings> FindAsync(string words, long line = 1, int lines = 40, int most = 12 << 10, CancellationToken ct = default)
    {
        if (words.Length == 0 || words.Contains('\n')) throw new ArgumentException("Look for words that stand in one line.", nameof(words));
        return AskAsync(text => FindAsync(text, words, line, lines, most, ct), ct);
    }

    async Task<Findings> FindAsync(Stream text, string words, long line, int lines, int most, CancellationToken ct)
    {
        var wanted = Encoding.UTF8.GetBytes(words);
        Lower(wanted, wanted);
        List<Found> found = [];
        if (await StartOfAsync(text, line, ct).ConfigureAwait(false) is not { } at) return new(found);
        var block = new byte[Math.Max(4 * TextIndex.Stretch, 2 * wanted.Length)];
        var folded = new byte[block.Length];
        while (true)
        {
            var count = await ReadAsync(text, at, block, ct).ConfigureAwait(false);
            Lower(block.AsSpan(0, count), folded);
            var from = 0;
            long? skipped = null;
            while (folded.AsSpan(from, count - from).IndexOf(wanted) is >= 0 and var hit)
            {
                line += block.AsSpan(from, hit).Count((byte)'\n');
                from += hit;
                var one = await AroundAsync(text, line, at + from, wanted.Length, at, block.AsMemory(0, count), ct).ConfigureAwait(false);
                most -= Encoding.UTF8.GetByteCount(one.Text) + 24;
                if (found.Count > 0 && most < 0) return new(found, line);
                found.Add(one);
                line++;
                if (found.Count == lines) return new(found, line <= Lines ? line : null);
                // One line is told once, so the search goes on with the next.
                var end = block.AsSpan(from, count - from).IndexOf((byte)'\n');
                if (end >= 0) { from += end + 1; continue; }
                if ((skipped = await StartOfAsync(text, line, ct).ConfigureAwait(false)) is null) return new(found);
                break;
            }
            if (skipped is { } next) { at = next; continue; }
            if (count < block.Length) return new(found);
            // The words can begin in this block and end in the next.
            var on = Math.Max(from, count - wanted.Length + 1);
            line += block.AsSpan(from, on - from).Count((byte)'\n');
            at += on;
        }
    }

    async Task<Found> AroundAsync(Stream source, long line, long hit, int length, long offset, ReadOnlyMemory<byte> block, CancellationToken ct)
    {
        var start = Math.Max(0, hit - Lead);
        var size = (int)(Math.Min(hit + length + Trail, Length) - start);
        ReadOnlyMemory<byte> near;
        if (start >= offset && start + size <= offset + block.Length) near = block.Slice((int)(start - offset), size);
        else
        {
            var buffer = new byte[size];
            near = buffer.AsMemory(0, await ReadAsync(source, start, buffer, ct).ConfigureAwait(false));
        }
        var place = (int)(hit - start);
        var (left, right) = (near.Span[..place].LastIndexOf((byte)'\n') + 1, near.Span[place..].IndexOf((byte)'\n'));
        var begins = left > 0 || start == 0;
        if (!begins) while (left < place && (near.Span[left] & 0xC0) == 0x80) left++;
        var ends = right >= 0 || start + near.Length >= Length;
        var end = right >= 0 ? place + right : ends ? near.Length : TextIndex.Characters(near.Span);
        var text = Encoding.UTF8.GetString(near.Span[left..end]).TrimEnd('\r');
        return begins && ends ? new(line, text) : new(line, $"{(begins ? "" : "…")}{text}{(ends ? "" : "…")}", start + left);
    }

    static void Lower(ReadOnlySpan<byte> bytes, Span<byte> into)
    {
        for (var i = 0; i < bytes.Length; i++) into[i] = bytes[i] is >= (byte)'A' and <= (byte)'Z' ? (byte)(bytes[i] | 0x20) : bytes[i];
    }
}
