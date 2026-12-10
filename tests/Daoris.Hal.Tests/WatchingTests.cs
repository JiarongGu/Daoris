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

    /// <summary>A hold whose release takes as long as the test lets it.</summary>
    sealed class Slow : IDisposable
    {
        readonly ManualResetEventSlim letGo = new();
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Released { get; private set; }

        public void Go() => letGo.Set();

        public void Dispose()
        {
            Entered.TrySetResult();
            letGo.Wait();
            Released = true;
        }
    }

    [Fact]
    public async Task A_reader_pulling_while_the_hold_is_let_go_of_reads_gone_only_after_it_went()
    {
        var held = new Slow();
        var watch = new Watching(most: 10, skip: null);
        watch.Hold(held);
        var changes = watch.Changes().GetAsyncEnumerator();
        var leaving = Task.Run(watch.Leave);
        await held.Entered.Task.WaitAsync(Bound);
        var pulled = changes.MoveNextAsync().AsTask();   // as the hold goes
        await Task.Yield();
        Assert.False(pulled.IsCompleted);
        held.Go();
        Assert.True(await pulled.WaitAsync(Bound));
        Assert.True(changes.Current.Gone);
        Assert.True(held.Released);
        await leaving.WaitAsync(Bound);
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

    sealed class Refusing : IDisposable
    {
        public void Dispose() => throw new IOException("the system would not let go");
    }

    [Fact]
    public async Task A_hold_the_system_will_not_let_go_ends_the_watch_with_that_fault_for_its_reader()
    {
        var watch = new Watching(most: 3, skip: null);
        watch.Hold(new Refusing());
        watch.Leave();
        var changes = watch.Changes().GetAsyncEnumerator();
        await Assert.ThrowsAsync<IOException>(() => changes.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task A_watch_failing_keeps_its_own_fault_though_the_system_will_not_let_go()
    {
        var watch = new Watching(most: 3, skip: null);
        watch.Hold(new Refusing());
        watch.Fail(new InvalidOperationException("the watch's own fault"));
        var changes = watch.Changes().GetAsyncEnumerator();
        await Assert.ThrowsAsync<InvalidOperationException>(() => changes.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)));
    }
}
