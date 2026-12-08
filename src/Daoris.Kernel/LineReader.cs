using System.Buffers;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using System.Text;

namespace Daoris.Kernel;

/// <summary>A pipe read as text lines, each ended as a reader's line is (`\n`, `\r` or `\r\n`), decoded from UTF-8 whole and handed over the moment its end
/// comes. A line past the bound ends the read with an InvalidDataException as soon as it is past it, its end come or not, so a writer that never ends its line
/// cannot fill the reader's memory; a later read of the same reader goes on after that line's next newline, the rest of it dropped (the pipe's own reader holds
/// no line: its bytes wait in the pipe until their end comes). A byte-order mark first in the pipe is skipped; a sequence the pipe ends in the middle of is read
/// as the replacement character. One reader a pipe: it keeps where a cut line or a `\r` left off.</summary>
public sealed class LineReader(PipeReader reader, int max = int.MaxValue)
{
    static readonly byte[] Mark = [0xEF, 0xBB, 0xBF];

    bool first = true, afterReturn, skipping;

    public async IAsyncEnumerable<string> Lines([EnumeratorCancellation] CancellationToken ct = default)
    {
        while (true)
        {
            var read = await reader.ReadAsync(ct);
            var (lines, consumed, examined, cut, done) = Take(read.Buffer, read.IsCompleted);
            reader.AdvanceTo(consumed, examined);
            foreach (var line in lines) yield return line;
            if (cut) throw new InvalidDataException($"a line ran past {max} characters");
            if (done) yield break;
        }
    }

    // The lines whole in what the pipe holds, and how far it is taken: to a cut line's end (its rest read again at once), else to the last line's end, all of it
    // looked at. Done once the pipe has ended and nothing is left.
    (List<string> Lines, SequencePosition Consumed, SequencePosition Examined, bool Cut, bool Done) Take(ReadOnlySequence<byte> buffer, bool completed)
    {
        var lines = new List<string>();
        var at = new SequenceReader<byte>(buffer);
        if (first)
        {
            if (buffer.Length < Mark.Length && !completed && Mark.AsSpan(0, (int)buffer.Length).SequenceEqual(buffer.ToArray())) return (lines, buffer.Start, buffer.End, false, false);   // a mark not yet whole
            first = false;
            at.IsNext(Mark, advancePast: true);
        }
        while (true)
        {
            if (afterReturn && at.Remaining > 0)
            {
                afterReturn = false;
                at.IsNext((byte)'\n', advancePast: true);
            }
            if (at.TryReadToAny(out ReadOnlySequence<byte> line, "\r\n"u8, advancePastDelimiter: false))
            {
                at.TryRead(out var end);
                afterReturn = end == (byte)'\r';
                if (skipping) { skipping = false; continue; }
                var text = Encoding.UTF8.GetString(line);
                if (text.Length > max) return (lines, at.Position, at.Position, true, false);
                lines.Add(text);
                continue;
            }
            var rest = at.UnreadSequence;
            if (skipping) return (lines, buffer.End, buffer.End, false, completed);   // the rest of a cut line, dropped as it comes
            if (rest.Length > max && Chars(rest) > max)
            {
                skipping = true;
                return (lines, buffer.End, buffer.End, true, false);
            }
            if (!completed) return (lines, at.Position, buffer.End, false, false);
            if (rest.Length > 0) lines.Add(Encoding.UTF8.GetString(rest));
            return (lines, buffer.End, buffer.End, false, true);
        }
    }

    // The characters the bytes decode to so far: a sequence not yet whole is not one yet.
    static long Chars(ReadOnlySequence<byte> bytes)
    {
        var decoder = Encoding.UTF8.GetDecoder();
        long count = 0;
        foreach (var piece in bytes) count += decoder.GetCharCount(piece.Span, flush: false);
        return count;
    }
}

/// <summary>Text lines written to a pipe.</summary>
public static class PipeText
{
    /// <summary>One line: UTF-8 with no byte-order mark and the platform's newline, flushed before this returns; an IOException where the other side no longer
    /// reads.</summary>
    public static void WriteLine(this PipeWriter writer, string line)
    {
        writer.Write(Encoding.UTF8.GetBytes(line + Environment.NewLine));
        if (writer.FlushAsync().AsTask().GetAwaiter().GetResult().IsCompleted) throw new IOException("the other side of the pipe no longer reads");
    }
}
