using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The pending set every watch shares, fed by the test as a system would feed it.</summary>
public sealed class WatchingTests
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly FilePath Folder = FilePath.Parse("C:/watched");

    sealed class Held : IDisposable
    {
        public bool Released { get; private set; }
        public void Dispose() => Released = true;
    }

    static async Task<WatchBatch> Next(IAsyncEnumerator<WatchBatch> changes)
    {
        Assert.True(await changes.MoveNextAsync().AsTask().WaitAsync(Bound));
        return changes.Current;
    }

    [Fact]
    public async Task Paths_up_to_the_bound_wait_each_once_and_one_past_it_is_lost_until_the_reader_takes_it()
    {
        var watch = new Watching(most: 3, skip: null);
        var changes = watch.Changes().GetAsyncEnumerator();
        foreach (var name in new[] { "a", "b", "a", "c", "c" }) watch.Changed(Folder / name);   // three paths, two twice
        Assert.Equal(new WatchBatch(new HashSet<FilePath> { Folder / "a", Folder / "b", Folder / "c" }, false, false), await Next(changes), new BatchComparer());
        foreach (var name in new[] { "a", "b", "c", "d" }) watch.Changed(Folder / name);
        var lost = await Next(changes);
        Assert.True(lost.Lost);
        Assert.Empty(lost.Paths);
        watch.Changed(Folder / "e");   // taken: it starts again
        Assert.Equal([Folder / "e"], (await Next(changes)).Paths);
    }

    [Fact]
    public async Task A_temp_and_what_the_caller_skips_are_passed_over_before_they_count()
    {
        var watch = new Watching(most: 1, skip: path => path.Name == "skipped");
        var changes = watch.Changes().GetAsyncEnumerator();
        watch.Changed(Folder / TempNames.For("a.txt"));
        watch.Changed(Folder / "skipped");
        watch.Changed(Folder / "a.txt");
        var batch = await Next(changes);
        Assert.Equal([Folder / "a.txt"], batch.Paths);
        Assert.False(batch.Lost);
    }

    [Fact]
    public async Task Gone_is_the_last_batch_over_a_loss_and_comes_once_the_system_s_hold_was_let_go_of()
    {
        var held = new Held();
        var watch = new Watching(most: 1, skip: null);
        watch.Hold(held);
        var changes = watch.Changes().GetAsyncEnumerator();
        watch.Changed(Folder / "a");
        watch.Changed(Folder / "b");   // lost
        watch.Leave();
        var last = await Next(changes);
        Assert.True(held.Released);
        Assert.True(last.Gone);
        Assert.False(last.Lost);   // no folder to look at again
        Assert.False(await changes.MoveNextAsync().AsTask().WaitAsync(Bound));
    }

    [Fact]
    public async Task A_skip_that_throws_ends_the_watch_for_its_reader_with_its_fault()
    {
        var held = new Held();
        var watch = new Watching(most: 10, skip: _ => throw new InvalidOperationException("the caller's own fault"));
        watch.Hold(held);
        var changes = watch.Changes().GetAsyncEnumerator();
        watch.Changed(Folder / "a");   // the system's thread, which it must not end
        await Assert.ThrowsAsync<InvalidOperationException>(() => changes.MoveNextAsync().AsTask().WaitAsync(Bound));
        Assert.True(held.Released);
    }

    sealed class BatchComparer : IEqualityComparer<WatchBatch>
    {
        public bool Equals(WatchBatch? x, WatchBatch? y) => x is not null && y is not null && x.Paths.SetEquals(y.Paths) && x.Lost == y.Lost && x.Gone == y.Gone;
        public int GetHashCode(WatchBatch batch) => 0;
    }
}
