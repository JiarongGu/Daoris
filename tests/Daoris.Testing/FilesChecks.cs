using System.Text;
using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The files contract, written once: each implementation's tests derive it, the stand-in's and each system's, so a
/// stand-in that drifts from the real thing fails where the real thing passes.</summary>
public abstract class FilesChecks
{
    /// <summary>The implementation under test and an empty folder of this test's own in it.</summary>
    protected abstract (IFiles Files, FilePath Root) Open();

    static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    static async Task<string[]> Names(IFiles files, FilePath folder)
    {
        var names = new List<string>();
        await foreach (var entry in files.ListAsync(folder)) names.Add(entry.Path.Name);
        return [.. names.Order(StringComparer.Ordinal)];
    }

    [Fact]
    public async Task A_file_never_written_reads_as_absent_and_has_no_entry()
    {
        var (files, root) = Open();
        Assert.Null(await files.ReadAsync(root / "a.txt"));
        Assert.Null(await files.StatAsync(root / "a.txt"));
    }

    [Fact]
    public async Task A_whole_write_reads_back_and_the_next_replaces_it()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("one, the longer"));
        await files.WriteWholeAsync(root / "a.txt", Bytes("two"));
        Assert.Equal(Bytes("two"), await files.ReadAsync(root / "a.txt"));
    }

    [Fact]
    public async Task A_whole_write_clears_a_temp_a_dead_writer_left_of_that_file_and_nothing_else()
    {
        var (files, root) = Open();
        var stale = TempNames.For("a.txt");
        var anothers = TempNames.For("a.txt.backup");
        await files.WriteWholeAsync(root / stale, Bytes("half"));
        await files.WriteWholeAsync(root / anothers, Bytes("half"));
        await files.WriteWholeAsync(root / ".a.txt.old.tmp", Bytes("a file of someone's own"));
        var folder = TempNames.For("a.txt");
        await files.CreateFolderAsync(root / folder / "inside");   // a folder of someone's own, though named as a temp
        await files.WriteWholeAsync(root / "a.txt", Bytes("whole"));
        Assert.Equal(new[] { anothers, ".a.txt.old.tmp", folder, "a.txt" }.Order(StringComparer.Ordinal), await Names(files, root));
        Assert.Equal(["inside"], await Names(files, root / folder));
    }

    [Fact]
    public async Task A_cancelled_whole_write_changes_nothing()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("old"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.WriteWholeAsync(root / "a.txt", Bytes("new"), new CancellationToken(true)).AsTask());
        Assert.Equal(Bytes("old"), await files.ReadAsync(root / "a.txt"));
        Assert.Equal(["a.txt"], await Names(files, root));
    }

    [Fact]
    public async Task A_create_lands_only_where_nothing_is_and_leaves_what_is_there_as_it_is()
    {
        var (files, root) = Open();
        Assert.True(await files.CreateWholeAsync(root / "a.txt", Bytes("first")));
        await files.WriteWholeAsync(root / TempNames.For("a.txt"), Bytes("half"));   // a dead writer's
        Assert.False(await files.CreateWholeAsync(root / "a.txt", Bytes("second")));
        Assert.Equal(Bytes("first"), await files.ReadAsync(root / "a.txt"));
        Assert.Equal(["a.txt"], await Names(files, root));   // the dead writer's temp gone, and none of its own left
        await files.CreateFolderAsync(root / "f");
        await Assert.ThrowsAnyAsync<IOException>(() => files.CreateWholeAsync(root / "f", Bytes("x")).AsTask());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.CreateWholeAsync(root / "b.txt", Bytes("x"), new CancellationToken(true)).AsTask());
        Assert.Null(await files.StatAsync(root / "b.txt"));
    }

    [Fact]
    public async Task Of_creates_racing_to_one_place_exactly_one_lands()
    {
        var (files, root) = Open();
        using var together = new Barrier(6);
        var landed = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Factory.StartNew(() =>
        {
            together.SignalAndWait();
            return files.CreateWholeAsync(root / "a.txt", Bytes($"writer {i}")).AsTask().GetAwaiter().GetResult();
        }, TaskCreationOptions.LongRunning)));   // a thread each, so every writer is running before any lands
        var winner = Assert.Single(Enumerable.Range(0, 6), i => landed[i]);
        Assert.Equal(Bytes($"writer {winner}"), await files.ReadAsync(root / "a.txt"));
        Assert.Equal(["a.txt"], await Names(files, root));
    }

    [Fact]
    public async Task A_turn_held_is_waited_for_and_refused_once_held_past_the_patience()
    {
        var (files, root) = Open();
        var first = await files.HoldAsync(root / "turn");
        var second = files.HoldAsync(root / "turn").AsTask();
        Assert.False(second.IsCompleted);   // it waits while the first holds
        first.Dispose();
        using (await second) await Assert.ThrowsAnyAsync<IOException>(() => files.HoldAsync(root / "turn").AsTask());
        (await files.HoldAsync(root / "turn")).Dispose();   // let go, it is free again
    }

    [Fact]
    public async Task A_turn_is_refused_at_a_folder_or_in_one_missing_and_a_cancel_ends_it_before_and_while_it_waits()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "f");
        await Assert.ThrowsAnyAsync<IOException>(() => files.HoldAsync(root / "f").AsTask());
        await Assert.ThrowsAnyAsync<DirectoryNotFoundException>(() => files.HoldAsync(root / "no" / "turn").AsTask());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.HoldAsync(root / "turn", new CancellationToken(true)).AsTask());
        using var cancel = new CancellationTokenSource();
        using (await files.HoldAsync(root / "turn"))
        {
            var waiting = files.HoldAsync(root / "turn", cancel.Token).AsTask();
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        }
    }

    [Fact]
    public async Task Two_names_that_differ_by_a_trailing_dot_are_two_files()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a", Bytes("plain"));
        await files.WriteWholeAsync(root / "a.", Bytes("dotted"));
        Assert.Equal(Bytes("plain"), await files.ReadAsync(root / "a"));
        Assert.Equal(["a", "a."], await Names(files, root));
    }

    [Fact]
    public async Task Writing_or_moving_a_file_over_a_folder_is_refused()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "f");
        await files.WriteWholeAsync(root / "a.txt", Bytes("a"));
        await Assert.ThrowsAnyAsync<IOException>(() => files.WriteWholeAsync(root / "f", Bytes("x")).AsTask());
        await Assert.ThrowsAnyAsync<IOException>(() => files.MoveAsync(root / "a.txt", root / "f").AsTask());
        Assert.Equal(EntryKind.Folder, (await files.StatAsync(root / "f"))!.Value.Kind);
    }

    [Fact]
    public async Task A_folder_moved_into_itself_is_refused_and_stays_whole()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "f" / "sub");
        await Assert.ThrowsAnyAsync<IOException>(() => files.MoveAsync(root / "f", root / "f" / "sub" / "new").AsTask());
        Assert.Equal(["sub"], await Names(files, root / "f"));
    }

    [Fact]
    public async Task A_reader_holding_a_file_does_not_block_a_move_over_it()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("old"));
        await files.WriteWholeAsync(root / "b.txt", Bytes("new"));
        using var reader = files.OpenRead(root / "a.txt");
        await files.MoveAsync(root / "b.txt", root / "a.txt");
        using var text = new StreamReader(reader);
        Assert.Equal("old", await text.ReadToEndAsync());
        Assert.Equal(Bytes("new"), await files.ReadAsync(root / "a.txt"));
    }

    [Fact]
    public async Task A_whole_write_into_a_folder_that_does_not_exist_is_refused()
    {
        var (files, root) = Open();
        await Assert.ThrowsAnyAsync<DirectoryNotFoundException>(() => files.WriteWholeAsync(root / "no" / "a.txt", Bytes("x")).AsTask());
        Assert.Null(await files.StatAsync(root / "no"));
    }

    [Fact]
    public async Task A_reader_holding_a_file_keeps_what_it_opened_and_does_not_block_a_whole_write()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("old"));
        using var reader = files.OpenRead(root / "a.txt");
        await files.WriteWholeAsync(root / "a.txt", Bytes("new"));
        using var text = new StreamReader(reader);
        Assert.Equal("old", await text.ReadToEndAsync());
        Assert.Equal(Bytes("new"), await files.ReadAsync(root / "a.txt"));
    }

    [Fact]
    public async Task Stat_tells_a_file_with_its_length_from_a_folder()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("12345"));
        await files.CreateFolderAsync(root / "f");
        var file = await files.StatAsync(root / "a.txt");
        var folder = await files.StatAsync(root / "f");
        Assert.Equal((root / "a.txt", EntryKind.File, 5L), (file!.Value.Path, file.Value.Kind, file.Value.Length));
        Assert.Equal((root / "f", EntryKind.Folder), (folder!.Value.Path, folder.Value.Kind));
    }

    [Fact]
    public async Task A_listing_names_each_entry_of_the_folder_once_and_not_what_is_inside_its_folders()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("a"));
        await files.CreateFolderAsync(root / "f");
        await files.WriteWholeAsync(root / "f" / "inner.txt", Bytes("i"));
        Assert.Equal(["a.txt", "f"], await Names(files, root));
        await Assert.ThrowsAnyAsync<DirectoryNotFoundException>(() => Names(files, root / "none"));
    }

    [Fact]
    public async Task A_folder_is_made_with_its_parents_and_making_it_again_changes_nothing()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "x" / "y");
        await files.WriteWholeAsync(root / "x" / "y" / "a.txt", Bytes("a"));
        await files.CreateFolderAsync(root / "x" / "y");
        Assert.Equal(["a.txt"], await Names(files, root / "x" / "y"));
    }

    [Fact]
    public async Task A_move_replaces_a_file_and_carries_a_folder_with_what_it_holds()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("one"));
        await files.WriteWholeAsync(root / "b.txt", Bytes("two"));
        await files.MoveAsync(root / "a.txt", root / "b.txt");
        await files.CreateFolderAsync(root / "f");
        await files.WriteWholeAsync(root / "f" / "in.txt", Bytes("in"));
        await files.MoveAsync(root / "f", root / "g");
        Assert.Equal(["b.txt", "g"], await Names(files, root));
        Assert.Equal(Bytes("one"), await files.ReadAsync(root / "b.txt"));
        Assert.Equal(Bytes("in"), await files.ReadAsync(root / "g" / "in.txt"));
    }

    [Fact]
    public async Task Delete_ends_a_file_passes_over_what_is_absent_and_takes_a_folder_that_holds_anything_only_as_a_tree()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("a"));
        await files.CreateFolderAsync(root / "f");
        await files.WriteWholeAsync(root / "f" / "in.txt", Bytes("in"));
        await files.DeleteAsync(root / "a.txt");
        await files.DeleteAsync(root / "never");
        await Assert.ThrowsAnyAsync<IOException>(() => files.DeleteAsync(root / "f").AsTask());
        Assert.Equal(["f"], await Names(files, root));
        await files.DeleteAsync(root / "f", tree: true);
        Assert.Empty(await Names(files, root));
    }

    [Fact]
    public async Task A_read_stream_gives_the_content_and_an_absent_file_or_folder_is_told_apart()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("content"));
        using (var text = new StreamReader(files.OpenRead(root / "a.txt"))) Assert.Equal("content", await text.ReadToEndAsync());
        Assert.ThrowsAny<FileNotFoundException>(() => files.OpenRead(root / "none.txt"));
        Assert.ThrowsAny<DirectoryNotFoundException>(() => files.OpenRead(root / "none" / "a.txt"));
    }

    [Fact]
    public async Task Reading_a_folder_as_a_file_is_refused()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "f");
        await Assert.ThrowsAnyAsync<IOException>(() => files.ReadAsync(root / "f").AsTask());
    }

    [Fact]
    public async Task A_true_name_is_its_folders_true_name_and_its_own_and_an_absent_one_is_refused()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("a"));
        Assert.Equal(await files.TrueNameAsync(root) / "a.txt", await files.TrueNameAsync(root / "a.txt"));
        await Assert.ThrowsAnyAsync<FileNotFoundException>(() => files.TrueNameAsync(root / "none.txt").AsTask());
    }

    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);   // a watch that never tells fails here rather than holding the run

    /// <summary>Takes a watch's batches until one meets the condition, or the watch ends, all within one bound; every batch
    /// taken, in order.</summary>
    protected static async Task<List<WatchBatch>> Until(IAsyncEnumerator<WatchBatch> changes, Func<WatchBatch, bool> enough)
    {
        var taken = new List<WatchBatch>();
        using var bound = new CancellationTokenSource(Bound);
        while (await changes.MoveNextAsync().AsTask().WaitAsync(bound.Token))
        {
            taken.Add(changes.Current);
            if (enough(changes.Current)) break;
        }
        return taken;
    }

    [Fact]
    public async Task A_watch_tells_a_change_in_the_folder_or_its_folders_by_its_path_and_never_a_whole_write_s_temp()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "sub");
        await using var watch = files.Watch(root, most: 1000);
        var changes = watch.Changes().GetAsyncEnumerator();   // watched, then written: nothing falls between
        await files.WriteWholeAsync(root / "b.txt", Bytes("b"));
        await files.WriteWholeAsync(root / "sub" / "a.txt", Bytes("a"));
        var told = new HashSet<FilePath>();
        await Until(changes, batch =>
        {
            told.UnionWith(batch.Paths);
            return told.Contains(root / "b.txt") && told.Contains(root / "sub" / "a.txt");
        });
        Assert.Contains(root / "sub" / "a.txt", told);
        Assert.DoesNotContain(told, path => TempNames.IsTemp(path.Name));
    }

    [Fact]
    public async Task A_watch_tells_what_passes_its_bound_untaken_as_lost_with_no_path()
    {
        var (files, root) = Open();
        await using var watch = files.Watch(root, most: 3);
        var changes = watch.Changes().GetAsyncEnumerator();
        for (var i = 0; i < 40; i++) await files.WriteWholeAsync(root / $"f{i}.txt", Bytes("x"));   // none taken meanwhile
        var taken = await Until(changes, batch => batch.Lost);
        Assert.True(taken[^1].Lost);
        Assert.Empty(taken[^1].Paths);   // look at everything
        Assert.All(taken, batch => Assert.InRange(batch.Paths.Count, 0, 3));
    }

    [Fact]
    public async Task A_watch_tells_nothing_its_caller_skips()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "skipped");
        await using var watch = files.Watch(root, most: 1000, skip: path => path.IsUnder(root / "skipped"));
        var changes = watch.Changes().GetAsyncEnumerator();
        await files.WriteWholeAsync(root / "skipped" / "x.txt", Bytes("x"));
        await files.WriteWholeAsync(root / "kept.txt", Bytes("k"));
        var taken = await Until(changes, batch => batch.Paths.Contains(root / "kept.txt"));
        Assert.Contains(root / "kept.txt", taken[^1].Paths);
        Assert.DoesNotContain(taken.SelectMany(batch => batch.Paths), path => path.IsUnder(root / "skipped"));
    }

    [Fact]
    public async Task A_folder_moved_into_a_watch_is_told_as_its_own_path_alone_for_all_it_holds()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "outside" / "sub" / "deeper");
        await files.WriteWholeAsync(root / "outside" / "sub" / "x.txt", Bytes("x"));
        await files.CreateFolderAsync(root / "watched");
        await using var watch = files.Watch(root / "watched", most: 1000);
        var changes = watch.Changes().GetAsyncEnumerator();
        await files.MoveAsync(root / "outside" / "sub", root / "watched" / "sub");
        var taken = await Until(changes, batch => batch.Paths.Contains(root / "watched" / "sub"));
        Assert.DoesNotContain(taken.SelectMany(batch => batch.Paths), path => path.IsUnder(root / "watched" / "sub") && path != root / "watched" / "sub");
    }

    [Theory]
    [InlineData("deleted")]
    [InlineData("moved")]
    public async Task A_watch_whose_folder_is_deleted_or_moved_ends_as_gone_and_lets_go_of_it(string how)
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "above" / "top" / "watched");
        await files.WriteWholeAsync(root / "above" / "top" / "watched" / "a.txt", Bytes("a"));
        await using var watch = files.Watch(root / "above" / "top" / "watched", most: 1000);
        var changes = watch.Changes().GetAsyncEnumerator();
        if (how == "deleted") await files.DeleteAsync(root / "above" / "top" / "watched", tree: true);
        else await files.MoveAsync(root / "above" / "top" / "watched", root / "above" / "top" / "elsewhere");
        var taken = await Until(changes, batch => batch.Gone);
        Assert.True(taken[^1].Gone);
        Assert.False(await changes.MoveNextAsync().AsTask().WaitAsync(Bound));   // the last it tells
        await files.MoveAsync(root / "above", root / "moved-above");   // let go of: nothing of the watch holds a folder above
    }

    [Fact]
    public async Task A_watch_tells_its_reader_outside_the_files_own_hold_so_a_skip_may_use_the_files()
    {
        var (files, root) = Open();
        var answered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var watch = files.Watch(root, most: 1000, skip: path =>
        {
            if (path.Name == "a.txt") answered.TrySetResult(Task.Run(() => files.StatAsync(root).AsTask()).Wait(Bound));   // another thread's call
            return false;
        });
        await files.WriteWholeAsync(root / "a.txt", Bytes("a"));
        Assert.True(await answered.Task.WaitAsync(Bound));
    }

    /// <summary>Against a watch told it is gone under the files' own hold while its disposal holds the watch and wants the
    /// files: the two would wait on each other for ever.</summary>
    [Fact]
    public async Task A_watch_disposed_while_its_folder_is_deleted_ends_and_the_delete_returns()
    {
        var (files, root) = Open();
        for (var round = 0; round < 50; round++)
        {
            var folder = root / $"w{round}";
            await files.CreateFolderAsync(folder);
            var watch = files.Watch(folder, most: 10);
            using var together = new Barrier(2);   // the two at once, each on a thread of its own
            var deleting = Task.Run(() => { together.SignalAndWait(); files.DeleteAsync(folder, tree: true).AsTask().GetAwaiter().GetResult(); });
            var disposing = Task.Run(() => { together.SignalAndWait(); watch.DisposeAsync().AsTask().GetAwaiter().GetResult(); });
            await Task.WhenAll(deleting, disposing).WaitAsync(Bound);
        }
    }

    [Fact]
    public async Task Disposing_a_watch_ends_a_pull_that_waits()
    {
        var (files, root) = Open();
        var watch = files.Watch(root, most: 10);
        var changes = watch.Changes().GetAsyncEnumerator();
        var waiting = changes.MoveNextAsync().AsTask();
        Assert.False(waiting.IsCompleted);   // nothing changed: it waits
        await watch.DisposeAsync();
        Assert.False(await waiting.WaitAsync(Bound));
    }

    [Fact]
    public async Task A_watch_has_one_reader_a_folder_that_is_there_and_a_bound_of_one_or_more()
    {
        var (files, root) = Open();
        Assert.Throws<ArgumentOutOfRangeException>(() => files.Watch(root, most: 0));
        Assert.Throws<DirectoryNotFoundException>(() => files.Watch(root / "not-there", most: 10));
        await using var watch = files.Watch(root, most: 10);
        var changes = watch.Changes();
        _ = changes.GetAsyncEnumerator();
        Assert.Throws<InvalidOperationException>(() => changes.GetAsyncEnumerator());   // the same sequence read twice
        Assert.Throws<InvalidOperationException>(() => watch.Changes().GetAsyncEnumerator());
    }
}
