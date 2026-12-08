using System.IO.Pipelines;
using System.Text;

namespace Daoris.Kernel;

/// <summary>A pipe read as text lines, each ended as a reader's line is (`\n`, `\r` or `\r\n`) and handed over the moment its end comes. What the pipe holds is
/// taken whole at each read and decoded by one UTF-8 decoder for the pipe's life, so a character is one character however its bytes were split, and a
/// sequence the pipe ends in the middle of is read as the replacement character. A line past the bound ends the read with an InvalidDataException as soon as
/// it is past it, its end come or not (so a writer that never ends its line cannot fill the reader's memory); the rest of it, up to its newline, is dropped. A
/// byte-order mark first in the pipe is skipped. One reader a pipe, and one enumeration at a time: the reader keeps what it read and has not handed out, a cut
/// line and a `\r`, so a later enumeration goes on where the last stopped.</summary>
public sealed class LineReader(PipeReader reader, int max = int.MaxValue) : IAsyncEnumerable<string>
{
    readonly Decoder decoder = new UTF8Encoding(false).GetDecoder();
    readonly StringBuilder line = new();
    char[] chars = [];
    int at, length;
    bool first = true, afterReturn, skipping, ended;

    public async IAsyncEnumerator<string> GetAsyncEnumerator(CancellationToken ct = default)
    {
        while (true)
        {
            while (at < length)
            {
                var c = chars[at++];
                if (afterReturn && c == '\n') { afterReturn = false; continue; }
                afterReturn = c == '\r';
                if (c is '\r' or '\n')
                {
                    var done = skipping ? null : line.ToString();
                    (skipping, line.Length) = (false, 0);
                    if (done is not null) yield return done;
                }
                else if (skipping) continue;
                else if (line.Length == max)
                {
                    (skipping, line.Length) = (true, 0);
                    throw new InvalidDataException($"a line ran past {max} characters");
                }
                else line.Append(c);
            }
            if (ended) break;
            var read = await reader.ReadAsync(ct);
            ended = read.IsCompleted;
            Decode(read.Buffer);
            reader.AdvanceTo(read.Buffer.End);
            if (first && length > 0)
            {
                first = false;
                if (chars[0] == '﻿') at = 1;   // the mark some programs write first, as a StreamReader skips it
            }
        }
        if (line.Length > 0 && !skipping)
        {
            var rest = line.ToString();
            line.Clear();
            yield return rest;
        }
    }

    // What was read, decoded after what the decoder held back from the read before; flushed once the pipe has ended.
    void Decode(System.Buffers.ReadOnlySequence<byte> bytes)
    {
        var most = (int)bytes.Length + 4;   // a byte decodes to at most one character, and the bytes held back to one more
        if (chars.Length < most) chars = new char[most];
        (at, length) = (0, 0);
        foreach (var piece in bytes) length += decoder.GetChars(piece.Span, chars.AsSpan(length), flush: false);
        if (ended) length += decoder.GetChars([], chars.AsSpan(length), flush: true);
    }
}

/// <summary>Text lines written to a pipe.</summary>
public static class PipeText
{
    /// <summary>One line: UTF-8 with no byte-order mark and the platform's newline, awaited until the pipe takes it (never a thread held while it waits); an
    /// IOException where the other side no longer reads.</summary>
    public static async Task WriteLineAsync(this PipeWriter writer, string line, CancellationToken ct = default)
    {
        if ((await writer.WriteAsync(Encoding.UTF8.GetBytes(line + Environment.NewLine), ct)).IsCompleted)
            throw new IOException("the other side of the pipe no longer reads");
    }
}
