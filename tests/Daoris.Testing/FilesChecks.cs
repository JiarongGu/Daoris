using System.Text;
using System.Threading.Channels;
using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The files contract, written once: each implementation's tests derive it, the stand-in's and each system's, so a
/// stand-in that drifts from the real thing fails where the real thing passes.</summary>
public abstract class FilesChecks
{
    /// <summary>The implementation under test and an empty folder of this test's own in it.</summary>
    protected abstract (IFiles Files, FilePath Root) Open();

    /// <summary>That the act is refused as a <see cref="FileFault"/> of the kind; for the system's tests too.</summary>
    public static async Task Refused(FileFaultKind kind, Func<ValueTask> act) =>
        Assert.Equal(kind, (await Assert.ThrowsAsync<FileFault>(async () => await act())).Kind);

    /// <summary>That the act is refused at once, before any await, as a <see cref="FileFault"/> of the kind.</summary>
    static void Refused(FileFaultKind kind, Action act) => Assert.Equal(kind, Assert.Throws<FileFault>(act).Kind);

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
    public async Task A_copied_file_has_the_bytes_of_the_first_and_never_takes_the_place_of_another()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("one"));
        await files.WriteWholeAsync(root / "b.txt", Bytes("two"));
        await files.CopyAsync(root / "a.txt", root / "c.txt");
        Assert.Equal(Bytes("one"), await files.ReadAsync(root / "c.txt"));
        await Refused(FileFaultKind.Taken, () => files.CopyAsync(root / "a.txt", root / "b.txt"));
        Assert.Equal(Bytes("two"), await files.ReadAsync(root / "b.txt"));
        await Refused(FileFaultKind.NotFound, () => files.CopyAsync(root / "none.txt", root / "d.txt"));
    }

    [Fact]
    public async Task Only_one_writer_can_hold_a_new_file_and_its_release_cannot_end_a_later_hold()
    {
        var (files, root) = Open();
        var path = root / "land.lock";
        var (first, _) = await files.TryHoldAsync(path, Says("first"));
        Assert.NotNull(first);
        var written = Encoding.UTF8.GetString((await files.ReadAsync(path))!);   // open to a reader while it is held
        Assert.Equal((null, written), await files.TryHoldAsync(path, Says("other")));
        Assert.Equal(Environment.ProcessId, HeldFile.Pid(written));
        Assert.Contains("\"branch\":\"first\"", written);
        first.Dispose();
        Assert.Null(await files.StatAsync(path));
        using var next = (await files.TryHoldAsync(path, Says("next"))).Hold;
        Assert.NotNull(next);
        first.Dispose();
        Assert.Contains("next", Encoding.UTF8.GetString((await files.ReadAsync(path))!));
    }

    static Dictionary<string, string> Says(string branch) => new() { ["branch"] = branch };

    [Theory]
    [InlineData("""{"pid":2147483647,"branch":"killed"}""")]   // no system gives a process this id
    [InlineData("")]                                            // its writer died before the first byte
    public async Task A_file_whose_holder_is_gone_is_no_hold(string left)
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "land.lock", Bytes(left));
        using var next = (await files.TryHoldAsync(root / "land.lock", Says("next"))).Hold;
        Assert.NotNull(next);
        Assert.Contains("next", Encoding.UTF8.GetString((await files.ReadAsync(root / "land.lock"))!));
    }

    [Fact]
    public async Task A_file_a_running_program_left_closed_is_still_its_hold_and_a_folder_is_none()
    {
        var (files, root) = Open();
        var written = Encoding.UTF8.GetString(HeldFile.By(Environment.ProcessId, Says("tool")));   // as a tool outside Daoris holds one: no handle kept
        await files.WriteWholeAsync(root / "land.lock", Bytes(written));
        Assert.Equal((null, written), await files.TryHoldAsync(root / "land.lock", Says("next")));
        Assert.Equal(Bytes(written), await files.ReadAsync(root / "land.lock"));
        await files.CreateFolderAsync(root / "folder");
        await Refused(FileFaultKind.Taken, async () => await files.TryHoldAsync(root / "folder", Says("next")));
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
    public async Task Two_names_that_differ_by_a_trailing_dot_are_two_files()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a", Bytes("plain"));
        await files.WriteWholeAsync(root / "a.", Bytes("dotted"));
        Assert.Equal(Bytes("plain"), await files.ReadAsync(root / "a"));
        Assert.Equal(["a", "a."], await Names(files, root));
    }

    [Fact]
    public async Task Writing_or_moving_over_a_folder_is_refused_naming_the_folder()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "f");
        await files.CreateFolderAsync(root / "g");
        await files.WriteWholeAsync(root / "a.txt", Bytes("a"));
        await Refused(FileFaultKind.Taken, () => files.WriteWholeAsync(root / "f", Bytes("x")));
        await Refused(FileFaultKind.Taken, () => files.MoveAsync(root / "a.txt", root / "f"));
        Assert.Equal(root / "f", (await Assert.ThrowsAsync<FileFault>(() => files.MoveAsync(root / "g", root / "f").AsTask())).Path);
        Assert.Equal(EntryKind.Folder, (await files.StatAsync(root / "f"))!.Value.Kind);
    }

    [Fact]
    public async Task A_folder_moved_into_itself_is_refused_and_stays_whole()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "f" / "sub");
        await Refused(FileFaultKind.Other, () => files.MoveAsync(root / "f", root / "f" / "sub" / "new"));
        Assert.Equal(["sub"], await Names(files, root / "f"));
    }

    [Fact]
    public async Task A_reader_holding_a_file_keeps_what_it_opened_and_does_not_block_a_move_over_it_or_a_whole_write()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("old"));
        await files.WriteWholeAsync(root / "b.txt", Bytes("new"));
        using var moved = files.OpenRead(root / "a.txt");
        await files.MoveAsync(root / "b.txt", root / "a.txt");
        using var movedText = new StreamReader(moved);
        Assert.Equal("old", await movedText.ReadToEndAsync());
        Assert.Equal(Bytes("new"), await files.ReadAsync(root / "a.txt"));
        using var written = files.OpenRead(root / "a.txt");
        await files.WriteWholeAsync(root / "a.txt", Bytes("newer"));
        using var writtenText = new StreamReader(written);
        Assert.Equal("new", await writtenText.ReadToEndAsync());
        Assert.Equal(Bytes("newer"), await files.ReadAsync(root / "a.txt"));
    }

    [Fact]
    public async Task A_whole_write_into_a_folder_that_does_not_exist_is_refused()
    {
        var (files, root) = Open();
        await Refused(FileFaultKind.NotFound, () => files.WriteWholeAsync(root / "no" / "a.txt", Bytes("x")));
        Assert.Null(await files.StatAsync(root / "no"));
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
        await Refused(FileFaultKind.NotFound, async () => await Names(files, root / "none"));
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
    public async Task Delete_ends_a_file_passes_over_what_is_absent_and_takes_a_folder_that_holds_anything_only_as_a_tree_its_cancel_thrown()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("a"));
        await files.CreateFolderAsync(root / "f");
        await files.WriteWholeAsync(root / "f" / "in.txt", Bytes("in"));
        await files.DeleteAsync(root / "a.txt");
        await files.DeleteAsync(root / "never");
        await Refused(FileFaultKind.Taken, () => files.DeleteAsync(root / "f"));
        Assert.Equal(["f"], await Names(files, root));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.DeleteAsync(root / "f", tree: true, new CancellationToken(true)).AsTask());
        Assert.Equal(["in.txt"], await Names(files, root / "f"));
        await files.DeleteAsync(root / "f", tree: true);
        Assert.Empty(await Names(files, root));
    }

    [Fact]
    public async Task A_read_stream_gives_the_content_an_absent_file_or_folder_is_told_apart_and_a_folder_is_no_file()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("content"));
        using (var text = new StreamReader(files.OpenRead(root / "a.txt"))) Assert.Equal("content", await text.ReadToEndAsync());
        Refused(FileFaultKind.NotFound, () => files.OpenRead(root / "none.txt"));
        Refused(FileFaultKind.NotFound, () => files.OpenRead(root / "none" / "a.txt"));
        await files.CreateFolderAsync(root / "f");
        await Refused(FileFaultKind.Taken, async () => await files.ReadAsync(root / "f"));   // a folder is no file
    }

    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);   // a watch that never tells fails here rather than holding the run

    /// <summary>Takes a watch's changes until one meets the condition, within one bound; every change taken, in order. A
    /// channel that completes first fails the check.</summary>
    protected static async Task<List<Change>> Until(ChannelReader<Change> changes, Func<Change, bool> enough)
    {
        var taken = new List<Change>();
        using var bound = new CancellationTokenSource(Bound);
        while (await changes.WaitToReadAsync(bound.Token))
            while (changes.TryRead(out var change))
            {
                taken.Add(change);
                if (enough(change)) return taken;
            }
        throw new Xunit.Sdk.XunitException($"the watch ended before what was waited for, after {taken.Count} changes");
    }

    [Fact]
    public async Task A_watch_tells_a_change_in_the_folder_or_below_by_its_path_and_never_a_whole_write_s_temp()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "sub");
        await using var watch = files.Watch(root, most: 1000);   // watched, then written: nothing falls between
        await files.WriteWholeAsync(root / "b.txt", Bytes("b"));
        await files.WriteWholeAsync(root / "sub" / "a.txt", Bytes("a"));
        var told = new HashSet<FilePath>();
        await Until(watch.Changes, change =>
        {
            if (change is Change.Touched touched) told.Add(touched.Path);
            return told.Contains(root / "b.txt") && told.Contains(root / "sub" / "a.txt");
        });
        Assert.DoesNotContain(told, path => TempNames.IsTemp(path.Name));
    }

    [Fact]
    public async Task A_folder_made_or_moved_in_is_a_rescan_of_it()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "outside" / "sub");
        await files.CreateFolderAsync(root / "watched");
        await using var watch = files.Watch(root / "watched", most: 1000);
        await files.CreateFolderAsync(root / "watched" / "made");
        await files.MoveAsync(root / "outside" / "sub", root / "watched" / "sub");
        var rescanned = new HashSet<FilePath>();
        await Until(watch.Changes, change =>
        {
            if (change is Change.Rescan rescan) rescanned.Add(rescan.Folder);
            return rescanned.Contains(root / "watched" / "made") && rescanned.Contains(root / "watched" / "sub");
        });
    }

    [Fact]
    public async Task A_watched_folder_deleted_ends_the_watch_not_found_and_is_not_held_and_disposing_a_watch_completes_its_channel()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "above" / "watched");
        await files.WriteWholeAsync(root / "above" / "watched" / "a.txt", Bytes("a"));
        await using var watch = files.Watch(root / "above" / "watched", most: 1000);
        await files.DeleteAsync(root / "above" / "watched", tree: true);
        var taken = await Until(watch.Changes, change => change is Change.Ended);
        Assert.Equal(FileFaultKind.NotFound, Assert.IsType<Change.Ended>(taken[^1]).Why.Kind);
        await watch.Changes.Completion.WaitAsync(Bound);
        Assert.Null(await files.StatAsync(root / "above" / "watched"));
        await files.MoveAsync(root / "above", root / "moved");   // nothing of the watch holds a folder above
        var other = files.Watch(root, most: 10);
        var waiting = other.Changes.WaitToReadAsync().AsTask();
        Assert.False(waiting.IsCompleted);   // nothing changed: it waits
        await other.DisposeAsync();
        Assert.False(await waiting.WaitAsync(Bound));   // a disposal completes the channel for a reader that waits
    }

    [Fact]
    public async Task A_watch_of_a_folder_that_is_not_there_a_file_or_a_bound_below_one_is_refused()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("a"));
        Refused(FileFaultKind.NotFound, () => files.Watch(root / "not-there", most: 10));
        Refused(FileFaultKind.Taken, () => files.Watch(root / "a.txt", most: 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => files.Watch(root, most: 0));
    }
}
