using System.Text;

namespace Daoris.Passages.Tests;

public sealed class PassageTests
{
    // A host reads its own way and says what it was asked for.
    sealed class Disk(string text)
    {
        readonly byte[] bytes = Encoding.UTF8.GetBytes(text);
        public long Taken { get; private set; }

        public async Task<SourceText> Open() => new((await TextIndex.ReadAsync(new Counted(this), bytes.Length))!, () => new(new Counted(this)));

        sealed class Counted(Disk disk) : MemoryStream(disk.bytes, writable: false)
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
            {
                var count = await base.ReadAsync(buffer, ct);
                disk.Taken += count;
                return count;
            }
        }
    }

    // Characters of one to four bytes, over several blocks, so ends fall inside some of them.
    static string Line(int n) => $"第{n}行 枝🌳 {new string('é', n % 40)}";
    static readonly string Long = string.Concat(Enumerable.Range(1, 20_000).Select(n => Line(n) + "\n"));

    [Fact]
    public async Task Any_line_of_a_long_text_costs_the_part_it_is_in()
    {
        var disk = new Disk(Long);
        var text = await disk.Open();
        Assert.Equal((20_000, true, GitBlob.Id(Encoding.UTF8.GetBytes(Long))), (text.Lines, text.IsText, text.Id));
        Assert.Equal(text.Length, disk.Taken);
        foreach (var n in new[] { 1, 2, 1_999, 7_777, 13_131, 19_999, 20_000 })
        {
            var before = disk.Taken;
            var passage = await text.LinesAsync(n, 2, 4096);
            Assert.Equal(n == 20_000 ? $"{n}\t{Line(n)}" : $"{n}\t{Line(n)}\n{n + 1}\t{Line(n + 1)}", passage!.Numbered().Split("\n[more")[0]);
            Assert.True(disk.Taken - before <= (64 << 10) + 4096);
        }
        Assert.Null(await text.LinesAsync(20_001, 1, 4096));
        Assert.Null(await text.LinesAsync(0, 1, 4096));
    }

    [Fact]
    public async Task Reading_on_from_each_answer_gives_the_whole_text_back_and_never_half_a_character()
    {
        var one = string.Concat(Enumerable.Repeat("枝🌳é", 5_000));
        var text = SourceText.Of($"head\r\n{one}\nlast");
        var (read, passage) = ("", await text.LinesAsync(1, 100, 1000));
        while (true)
        {
            read += passage!.Text;
            if (passage.Next is not { } next) break;
            if (next.At is null) read += "\n";
            passage = next.At is { } at ? await text.OnAsync(at, 100, 1000) : await text.LinesAsync(next.Line, 100, 1000);
            Assert.Equal(next.At, passage!.At);
            Assert.Equal(next.Line, passage.Line);
        }
        Assert.Equal($"head\r\n{one}\nlast", read);
        Assert.Equal(3, passage.Last);
        // The number of a line is told without what the text itself has at its end.
        Assert.Equal("1\thead\n[more: read on from line 2]", (await text.LinesAsync(1, 1, 1000))!.Numbered());
    }

    [Fact]
    public async Task What_is_looked_for_is_found_across_blocks_and_inside_a_line_of_any_length()
    {
        // The words lie over the end of the first block, and a second time in the same line.
        var block = 256 << 10;
        var one = new string('a', block - 3) + "Needle " + new string('b', 1000) + "needle" + new string('c', block);
        var disk = new Disk($"{one}\nno\na NEEDLE here\n针 needle");
        var text = await disk.Open();
        var found = await text.FindAsync("needle");
        Assert.Null(found.Next);
        Assert.Equal([1, 3, 4], found.Lines.Select(f => f.Line));
        Assert.Equal(["a NEEDLE here", "针 needle"], found.Lines.Skip(1).Select(f => f.Text));
        var first = found.Lines[0];
        Assert.Contains("aaaNeedle b", first.Text);
        Assert.True(first.Text.Length < 400);
        // The place it names is where its words are read on from.
        var there = await text.OnAsync(first.At!.Value, 1, 500);
        Assert.StartsWith(first.Text.Trim('…'), there!.Text);
        Assert.Equal(1, there.Line);

        var two = await text.FindAsync("needle", lines: 2);
        Assert.Equal(4, two.Next);
        Assert.Equal(4, Assert.Single((await text.FindAsync("needle", two.Next!.Value)).Lines).Line);
        Assert.Empty((await text.FindAsync("nadel")).Lines);
    }

    [Theory]
    [InlineData("", 0, true)]
    [InlineData("one", 1, true)]
    [InlineData("one\n", 1, true)]
    [InlineData("one\n\n", 2, true)]
    [InlineData("a\0b\n", 1, false)]
    public void A_line_is_counted_where_it_has_words_or_an_end(string given, long lines, bool words)
    {
        var text = SourceText.Of(given);
        Assert.Equal((words, given.Length), (text.IsText, text.Length));
        if (words) Assert.Equal(lines, text.Lines);
    }

    // The names `git hash-object` gives these bytes, in either format.
    [Theory]
    [InlineData("hello\n", 40, "ce013625030ba8dba906f756967f9e9ca394464a")]
    [InlineData("", 40, "e69de29bb2d1d6434b8b29ae775ad8c2e48c5391")]
    [InlineData("", 64, "473a0f4c3be8a93681a267e3b1e9a7dcda1185436fe141f7749120a303721813")]
    public void A_content_has_the_name_Git_gives_it_and_no_Git_is_asked(string text, int digits, string name) =>
        Assert.Equal(name, GitBlob.Id(Encoding.UTF8.GetBytes(text), digits));
}
