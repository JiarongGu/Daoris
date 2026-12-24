using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Passages.Tests;

/// <summary>Files another system keeps, as a distribution of Linux or a machine on the network does: opening one costs more than a part of it, and its times
/// are that system's.</summary>
public sealed class SourceFilesTests
{
    sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.UtcTicks;
        // Whoever waits here has waited at once.
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period)
        {
            Now += due;
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    /// <summary>One text at every path. <paramref name="now"/> is the clock of the system that keeps it, where that is known here.</summary>
    sealed class Share(string text, DateTimeOffset changed, TimeProvider? now = null) : ILease
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        public int Opened { get; private set; }
        public Task Open { get; set; } = Task.CompletedTask;
        public string Name => "~1";

        /// <summary>Other words of one length, within the tick of the write before and with every other time put back.</summary>
        public void Edit(string words) => bytes = Encoding.UTF8.GetBytes(words);

        public ValueTask<FileEntry?> StatAsync(string path) => new(new FileEntry(false, bytes.Length, changed, Identity: path, Changed: changed, Now: now?.GetUtcNow()));

        public async ValueTask<Stream> OpenReadAsync(string path)
        {
            Opened++;
            await Open;
            return new MemoryStream(bytes, writable: false);
        }

        public ValueTask<byte[]?> ReadAsync(string path, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask<IReadOnlyList<(string Path, FileEntry Entry)>> ListAsync(string path = "", int most = int.MaxValue) => throw new NotSupportedException();
        public ValueTask WriteWholeAsync(string path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask<(IDisposable? Hold, string? Holder)> TryHoldAsync(string path, IReadOnlyDictionary<string, string> says) => throw new NotSupportedException();
        public ValueTask CreateFolderAsync(string path = "") => throw new NotSupportedException();
        public void Dispose() { }
    }

    static async Task<SourceFile> Open(SourceFiles sources, Share share, string path = "build.log") => (await sources.OpenAsync(share, path, (await share.StatAsync(path))!))!;

    /// <summary>A question whose answer is shown, and how often the file was opened for it.</summary>
    static async Task<int> Ask(SourceFiles sources, Share share, string path = "build.log")
    {
        var opened = share.Opened;
        var file = await Open(sources, share, path);
        Assert.NotNull(await file.LinesAsync(1, 1, 100));
        Assert.True(await file.HoldsAsync());
        return share.Opened - opened;
    }

    [Fact]
    public async Task A_long_file_is_opened_once_to_be_read_whole_and_once_for_each_question()
    {
        var clock = new Clock();
        var share = new Share(string.Concat(Enumerable.Range(1, 40_000).Select(n => $"{n,8} {(n == 39_000 ? "the needle" : new string('x', 40))}\n")), clock.Now.AddDays(-1), clock);
        var file = await Open(new(clock), share);
        Assert.Equal(1, share.Opened);
        Assert.Equal(39_000, Assert.Single((await file.FindAsync("needle")).Lines).Line);
        Assert.Equal(2, share.Opened);
        Assert.Equal("   39000 the needle", (await file.LinesAsync(39_000, 1, 4096))!.Text);
        Assert.Equal(3, share.Opened);
        Assert.True(await file.HoldsAsync());
        Assert.Equal(3, share.Opened);
    }

    [Fact]
    public async Task Hundreds_of_files_asked_in_turn_are_each_read_whole_once()
    {
        var clock = new Clock();
        var (share, sources) = (new Share("one\ntwo\n", clock.Now.AddDays(-1), clock), new SourceFiles(clock));
        var paths = Enumerable.Range(1, 480).Select(n => $"part-{n}.cs").ToArray();
        foreach (var path in paths) Assert.Equal(2, await Ask(sources, share, path));   // the whole, and the part
        foreach (var path in paths) Assert.Equal(1, await Ask(sources, share, path));
    }

    [Fact]
    public async Task What_was_asked_for_longest_ago_makes_room_and_the_rest_stays()
    {
        var clock = new Clock();
        var (share, sources) = (new Share("one\ntwo\n", clock.Now.AddDays(-1), clock), new SourceFiles(clock, most: 2560));   // two small files
        foreach (var path in new[] { "a", "b", "a", "c" }) await Ask(sources, share, path);
        Assert.Equal(1, await Ask(sources, share, "a"));
        Assert.Equal(2, await Ask(sources, share, "b"));
    }

    [Fact]
    public async Task Whoever_asks_while_a_file_is_read_whole_has_the_same_reading()
    {
        var clock = new Clock();
        var opening = new TaskCompletionSource();
        var share = new Share("one", clock.Now.AddDays(-1), clock) { Open = opening.Task };
        var sources = new SourceFiles(clock);
        var both = new[] { Open(sources, share), Open(sources, share) };
        opening.SetResult();
        Assert.Equal(2, (await Task.WhenAll(both)).Count(file => file.Id == GitBlob.Id("one"u8)));
        Assert.Equal(1, share.Opened);
    }

    // Where the clock that gave the change time says that its tick is over, one reading is enough however new the file is.
    [Theory]
    [InlineData(150, 2)]
    [InlineData(5, 3)]
    public async Task A_file_written_just_now_is_read_whole_again_only_while_the_tick_of_its_own_clock_may_last(int ago, int openings)
    {
        var clock = new Clock();
        var share = new Share("one", clock.Now.AddMilliseconds(-ago - 0.5), clock);
        Assert.Equal(openings, await Ask(new(clock), share));
    }

    // A second write in the tick would not show. For a long text the rest of the tick is shorter than two more readings.
    [Fact]
    public async Task A_long_file_another_system_keeps_is_read_whole_once_after_the_tick()
    {
        var clock = new Clock();
        var (share, begun) = (new Share(new string('x', 8_000_000), clock.Now.AddDays(-1).AddMilliseconds(3)), clock.Now);
        var sources = new SourceFiles(clock);
        Assert.Equal(2, await Ask(sources, share));
        Assert.True(clock.Now > begun);
        begun = clock.Now;
        Assert.Equal(1, await Ask(sources, share));
        Assert.Equal(begun, clock.Now);
    }

    // The clock there is behind, by seconds or as a distribution's is after the computer slept, so what was written just now looks as if it had been still for as
    // long. One volume keeps fractions of a second, one whole ones.
    [Theory]
    [InlineData(5003, 150)]
    [InlineData(3_600_003, 150)]
    [InlineData(5000, 2000)]
    public async Task Another_write_in_the_tick_of_the_one_that_was_read_is_noticed_where_the_file_has_another_systems_clock(int behind, int tick)
    {
        var clock = new Clock();
        var share = new Share("one", clock.Now.AddMilliseconds(-behind));
        var sources = new SourceFiles(clock);
        var before = await Open(sources, share);
        clock.Now += TimeSpan.FromMilliseconds(tick / 2 - 30);
        share.Edit("two");
        Assert.False(await before.HoldsAsync());
        var after = await Open(sources, share);
        Assert.Equal("two", (await after.LinesAsync(1, 1, 100))!.Text);

        // Once the tick is over, the reading that says so is the last of the whole.
        clock.Now += TimeSpan.FromMilliseconds(tick);
        Assert.True(await after.HoldsAsync());
        var opened = share.Opened;
        var again = await Open(sources, share);
        Assert.Equal((GitBlob.Id("two"u8), true), (again.Id, await again.HoldsAsync()));
        Assert.Equal(opened, share.Opened);
    }
}
