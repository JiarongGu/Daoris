using System.ComponentModel;
using System.Runtime.InteropServices;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's files, held to the files contract on a scratch folder of each test's own.</summary>
public sealed class SystemFilesTests : FilesChecks, IDisposable
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);   // a hang fails here rather than holding the run
    static readonly IPaths Paths = new WindowsPaths();
    readonly Scratch scratch = new();

    protected override (IFiles Files, FilePath Root) Open() => (new SystemFiles(), Paths.FromSystem(scratch.Path));

    public void Dispose() => scratch.Dispose();

    /// <summary>Another program holding the file as a scanner or an indexer does: reading, not sharing its deletion.</summary>
    FileStream Held(string name) => new(Path.Combine(scratch.Path, name), FileMode.Open, FileAccess.Read, FileShare.Read);

    /// <summary>A program image mapped from the file, as a loader or a scanner maps it.</summary>
    sealed class Image : IDisposable
    {
        IntPtr module;

        public Image(string path) => Assert.NotEqual(IntPtr.Zero, module = LoadLibraryExW(path, IntPtr.Zero, 0x20 | 0x2));

        public void Dispose()
        {
            if (module != IntPtr.Zero && FreeLibrary(module)) module = IntPtr.Zero;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibraryExW(string name, IntPtr file, uint flags);

        [DllImport("kernel32.dll")]
        static extern bool FreeLibrary(IntPtr module);
    }

    // The system goes on with the old folder by its handle and tells nothing of the new one, so that both are worth a look is told by the watch.
    [Fact]
    public async Task A_watched_folder_moved_away_and_another_put_in_its_place_are_each_a_rescan_of_it()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "watched");
        await files.CreateFolderAsync(root / "other");
        await using var watch = files.Watch(root / "watched", most: 10);
        foreach (var (from, to) in new[] { ("watched", "old"), ("other", "watched") })
        {
            await files.MoveAsync(root / from, root / to);
            Assert.Equal(new Change.Rescan(root / "watched"), await watch.Changes.ReadAsync().AsTask().WaitAsync(Bound));
        }
    }

    /// <summary>A fact the run reports skipped where the system's temp folder is on the test output's own volume.</summary>
    sealed class TwoVolumesFactAttribute : FactAttribute
    {
        public TwoVolumesFactAttribute()
        {
            if (string.Equals(Path.GetPathRoot(Path.GetTempPath()), Path.GetPathRoot(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase))
                Skip = "the system's temp folder is on the test output's volume: nothing to cross";
        }
    }

    /// <summary>A clock whose waits end at once, each told first to the test, which may let go of a hold or cancel then.</summary>
    sealed class AtOnce(Action<TimeSpan> waiting) : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            waiting(dueTime);
            callback(state);
            return new Spent();
        }

        sealed class Spent : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;
            public void Dispose() { }
            public ValueTask DisposeAsync() => default;
        }
    }

    [Fact]
    public async Task A_left_hold_is_taken_over_once_a_scanner_lets_it_go_and_where_its_process_id_is_another_programs_now()
    {
        var path = Paths.FromSystem(scratch.Path) / "land.lock";
        var says = new Dictionary<string, string> { ["branch"] = "next" };
        var left = HeldFile.By(int.MaxValue, says);
        await new SystemFiles().WriteWholeAsync(path, left);
        using (var scanner = Held("land.lock"))
        {
            var waits = 0;
            var files = new SystemFiles(new AtOnce(_ =>
            {
                if (++waits == 2) scanner.Dispose();
            }));
            using var next = (await files.TryHoldAsync(path, says)).Hold;
            Assert.NotNull(next);
            Assert.InRange(waits, 2, int.MaxValue);
        }

        await new SystemFiles().WriteWholeAsync(path, HeldFile.By(Environment.ProcessId, says));
        File.SetLastWriteTimeUtc(scratch.Sub("land.lock"), DateTime.UtcNow.AddDays(-30));   // written before this process began: another had the id
        using var reused = (await new SystemFiles().TryHoldAsync(path, says)).Hold;
        Assert.NotNull(reused);
    }

    [Fact]
    public async Task A_whole_write_waits_out_another_program_holding_the_file_as_read_or_as_an_image_and_lands()
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.dll", await File.ReadAllBytesAsync(typeof(SystemFiles).Assembly.Location));
        foreach (var image in new[] { true, false })   // refused meanwhile as access denied (what the flake showed), or as a sharing violation; the image first, while the file is still an image
        {
            using IDisposable hold = image ? new Image(Path.Combine(scratch.Path, "a.dll")) : Held("a.dll");
            var waits = 0;
            var files = new SystemFiles(new AtOnce(_ =>
            {
                if (++waits == 2) hold.Dispose();   // let go while the writer waits
            }));
            var content = new byte[] { image ? (byte)3 : (byte)2 };
            await files.WriteWholeAsync(root / "a.dll", content);
            Assert.Equal(content, await files.ReadAsync(root / "a.dll"));
            Assert.True(waits >= 2);   // a scanner of this machine may hold it a moment longer
        }
    }

    [Fact]
    public async Task A_whole_write_held_off_past_its_patience_is_refused_and_leaves_the_file_as_it_was_and_no_temp()
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        using var holder = Held("a.bin");
        var (waited, waits) = (TimeSpan.Zero, 0);
        var files = new SystemFiles(new AtOnce(wait =>
        {
            if (++waits > 20) throw new InvalidOperationException("the write waits without end");
            waited += wait;
        }));
        await FilesChecks.Refused(FileFaultKind.Busy, () => files.WriteWholeAsync(root / "a.bin", new byte[] { 2 }));   // held so: a sharing violation
        Assert.InRange(waited, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(2));   // about a second, then it tells
        holder.Dispose();
        Assert.Equal(new byte[] { 1 }, await files.ReadAsync(root / "a.bin"));
        Assert.Equal(["a.bin"], Directory.EnumerateFiles(scratch.Path).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("image", false)]   // refused meanwhile as access denied
    [InlineData("reading", true)]
    [InlineData("sharing", true)]   // one of Daoris's own readers: it never holds the tree back
    public async Task A_delete_waits_out_another_program_holding_a_file_and_goes(string how, bool tree)
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().CreateFolderAsync(root / "tree");
        await new SystemFiles().WriteWholeAsync(root / "tree" / "a.bin", await File.ReadAllBytesAsync(typeof(SystemFiles).Assembly.Location));
        var held = Path.Combine(scratch.Path, "tree", "a.bin");
        using IDisposable hold = how == "image" ? new Image(held) : Held(Path.Combine("tree", "a.bin"));   // a fresh worktree a scanner is reading
        var waits = 0;
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (++waits == 2) hold.Dispose();
        }));
        await files.DeleteAsync(tree ? root / "tree" : root / "tree" / "a.bin", tree);
        Assert.False(File.Exists(Path.Combine(scratch.Path, "tree", "a.bin")));
        Assert.Equal(!tree, Directory.Exists(Path.Combine(scratch.Path, "tree")));
        Assert.True(waits >= 2);
    }

    [Fact]
    public async Task A_tree_delete_held_off_past_its_patience_tells_the_hold_not_the_folder_left()
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().CreateFolderAsync(root / "tree");
        await new SystemFiles().CreateFolderAsync(root / "tree" / "deep");
        await new SystemFiles().WriteWholeAsync(root / "tree" / "deep" / "a.bin", new byte[] { 1 });
        using var holder = Held(Path.Combine("tree", "deep", "a.bin"));
        var waits = 0;
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (++waits > 20) throw new InvalidOperationException("the delete waits without end");
        }));
        await FilesChecks.Refused(FileFaultKind.Busy, () => files.DeleteAsync(root / "tree", tree: true));   // the hold, not "not empty"
    }

    [Fact]
    public async Task A_read_only_file_is_refused_a_delete_at_once_though_another_program_holds_it()
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        File.SetAttributes(scratch.Sub("a.bin"), FileAttributes.ReadOnly);
        try
        {
            using var holder = Held("a.bin");
            var files = new SystemFiles(new AtOnce(_ => throw new InvalidOperationException("a read-only file was waited on")));
            await FilesChecks.Refused(FileFaultKind.Busy, () => files.DeleteAsync(root / "a.bin"));   // the hold told at once, not waited on
        }
        finally
        {
            File.SetAttributes(scratch.Sub("a.bin"), FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_tree_delete_takes_a_junction_in_it_as_a_link_and_leaves_what_it_points_to_as_it_was()
    {
        var outside = Outside(out var kept);
        try
        {
            Directory.CreateDirectory(scratch.Sub("tree"));
            await Mklink("/J", Path.Combine(scratch.Sub("tree"), "link"), outside);
            await new SystemFiles().DeleteAsync(Paths.FromSystem(scratch.Path) / "tree", tree: true);
            Assert.False(Directory.Exists(scratch.Sub("tree")));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));   // nothing outside the tree is touched
        }
        finally
        {
            File.SetAttributes(kept, FileAttributes.Normal);
        }
    }

    /// <summary>A link made as the system's own tool makes it: a junction (`/J`) or a hard link (`/H`).</summary>
    static async Task Mklink(string kind, string link, string target)
    {
        using var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", kind, link, target]) { UseShellExecute = false, RedirectStandardOutput = true })!;
        try { await mklink.WaitForExitAsync().WaitAsync(Bound); }
        finally
        {
            if (!mklink.HasExited)
            {
                mklink.Kill();
                await mklink.WaitForExitAsync().WaitAsync(Bound);
            }
        }
        Assert.Equal(0, mklink.ExitCode);
    }

    [Fact]
    public async Task Moving_a_checkout_aside_waits_for_the_scanner_holding_a_child()
    {
        var root = Paths.FromSystem(scratch.Path);
        Directory.CreateDirectory(scratch.Sub("checkout"));
        File.WriteAllText(scratch.Sub("checkout/held"), "content");
        using var hold = Held("checkout/held");
        var files = new SystemFiles(new AtOnce(_ => hold.Dispose()));
        await files.MoveAsync(root / "checkout", root / "aside").AsTask().WaitAsync(Bound);
        Assert.Equal("content", File.ReadAllText(scratch.Sub("aside/held")));
    }

    [Fact]
    public async Task A_folder_stat_resolves_even_an_ancestor_junction_and_keeps_the_requested_path()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "real" / "home");
        await Mklink("/J", scratch.Sub("alias"), scratch.Sub("real"));
        var path = root / "alias" / "home";
        var entry = (await files.StatAsync(path))!.Value;
        Assert.Equal((path, root / "real" / "home"), (entry.Path, entry.Resolved));
        Assert.True((await files.StatAsync(root / "alias"))!.Value.Link);
        Assert.True((await files.ListAsync(root).SingleAsync(e => e.Path.Name == "alias")).Link);
        Assert.False(entry.Link);
        Assert.NotNull(entry.Identity);
        await files.MoveAsync(path, root / "aside");
        await files.CreateFolderAsync(path);
        Assert.Equal(entry.Identity, (await files.StatAsync(root / "aside"))!.Value.Identity);
        Assert.NotEqual(entry.Identity, (await files.StatAsync(path))!.Value.Identity);
    }

    [Fact]
    public async Task A_file_edited_at_one_length_with_its_time_put_back_still_tells_that_it_changed()
    {
        var (files, root) = Open();
        var native = scratch.Sub("page.txt");
        File.WriteAllText(native, "one");
        var before = (await files.StatAsync(root / "page.txt"))!.Value;
        // One clock gives both, so whoever holds one against the other knows how long ago the change is.
        Assert.InRange(before.Now!.Value, before.Changed!.Value, DateTimeOffset.UtcNow);
        // Writes within one tick of the system's clock carry one time.
        Entry after;
        var end = DateTime.UtcNow + Bound;
        do
        {
            File.WriteAllText(native, "two");
            File.SetLastWriteTimeUtc(native, before.Modified.UtcDateTime);
            after = (await files.StatAsync(root / "page.txt"))!.Value;
        }
        while (after.Changed == before.Changed && DateTime.UtcNow < end);
        Assert.Equal((before.Length, before.Modified, before.Identity), (after.Length, after.Modified, after.Identity));
        Assert.True(after.Changed > before.Changed);
    }

    /// <summary>A folder outside the tree holding one read-only file, for a case to see that nothing of it changes.</summary>
    string Outside(out string kept)
    {
        var outside = scratch.Sub("outside");
        Directory.CreateDirectory(outside);
        kept = Path.Combine(outside, "kept.txt");
        File.WriteAllText(kept, "not the tree's");
        File.SetAttributes(kept, FileAttributes.ReadOnly);
        return outside;
    }

    [Fact]
    public async Task A_tree_delete_leaves_a_file_hard_linked_into_it_from_outside_as_it_was()
    {
        Outside(out var kept);
        try
        {
            Directory.CreateDirectory(scratch.Sub("tree"));
            await Mklink("/H", Path.Combine(scratch.Sub("tree"), "object"), kept);   // as a local clone shares a repository's objects
            var files = new SystemFiles();
            var tree = Paths.FromSystem(scratch.Path) / "tree";
            var id = (await files.StatAsync(Paths.FromSystem(kept)))!.Value.Identity;
            Assert.NotNull(id);
            Assert.Equal(id, (await files.StatAsync(tree / "object"))!.Value.Identity);
            await files.DeleteAsync(tree, tree: true);
            Assert.False(Directory.Exists(scratch.Sub("tree")));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));   // read-only is the file's, not the name's
        }
        finally
        {
            File.SetAttributes(kept, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_tree_delete_takes_a_link_in_it_that_is_itself_read_only()
    {
        var outside = Outside(out var kept);
        try
        {
            Directory.CreateDirectory(scratch.Sub("tree"));
            var link = Path.Combine(scratch.Sub("tree"), "link");
            await Mklink("/J", link, outside);
            File.SetAttributes(link, File.GetAttributes(link) | FileAttributes.ReadOnly);   // on the link itself
            await new SystemFiles().DeleteAsync(Paths.FromSystem(scratch.Path) / "tree", tree: true);
            Assert.False(Directory.Exists(scratch.Sub("tree")));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));
        }
        finally
        {
            File.SetAttributes(kept, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_tree_delete_takes_read_only_entries_hidden_and_system_ones_and_a_read_only_folder_too()
    {
        var git = Path.Combine(scratch.Sub("tree"), ".git", "objects");   // as Git for Windows hides a clone's own folder
        Directory.CreateDirectory(git);
        File.WriteAllText(Path.Combine(git, "readonly"), "kept read-only");
        File.WriteAllText(Path.Combine(git, "system"), "kept read-only");
        File.SetAttributes(Path.Combine(git, "readonly"), FileAttributes.ReadOnly);
        File.SetAttributes(Path.Combine(git, "system"), FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System);
        File.SetAttributes(Path.Combine(scratch.Sub("tree"), ".git"), FileAttributes.Directory | FileAttributes.Hidden);
        File.SetAttributes(git, FileAttributes.Directory | FileAttributes.ReadOnly);
        await new SystemFiles().DeleteAsync(Paths.FromSystem(scratch.Path) / "tree", tree: true);
        Assert.False(Directory.Exists(scratch.Sub("tree")));
    }

    [Fact]
    public async Task A_file_that_turns_into_a_folder_while_its_delete_waits_ends_the_delete()
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        var hold = Held("a.bin");
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (!hold.CanRead) return;
            hold.Dispose();   // let go, and another takes the name for a folder
            File.Delete(scratch.Sub("a.bin"));
            Directory.CreateDirectory(scratch.Sub("a.bin"));
        }));
        await FilesChecks.Refused(FileFaultKind.Taken, () => files.DeleteAsync(root / "a.bin"));
        Assert.True(Directory.Exists(scratch.Sub("a.bin")));   // the folder is not the file it was asked to delete
    }

    [Fact]
    public async Task A_folder_swapped_for_a_link_while_its_tree_is_deleted_leads_the_delete_nowhere_outside()
    {
        var outside = Directory.CreateDirectory(scratch.Sub("outside")).FullName;
        var inside = Directory.CreateDirectory(Path.Combine(scratch.Sub("tree"), "a")).FullName;
        File.WriteAllText(Path.Combine(outside, "same"), "outside");
        File.WriteAllText(Path.Combine(inside, "same"), "inside");
        var moved = scratch.Sub("moved");
        var swapped = false;
        var files = new SystemFiles
        {
            Listed = name =>
            {
                if (name != "a") return;
                Directory.Move(inside, moved);
                Directory.CreateSymbolicLink(inside, outside);
                swapped = true;
            },
        };
        await files.DeleteAsync(Paths.FromSystem(scratch.Path) / "tree", tree: true).AsTask().WaitAsync(Bound);
        Assert.True(swapped);
        Assert.False(Directory.Exists(moved));   // the open folder and its listed file went by handle
        Assert.Equal("outside", File.ReadAllText(Path.Combine(outside, "same")));
        Assert.False(Directory.Exists(scratch.Sub("tree")));
    }

    [Fact]
    public async Task A_tree_deleted_on_a_thread_of_small_stack_costs_no_frame_a_level()
    {
        // 500 folders deep: a walk costing a frame a level overflows a 64 KiB thread by 300 levels (measured, a minimal
        // frame) and takes the host down; the walk keeps its own stack.
        Directory.CreateDirectory(@"\\?\" + scratch.Sub("tree") + string.Concat(Enumerable.Repeat(@"\a", 499)));
        var deletion = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        var deleting = new Thread(() =>
        {
            try { deletion.SetResult(new SystemFiles().DeleteAsync(Paths.FromSystem(scratch.Path) / "tree", tree: true).AsTask()); }
            catch (Exception error) { deletion.SetException(error); }
        }, maxStackSize: 64 * 1024) { IsBackground = true };
        deleting.Start();
        await deletion.Task.Unwrap().WaitAsync(Bound);
        Assert.False(Directory.Exists(scratch.Sub("tree")));
    }

    [Fact]
    public async Task A_tree_delete_empties_a_folder_another_program_works_in_and_tells_the_hold()
    {
        var held = Path.Combine(scratch.Sub("tree"), "worked-in");
        Directory.CreateDirectory(held);
        for (var i = 0; i < 5; i++) File.WriteAllText(Path.Combine(held, $"f{i}"), "the tree's");
        var stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Testing.exe");
        var started = new SystemProcesses().Start(new StartSpec(stub, ["print ready; echo; exit 0"], new Dictionary<string, string> { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")! }, Paths.FromSystem(held)));
        await using var worker = Assert.IsType<StartResult.Started>(started).Tree;   // its working folder is held so, as any program's is
        try
        {
            Assert.Equal("ready", await new StreamReader(worker.Output).ReadLineAsync().WaitAsync(Bound));
            var waits = 0;
            var files = new SystemFiles(new AtOnce(_ =>
            {
                if (++waits > 20) throw new InvalidOperationException("the delete waits without end");
            }));
            await FilesChecks.Refused(FileFaultKind.Busy, () => files.DeleteAsync(Paths.FromSystem(scratch.Path) / "tree", tree: true));
            Assert.Empty(Directory.EnumerateFileSystemEntries(held));   // all it could take went; the folder waits for the program
        }
        finally
        {
            worker.Input.Close();
            await worker.Exited.WaitAsync(Bound);
        }
    }

    [Fact]
    public async Task Moving_a_link_moves_the_link_and_leaves_what_it_points_to()
    {
        File.WriteAllText(scratch.Sub("target.txt"), "pointed at");
        File.CreateSymbolicLink(scratch.Sub("link.txt"), scratch.Sub("target.txt"));   // needs the right to make links (developer mode)
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().MoveAsync(root / "link.txt", root / "moved.txt");
        Assert.Equal("pointed at", File.ReadAllText(scratch.Sub("target.txt")));
        Assert.False(File.Exists(scratch.Sub("link.txt")));
        Assert.Equal(scratch.Sub("target.txt"), new FileInfo(scratch.Sub("moved.txt")).LinkTarget);
    }

    [Fact]
    public async Task A_dead_writer_s_temp_that_is_a_link_goes_as_itself_and_leaves_what_it_points_to()
    {
        File.WriteAllText(scratch.Sub("target.txt"), "kept");
        var temp = TempNames.For("a.txt");
        File.CreateSymbolicLink(scratch.Sub(temp), scratch.Sub("target.txt"));   // needs the right to make links (developer mode)
        await new SystemFiles().WriteWholeAsync(Paths.FromSystem(scratch.Path) / "a.txt", new byte[] { 1 });
        Assert.Equal("kept", File.ReadAllText(scratch.Sub("target.txt")));
        Assert.False(File.Exists(scratch.Sub(temp)));
    }

    [Fact]
    public async Task A_name_holding_a_colon_is_refused_as_another_file_s_stream()
    {
        var root = Paths.FromSystem(scratch.Path);
        await FilesChecks.Refused(FileFaultKind.BadName, () => new SystemFiles().WriteWholeAsync(root / "file:stream", new byte[] { 1 }));
        Assert.False(File.Exists(scratch.Sub("file")));
    }

    [Fact]
    public void A_tree_delete_whose_root_became_a_file_takes_nothing()
    {
        File.WriteAllText(scratch.Sub("was a folder"), "a file now");   // what a tree delete that saw a folder finds in its place
        Assert.Equal(Unlinking.Changed, Unlinking.Pass(@"\\?\" + scratch.Sub("was a folder")));
        Assert.True(File.Exists(scratch.Sub("was a folder")));
    }

    [TwoVolumesFact]
    public async Task What_is_moved_to_another_volume_is_refused_and_left_where_it_was()
    {
        var other = Path.Combine(Path.GetTempPath(), "daoris-move-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(other);
        try
        {
            var (files, root) = (new SystemFiles(), Paths.FromSystem(scratch.Path));
            await files.WriteWholeAsync(root / "a.bin", new byte[] { 1 });
            await FilesChecks.Refused(FileFaultKind.Other, () => files.MoveAsync(root / "a.bin", Paths.FromSystem(other) / "a.bin"));   // a copy is no step: not the same device
            Assert.True(File.Exists(Path.Combine(scratch.Path, "a.bin")));
            Assert.False(File.Exists(Path.Combine(other, "a.bin")));
            await files.CreateFolderAsync(root / "folder" / "sub");
            var refused = await Assert.ThrowsAsync<FileFault>(() => files.MoveAsync(root / "folder", Paths.FromSystem(other) / "folder").AsTask());
            Assert.Equal((FileFaultKind.Other, root / "folder", 17), (refused.Kind, refused.Path, Assert.IsType<Win32Exception>(refused.InnerException).NativeErrorCode));
            Assert.True(Directory.Exists(scratch.Sub("folder/sub")));
        }
        finally
        {
            Directory.Delete(other, recursive: true);
        }
    }

    [Fact]
    public async Task A_whole_write_over_a_read_only_file_is_refused_at_once()
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        var native = Path.Combine(scratch.Path, "a.bin");
        File.SetAttributes(native, FileAttributes.ReadOnly);
        try
        {
            var files = new SystemFiles(new AtOnce(_ => throw new InvalidOperationException("a read-only file was waited on")));
            await FilesChecks.Refused(FileFaultKind.Denied, () => files.WriteWholeAsync(root / "a.bin", new byte[] { 2 }));
        }
        finally
        {
            File.SetAttributes(native, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_path_under_the_root_slash_is_no_place_on_windows()
    {
        var files = new SystemFiles();
        await FilesChecks.Refused(FileFaultKind.BadName, async () => await files.ReadAsync(FilePath.Parse("/work/a.txt")));
        await FilesChecks.Refused(FileFaultKind.BadName, () => files.DeleteAsync(FilePath.Parse("/work"), tree: true));
    }

    [Fact]
    public async Task A_delete_held_off_past_its_patience_is_refused_and_leaves_the_file()
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        using var holder = Held("a.bin");
        var (waited, waits) = (TimeSpan.Zero, 0);
        var files = new SystemFiles(new AtOnce(wait =>
        {
            if (++waits > 20) throw new InvalidOperationException("the delete waits without end");
            waited += wait;
        }));
        await FilesChecks.Refused(FileFaultKind.Busy, () => files.DeleteAsync(root / "a.bin"));   // held so: a sharing violation
        Assert.InRange(waited, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(2));   // about a second, then it tells
        Assert.True(File.Exists(Path.Combine(scratch.Path, "a.bin")));
    }

    [Fact]
    public async Task A_link_deleted_as_a_tree_goes_alone_and_what_it_points_to_stays_as_it_was()
    {
        var outside = Outside(out var kept);
        try
        {
            await Mklink("/J", scratch.Sub("link"), outside);
            await new SystemFiles().DeleteAsync(Paths.FromSystem(scratch.Path) / "link", tree: true);
            Assert.False(Directory.Exists(scratch.Sub("link")));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));
        }
        finally
        {
            File.SetAttributes(kept, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_cancel_as_a_wait_ends_changes_nothing_though_the_hold_has_gone()
    {
        var root = Paths.FromSystem(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        using var holder = Held("a.bin");
        using var cancel = new CancellationTokenSource();
        var files = new SystemFiles(new AtOnce(_ =>
        {
            holder.Dispose();
            cancel.Cancel();   // the wait itself still ends as it should
        }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.WriteWholeAsync(root / "a.bin", new byte[] { 2 }, cancel.Token).AsTask());
        Assert.Equal(new byte[] { 1 }, await files.ReadAsync(root / "a.bin"));
        Assert.Equal(["a.bin"], Directory.EnumerateFiles(scratch.Path).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Readers_beside_a_writer_always_read_one_whole_content()
    {
        var (files, root) = Open();
        byte[] one = [.. Enumerable.Repeat((byte)1, 4096)], two = [.. Enumerable.Repeat((byte)2, 4096)];
        await files.WriteWholeAsync(root / "a.bin", one);
        using var writing = new CancellationTokenSource(Bound);
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = Task.Run(async () =>
        {
            while (!writing.IsCancellationRequested)
            {
                var content = await files.ReadAsync(root / "a.bin");
                Assert.True(content!.SequenceEqual(one) || content!.SequenceEqual(two));
                first.TrySetResult();
            }
        });
        try
        {
            await first.Task.WaitAsync(writing.Token);
            for (var i = 0; i < 300 && !reader.IsCompleted; i++) await files.WriteWholeAsync(root / "a.bin", i % 2 == 0 ? two : one);
            writing.Token.ThrowIfCancellationRequested();
        }
        finally
        {
            writing.Cancel();
            await reader.WaitAsync(Bound);
        }
    }

    [Fact]
    public async Task Two_writers_of_one_file_land_every_write_and_leave_no_temp()
    {
        var (files, root) = Open();
        async Task Write(byte mark)
        {
            for (var i = 0; i < 150; i++) await files.WriteWholeAsync(root / "a.bin", new byte[] { mark });
        }
        await Task.WhenAll(Task.Run(() => Write(1)), Task.Run(() => Write(2)));
        var names = new List<string>();
        await foreach (var entry in files.ListAsync(root)) names.Add(entry.Path.Name);
        Assert.Equal(["a.bin"], names);
    }
}
