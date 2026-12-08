using System.IO.Pipelines;
using System.Text;
using Xunit;

namespace Daoris.Kernel.Tests;

// The line reader over an in-memory pipe (moved from HeldProcessesTests, where a process wrote the bytes): what a writer flushes arrives as it
// flushed it, and no process runs.
public class LineReaderTests
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    static async Task Write(Pipe pipe, byte[] bytes) => await pipe.Writer.WriteAsync(bytes);

    static async Task<List<string>> All(LineReader reader)
    {
        using var cts = new CancellationTokenSource(Guard);
        var all = new List<string>();
        await foreach (var line in reader.WithCancellation(cts.Token)) all.Add(line);
        return all;
    }

    [Fact]
    public async Task A_character_split_across_reads_then_a_full_read_decodes_whole_and_a_sequence_left_dangling_at_the_end_is_a_replacement_character()
    {
        var pipe = new Pipe();
        using var cts = new CancellationTokenSource(Guard);
        await using var lines = new LineReader(pipe.Reader).GetAsyncEnumerator(cts.Token);
        await Write(pipe, [0xF0, 0x9F, 0x98]);   // 3 of the 4 bytes of one character
        var first = lines.MoveNextAsync();   // reads them, and waits for the rest
        await Write(pipe, [0x80, .. Encoding.ASCII.GetBytes(new string('a', 4095) + "\nsecond\n"), 0xF0, 0x9F]);
        pipe.Writer.Complete();
        Assert.True(await first);
        Assert.Equal("\U0001F600" + new string('a', 4095), lines.Current);
        Assert.True(await lines.MoveNextAsync());
        Assert.Equal("second", lines.Current);
        Assert.True(await lines.MoveNextAsync());
        Assert.Equal("�", lines.Current);
        Assert.False(await lines.MoveNextAsync());
    }

    [Fact]
    public async Task A_line_past_the_bound_is_cut_with_its_rest_up_to_the_next_newline_and_the_next_line_is_read_whole()
    {
        var pipe = new Pipe();
        var reader = new LineReader(pipe.Reader, 100);
        await Write(pipe, Encoding.ASCII.GetBytes(new string('x', 300) + "\nok\n"));   // its newline already come
        await Assert.ThrowsAsync<InvalidDataException>(() => All(reader));
        using var cts = new CancellationTokenSource(Guard);
        await using (var lines = reader.GetAsyncEnumerator(cts.Token))
        {
            Assert.True(await lines.MoveNextAsync());
            Assert.Equal("ok", lines.Current);   // the read goes on after the cut line, never from the middle of it
            var cut = lines.MoveNextAsync();
            await Write(pipe, Encoding.ASCII.GetBytes(new string('y', 300)));   // a writer that never ends its line: cut before its newline comes
            await Assert.ThrowsAsync<InvalidDataException>(async () => await cut);
        }
        await Write(pipe, Encoding.ASCII.GetBytes("still the long line\nnext\n"));
        pipe.Writer.Complete();
        Assert.Equal(["next"], await All(reader));
    }

    // The bound counts the characters a line decodes to, however its bytes were split: a character whose bytes straddle two of the pipe's segments (here the
    // 4096-byte boundary, one write of 4095 + 3 bytes) is one character, and so is one split across two reads.
    [Theory]
    [InlineData(4095, "€", 4096, false)]
    [InlineData(4095, "€€", 4096, true)]
    [InlineData(0, "€", 1, false)]
    [InlineData(0, "€€", 1, true)]
    public async Task The_bound_counts_characters_however_the_bytes_of_one_were_split(int ascii, string tail, int max, bool cut)
    {
        var pipe = new Pipe();
        using var cts = new CancellationTokenSource(Guard);
        await using var lines = new LineReader(pipe.Reader, max).GetAsyncEnumerator(cts.Token);
        var bytes = Encoding.UTF8.GetBytes(new string('a', ascii) + tail);
        if (ascii == 0)
        {
            await Write(pipe, bytes[..1]);   // the first byte of the first character, read alone
            var waiting = lines.MoveNextAsync();
            await Write(pipe, [.. bytes[1..], (byte)'\n']);
            if (cut) await Assert.ThrowsAsync<InvalidDataException>(async () => await waiting);
            else { Assert.True(await waiting); Assert.Equal(tail, lines.Current); }
            return;
        }
        await Write(pipe, bytes);   // no newline yet: the line is judged on what has come
        var next = lines.MoveNextAsync();
        if (cut) { await Assert.ThrowsAsync<InvalidDataException>(async () => await next); return; }
        Assert.False(next.IsCompleted);   // within the bound, it waits for its end
        await Write(pipe, "\n"u8.ToArray());
        Assert.True(await next);
        Assert.Equal(ascii + tail.Length, lines.Current.Length);
    }

    [Fact]
    public async Task A_consumer_that_stops_after_one_line_leaves_the_rest_to_the_next_read_and_a_line_end_split_across_two_reads_is_one_end()
    {
        var pipe = new Pipe();
        var reader = new LineReader(pipe.Reader);
        await Write(pipe, Encoding.ASCII.GetBytes("a\nb\nc\r"));
        using var cts = new CancellationTokenSource(Guard);
        await foreach (var line in reader.WithCancellation(cts.Token))
        {
            Assert.Equal("a", line);
            break;
        }
        await Write(pipe, Encoding.ASCII.GetBytes("\nd\n"));
        pipe.Writer.Complete();
        Assert.Equal(["b", "c", "d"], await All(reader));   // nothing read and not handed out is lost, and the `\r\n` is one end
    }

    [Fact]
    public async Task A_byte_order_mark_at_the_start_of_a_stream_is_not_part_of_its_first_line()
    {
        var pipe = new Pipe();
        await Write(pipe, [0xEF, 0xBB, 0xBF, .. Encoding.ASCII.GetBytes("first\nsecond\n")]);
        pipe.Writer.Complete();
        var lines = await All(new LineReader(pipe.Reader));
        Assert.Equal([5, 6], lines.Select(l => l.Length));   // a mark left in would make the first six, and no JSON line starting with it parses
        Assert.Equal(["first", "second"], lines);
    }

    [Fact]
    public async Task A_line_is_read_the_moment_it_is_complete_and_a_long_line_written_in_pieces_is_read_whole()
    {
        var pipe = new Pipe();
        using var cts = new CancellationTokenSource(Guard);
        await using var lines = new LineReader(pipe.Reader).GetAsyncEnumerator(cts.Token);
        await Write(pipe, Encoding.ASCII.GetBytes(new string('x', 1023) + "\n"));   // and the writer waits on the reader
        Assert.True(await lines.MoveNextAsync());
        Assert.Equal(new string('x', 1023), lines.Current);
        var next = lines.MoveNextAsync();
        for (var at = 0; at < 1300; at += 256) await Write(pipe, Encoding.ASCII.GetBytes(new string('y', Math.Min(256, 1300 - at))));
        await Write(pipe, Encoding.ASCII.GetBytes("\nsecond\n"));
        Assert.True(await next);
        Assert.Equal(new string('y', 1300), lines.Current);
        Assert.True(await lines.MoveNextAsync());
        Assert.Equal("second", lines.Current);
    }
}
