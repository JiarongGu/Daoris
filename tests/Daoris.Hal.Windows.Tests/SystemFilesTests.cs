using System.Runtime.InteropServices;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's files, held to the files contract on a scratch folder of each test's own.</summary>
public sealed class SystemFilesTests : FilesChecks, IDisposable
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);   // a hang fails here rather than holding the run
    readonly Scratch scratch = new();

    protected override (IFiles Files, FilePath Root) Open() => (new SystemFiles(), FilePath.Parse(scratch.Path));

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

    /// <summary>The watch's batches until one holds the path, or the watch ends; every batch taken.</summary>
    static async Task<List<WatchBatch>> Until(IAsyncEnumerator<WatchBatch> changes, Func<WatchBatch, bool> enough)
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
    public async Task A_watched_folder_renamed_in_its_case_alone_is_still_watched()
    {
        var root = FilePath.Parse(scratch.Path);
        Directory.CreateDirectory(scratch.Sub("Watched"));
        await using var watch = new SystemFiles().Watch(root / "Watched", most: 1000);
        var changes = watch.Changes().GetAsyncEnumerator();
        Directory.Move(scratch.Sub("Watched"), scratch.Sub("watched"));   // the same folder, the same path as Windows reads it
        await new SystemFiles().WriteWholeAsync(root / "Watched" / "after.txt", "a"u8.ToArray());
        var taken = await Until(changes, batch => batch.Gone || batch.Paths.Contains(root / "Watched" / "after.txt"));
        Assert.False(taken[^1].Gone);
    }

    [Fact]
    public async Task A_folder_whose_name_ends_in_a_dot_is_watched_as_written()
    {
        var root = FilePath.Parse(scratch.Path);
        var files = new SystemFiles();
        await files.CreateFolderAsync(root / "repo.");
        await using var watch = files.Watch(root / "repo.", most: 1000);
        var changes = watch.Changes().GetAsyncEnumerator();
        await files.WriteWholeAsync(root / "repo." / "a.txt", "a"u8.ToArray());
        var taken = await Until(changes, batch => batch.Paths.Contains(root / "repo." / "a.txt"));
        Assert.Contains(root / "repo." / "a.txt", taken[^1].Paths);
        await files.DeleteAsync(root / "repo.", tree: true);
    }

    /// <summary>A fact the run reports skipped where the system's temp folder keeps no short names (8.3).</summary>
    sealed class ShortNamesFactAttribute : FactAttribute
    {
        public ShortNamesFactAttribute()
        {
            var probe = Path.Combine(Path.GetTempPath(), "daoris-short-" + Guid.NewGuid().ToString("N"), "a folder with a long name");
            Directory.CreateDirectory(probe);
            try
            {
                var shortName = new System.Text.StringBuilder(1024);
                if (GetShortPathNameW(probe, shortName, 1024) == 0 || Path.GetFileName(shortName.ToString()) == Path.GetFileName(probe))
                    Skip = "the system's temp folder keeps no short names";
            }
            finally { Directory.Delete(Path.GetDirectoryName(probe)!, true); }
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

    [ShortNamesFact]
    public async Task A_folder_watched_by_its_short_name_ends_its_watch_when_it_is_moved_away()
    {
        // The system's temp folder, whose volume keeps short names where the test output's may not.
        var place = Path.Combine(Path.GetTempPath(), "daoris-watch-" + Guid.NewGuid().ToString("N"));
        var full = Path.Combine(place, "a folder with a long name");
        Directory.CreateDirectory(full);
        try
        {
            var shortName = new System.Text.StringBuilder(1024);
            Assert.NotEqual(0u, GetShortPathNameW(full, shortName, 1024));
            await using var watch = new SystemFiles().Watch(FilePath.Parse(place) / Path.GetFileName(shortName.ToString()), most: 1000);
            var changes = watch.Changes().GetAsyncEnumerator();
            Directory.Move(full, Path.Combine(place, "moved away"));
            Assert.True((await Until(changes, batch => batch.Gone))[^1].Gone);
        }
        finally { Directory.Delete(place, true); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetShortPathNameW(string longPath, System.Text.StringBuilder shortPath, uint length);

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

    [Theory]
    [InlineData("reading")]   // refused meanwhile as a sharing violation
    [InlineData("image")]     // refused meanwhile as access denied, what the flake showed
    public async Task A_whole_write_waits_out_another_program_holding_the_file_and_lands(string how)
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.dll", await File.ReadAllBytesAsync(typeof(SystemFiles).Assembly.Location));
        using IDisposable hold = how == "image" ? new Image(Path.Combine(scratch.Path, "a.dll")) : Held("a.dll");
        var waits = 0;
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (++waits == 2) hold.Dispose();   // let go while the writer waits
        }));
        await files.WriteWholeAsync(root / "a.dll", new byte[] { 2 });
        Assert.Equal(new byte[] { 2 }, await files.ReadAsync(root / "a.dll"));
        Assert.True(waits >= 2);   // a scanner of this machine may hold it a moment longer
    }

    [Fact]
    public async Task A_whole_write_held_off_past_its_patience_is_refused_and_leaves_the_file_as_it_was_and_no_temp()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        using var holder = Held("a.bin");
        var (waited, waits) = (TimeSpan.Zero, 0);
        var files = new SystemFiles(new AtOnce(wait =>
        {
            if (++waits > 20) throw new InvalidOperationException("the write waits without end");
            waited += wait;
        }));
        var refused = await Assert.ThrowsAsync<IOException>(() => files.WriteWholeAsync(root / "a.bin", new byte[] { 2 }).AsTask());
        Assert.Equal(32, Assert.IsType<System.ComponentModel.Win32Exception>(refused.InnerException).NativeErrorCode);   // held so: a sharing violation
        Assert.InRange(waited, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(2));   // about a second, then it tells
        holder.Dispose();
        Assert.Equal(new byte[] { 1 }, await files.ReadAsync(root / "a.bin"));
        Assert.Equal(["a.bin"], Directory.EnumerateFiles(scratch.Path).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("reading", false)]
    [InlineData("reading", true)]
    [InlineData("image", false)]   // refused meanwhile as access denied
    [InlineData("sharing", true)]   // one of Daoris's own readers: it never holds the tree back
    public async Task A_delete_waits_out_another_program_holding_a_file_and_goes(string how, bool tree)
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().CreateFolderAsync(root / "tree");
        await new SystemFiles().WriteWholeAsync(root / "tree" / "a.bin", await File.ReadAllBytesAsync(typeof(SystemFiles).Assembly.Location));
        var held = Path.Combine(scratch.Path, "tree", "a.bin");
        using IDisposable hold = how switch   // a fresh worktree a scanner is reading
        {
            "image" => new Image(held),
            "sharing" => new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
            _ => Held(Path.Combine("tree", "a.bin")),
        };
        var waits = 0;
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (++waits == 2) hold.Dispose();
        }));
        await files.DeleteAsync(tree ? root / "tree" : root / "tree" / "a.bin", tree);
        Assert.False(File.Exists(Path.Combine(scratch.Path, "tree", "a.bin")));
        Assert.Equal(!tree, Directory.Exists(Path.Combine(scratch.Path, "tree")));
        Assert.True(how == "sharing" || waits >= 2);   // a file shared for deletion leaves its folder at once (POSIX delete)
    }

    [Fact]
    public async Task A_delete_held_off_past_its_patience_is_refused_and_leaves_the_file()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        using var holder = Held("a.bin");
        var (waited, waits) = (TimeSpan.Zero, 0);
        var files = new SystemFiles(new AtOnce(wait =>
        {
            if (++waits > 20) throw new InvalidOperationException("the delete waits without end");
            waited += wait;
        }));
        var refused = await Assert.ThrowsAsync<IOException>(() => files.DeleteAsync(root / "a.bin").AsTask());
        Assert.Equal(32, Assert.IsType<System.ComponentModel.Win32Exception>(refused.InnerException).NativeErrorCode);   // held so: a sharing violation
        Assert.InRange(waited, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(2));   // about a second, then it tells
        Assert.True(File.Exists(Path.Combine(scratch.Path, "a.bin")));
    }

    [Fact]
    public async Task A_tree_delete_held_off_past_its_patience_tells_the_hold_not_the_folder_left()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().CreateFolderAsync(root / "tree");
        await new SystemFiles().CreateFolderAsync(root / "tree" / "deep");
        await new SystemFiles().WriteWholeAsync(root / "tree" / "deep" / "a.bin", new byte[] { 1 });
        using var holder = Held(Path.Combine("tree", "deep", "a.bin"));
        var waits = 0;
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (++waits > 20) throw new InvalidOperationException("the delete waits without end");
        }));
        var refused = await Assert.ThrowsAsync<IOException>(() => files.DeleteAsync(root / "tree", tree: true).AsTask());
        Assert.Equal(32, Assert.IsType<System.ComponentModel.Win32Exception>(refused.InnerException).NativeErrorCode);   // the hold, not "not empty"
    }

    [Fact]
    public async Task A_read_only_file_is_refused_a_delete_at_once_though_another_program_holds_it()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        File.SetAttributes(scratch.Sub("a.bin"), FileAttributes.ReadOnly);
        try
        {
            using var holder = Held("a.bin");
            var files = new SystemFiles(new AtOnce(_ => throw new InvalidOperationException("a read-only file was waited on")));
            var refused = await Record.ExceptionAsync(() => files.DeleteAsync(root / "a.bin").AsTask());
            Assert.True(refused is IOException or UnauthorizedAccessException, $"refused as {refused?.GetType().Name}: {refused?.Message}");
        }
        finally
        {
            File.SetAttributes(scratch.Sub("a.bin"), FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_tree_delete_takes_a_junction_in_it_as_a_link_and_leaves_what_it_points_to_as_it_was()
    {
        var outside = scratch.Sub("outside");
        Directory.CreateDirectory(outside);
        var kept = Path.Combine(outside, "kept.txt");
        File.WriteAllText(kept, "not the tree's");
        File.SetAttributes(kept, FileAttributes.ReadOnly);
        try
        {
            Directory.CreateDirectory(scratch.Sub("tree"));
            await Mklink("/J", Path.Combine(scratch.Sub("tree"), "link"), outside);
            await new SystemFiles().DeleteAsync(FilePath.Parse(scratch.Path) / "tree", tree: true);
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
        await mklink.WaitForExitAsync();
        Assert.Equal(0, mklink.ExitCode);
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
            await new SystemFiles().DeleteAsync(FilePath.Parse(scratch.Path) / "tree", tree: true);
            Assert.False(Directory.Exists(scratch.Sub("tree")));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));   // read-only is the file's, not the name's
        }
        finally
        {
            File.SetAttributes(kept, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_link_deleted_as_a_tree_goes_alone_and_what_it_points_to_stays_as_it_was()
    {
        var outside = Outside(out var kept);
        try
        {
            await Mklink("/J", scratch.Sub("link"), outside);
            await new SystemFiles().DeleteAsync(FilePath.Parse(scratch.Path) / "link", tree: true);
            Assert.False(Directory.Exists(scratch.Sub("link")));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));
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
            await new SystemFiles().DeleteAsync(FilePath.Parse(scratch.Path) / "tree", tree: true);
            Assert.False(Directory.Exists(scratch.Sub("tree")));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));
        }
        finally
        {
            File.SetAttributes(kept, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_tree_delete_takes_hidden_and_system_entries_read_only_ones_too()
    {
        var git = Path.Combine(scratch.Sub("tree"), ".git", "objects");   // as Git for Windows hides a clone's own folder
        Directory.CreateDirectory(git);
        File.WriteAllText(Path.Combine(git, "object"), "kept read-only");
        File.SetAttributes(Path.Combine(git, "object"), FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System);
        File.SetAttributes(Path.Combine(scratch.Sub("tree"), ".git"), FileAttributes.Directory | FileAttributes.Hidden);
        await new SystemFiles().DeleteAsync(FilePath.Parse(scratch.Path) / "tree", tree: true);
        Assert.False(Directory.Exists(scratch.Sub("tree")));
    }

    [Fact]
    public async Task A_file_that_turns_into_a_folder_while_its_delete_waits_ends_the_delete()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        var hold = Held("a.bin");
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (!hold.CanRead) return;
            hold.Dispose();   // let go, and another takes the name for a folder
            File.Delete(scratch.Sub("a.bin"));
            Directory.CreateDirectory(scratch.Sub("a.bin"));
        }));
        await Assert.ThrowsAsync<IOException>(() => files.DeleteAsync(root / "a.bin").AsTask());
        Assert.True(Directory.Exists(scratch.Sub("a.bin")));   // the folder is not the file it was asked to delete
    }

    [Fact]
    public async Task A_folder_swapped_for_a_link_while_its_tree_is_deleted_leads_the_delete_nowhere_outside()
    {
        const int many = 3000;
        var outside = scratch.Sub("outside");   // what a program in the tree would have Daoris delete for it
        Directory.CreateDirectory(outside);
        var inside = Path.Combine(scratch.Sub("tree"), "a");
        Directory.CreateDirectory(inside);
        for (var i = 0; i < many; i++)
        {
            File.WriteAllText(Path.Combine(outside, $"f{i}"), "not the tree's");
            File.WriteAllText(Path.Combine(inside, $"f{i}"), "the tree's");   // the same names
        }
        var swapped = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var swapper = new Thread(() =>   // a thread of its own, so the swap comes the moment the walk is inside `a`
        {
            try
            {
                var (first, until) = (Path.Combine(inside, "f0"), DateTime.UtcNow + Bound);
                while (File.Exists(first) && DateTime.UtcNow < until) { }
                while (DateTime.UtcNow < until)
                {
                    try { Directory.Move(inside, inside + "-moved"); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                    var left = Directory.EnumerateFiles(inside + "-moved").Count();   // what the walk still had to take
                    Directory.CreateSymbolicLink(inside, outside);   // where the walk saw a folder, a link now (needs developer mode)
                    swapped.SetResult(left);
                    return;
                }
                swapped.SetResult(-1);
            }
            catch (Exception e) { swapped.TrySetException(e); }   // told to the test, never left to end the host
        }) { IsBackground = true };
        swapper.Start();
        var deleting = new SystemFiles().DeleteAsync(FilePath.Parse(scratch.Path) / "tree", tree: true).AsTask();
        await Task.WhenAll(deleting, swapped.Task).WaitAsync(Bound);   // both ended, either's fault told, before the scratch goes
        Assert.True(await swapped.Task > 0, "the swap came while the walk still had files of `a` to take");
        Assert.Equal(many, Directory.EnumerateFiles(outside).Count());   // CVE-2022-21658's race: nothing outside is reached
        Assert.False(Directory.Exists(scratch.Sub("tree")));
    }

    [Fact]
    public void A_tree_deleted_on_a_thread_of_small_stack_costs_no_frame_a_level()
    {
        // 1,500 folders `a` deep, as a program in a tree may make them deeper still: built from the bottom, each level a short
        // path (a new folder, the chain so far moved into it). On a thread of 128 KiB a walk that recursed a frame a level
        // overflows and takes the host down; the walk keeps its own stack.
        var under = scratch.Sub("level-0");
        Directory.CreateDirectory(under);
        for (var level = 1; level < 1500; level++)
        {
            var over = scratch.Sub($"level-{level}");
            Directory.CreateDirectory(over);
            Directory.Move(under, Path.Combine(over, "a"));
            under = over;
        }
        Directory.Move(under, scratch.Sub("tree"));
        Exception? refused = null;
        var deleting = new Thread(() =>
        {
            try { new SystemFiles().DeleteAsync(FilePath.Parse(scratch.Path) / "tree", tree: true).AsTask().GetAwaiter().GetResult(); }
            catch (Exception e) { refused = e; }
        }, maxStackSize: 128 * 1024);
        deleting.Start();
        Assert.True(deleting.Join(Bound));
        Assert.Null(refused);
        Assert.False(Directory.Exists(scratch.Sub("tree")));
    }

    [Fact]
    public async Task A_tree_delete_empties_a_folder_another_program_works_in_and_tells_the_hold()
    {
        var held = Path.Combine(scratch.Sub("tree"), "worked-in");
        Directory.CreateDirectory(held);
        for (var i = 0; i < 5; i++) File.WriteAllText(Path.Combine(held, $"f{i}"), "the tree's");
        var stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Testing.exe");
        var started = new SystemProcesses().Start(new StartSpec(stub, ["print ready; hang"], new Dictionary<string, string> { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")! }, FilePath.Parse(held)));
        await using var worker = Assert.IsType<StartResult.Started>(started).Tree;   // its working folder is held so, as any program's is
        Assert.Equal("ready", await new StreamReader(worker.Output).ReadLineAsync().WaitAsync(Bound));   // the program opens its folder as it starts, not before
        var waits = 0;
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (++waits > 20) throw new InvalidOperationException("the delete waits without end");
        }));
        await Assert.ThrowsAsync<IOException>(() => files.DeleteAsync(FilePath.Parse(scratch.Path) / "tree", tree: true).AsTask());
        Assert.Empty(Directory.EnumerateFileSystemEntries(held));   // all it could take went; the folder waits for the program
    }

    [Fact]
    public async Task A_tree_whose_own_folder_is_read_only_is_deleted_whole()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().CreateFolderAsync(root / "tree");
        await new SystemFiles().WriteWholeAsync(root / "tree" / "a.bin", new byte[] { 1 });
        File.SetAttributes(scratch.Sub("tree"), FileAttributes.Directory | FileAttributes.ReadOnly);
        await new SystemFiles().DeleteAsync(root / "tree", tree: true);
        Assert.False(Directory.Exists(scratch.Sub("tree")));
    }

    [Fact]
    public async Task Moving_a_link_moves_the_link_and_leaves_what_it_points_to()
    {
        File.WriteAllText(scratch.Sub("target.txt"), "pointed at");
        File.CreateSymbolicLink(scratch.Sub("link.txt"), scratch.Sub("target.txt"));   // needs the right to make links (developer mode)
        var root = FilePath.Parse(scratch.Path);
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
        await new SystemFiles().WriteWholeAsync(FilePath.Parse(scratch.Path) / "a.txt", new byte[] { 1 });
        Assert.Equal("kept", File.ReadAllText(scratch.Sub("target.txt")));
        Assert.False(File.Exists(scratch.Sub(temp)));
    }

    [Fact]
    public async Task A_name_holding_a_colon_is_refused_as_another_file_s_stream()
    {
        var root = FilePath.Parse(scratch.Path);
        await Assert.ThrowsAsync<ArgumentException>(() => new SystemFiles().WriteWholeAsync(root / "file:stream", new byte[] { 1 }).AsTask());
        Assert.False(File.Exists(scratch.Sub("file")));
    }

    [Fact]
    public void A_delete_by_a_handle_that_opened_another_kind_of_entry_than_was_seen_takes_nothing()
    {
        Directory.CreateDirectory(scratch.Sub("was a file"));   // what a delete that saw a file finds in its place
        Assert.Equal(Unlinking.Changed, Unlinking.Entry(@"\\?\" + scratch.Sub("was a file"), ignoreReadOnly: false, folder: false));
        Assert.True(Directory.Exists(scratch.Sub("was a file")));
    }

    [Fact]
    public void A_tree_delete_whose_root_became_a_file_takes_nothing()
    {
        File.WriteAllText(scratch.Sub("was a folder"), "a file now");   // what a tree delete that saw a folder finds in its place
        Assert.Equal(Unlinking.Changed, Unlinking.Pass(@"\\?\" + scratch.Sub("was a folder")));
        Assert.True(File.Exists(scratch.Sub("was a folder")));
    }

    [Fact]
    public void A_folder_deleted_while_another_program_holds_it_is_gone_to_a_watch_not_refused()
    {
        var folder = scratch.Sub("going");
        Directory.CreateDirectory(folder);
        using var holder = CreateFileW(folder, 0x80, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero);   // another program's, sharing deletion
        Assert.False(holder.IsInvalid);
        using (var deleting = CreateFileW(folder, 0x00010000, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero))
            Assert.Equal(0, Unlinking.Disposition(deleting, 4, 0x1));   // deleted without POSIX semantics: its name waits for the holder
        Assert.Null(SystemFiles.Identity(FilePath.Parse(folder)));
    }

    const uint BackupSemantics = 0x02000000;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [Fact]
    public async Task A_folder_above_a_watched_one_is_not_moved_while_it_is_watched()   // Windows' watch keeps it (spike-6, case W5)
    {
        var (files, root) = (new SystemFiles(), FilePath.Parse(scratch.Path));
        await files.CreateFolderAsync(root / "above" / "watched");
        await using (var watch = files.Watch(root / "above" / "watched", most: 1000))
        {
            var refused = await Record.ExceptionAsync(() => files.MoveAsync(root / "above", root / "moved").AsTask());
            Assert.True(refused is IOException or UnauthorizedAccessException, $"refused as {refused?.GetType().Name ?? "nothing"}");
            Assert.NotNull(await files.StatAsync(root / "above" / "watched"));
        }
        await files.MoveAsync(root / "above", root / "moved");   // once the watch ended
    }

    [TwoVolumesFact]
    public async Task A_file_moved_to_another_volume_is_refused_and_left_where_it_was()
    {
        var other = Path.Combine(Path.GetTempPath(), "daoris-move-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(other);
        try
        {
            var (files, root) = (new SystemFiles(), FilePath.Parse(scratch.Path));
            await files.WriteWholeAsync(root / "a.bin", new byte[] { 1 });
            var refused = await Assert.ThrowsAsync<IOException>(() => files.MoveAsync(root / "a.bin", FilePath.Parse(other) / "a.bin").AsTask());   // a copy is no step
            Assert.Equal(17, Assert.IsType<System.ComponentModel.Win32Exception>(refused.InnerException).NativeErrorCode);   // not the same device
            Assert.True(File.Exists(Path.Combine(scratch.Path, "a.bin")));
            Assert.False(File.Exists(Path.Combine(other, "a.bin")));
        }
        finally
        {
            Directory.Delete(other, recursive: true);
        }
    }

    [Fact]
    public async Task A_whole_write_over_a_read_only_file_is_refused_at_once()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        var native = Path.Combine(scratch.Path, "a.bin");
        File.SetAttributes(native, FileAttributes.ReadOnly);
        try
        {
            var files = new SystemFiles(new AtOnce(_ => throw new InvalidOperationException("a read-only file was waited on")));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => files.WriteWholeAsync(root / "a.bin", new byte[] { 2 }).AsTask());
        }
        finally
        {
            File.SetAttributes(native, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task A_cancel_as_a_wait_ends_changes_nothing_though_the_hold_has_gone()
    {
        var root = FilePath.Parse(scratch.Path);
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
    public async Task A_true_name_spells_a_name_as_the_file_system_keeps_it()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "Mixed.txt", "m"u8.ToArray());
        Assert.Equal(await files.TrueNameAsync(root) / "Mixed.txt", await files.TrueNameAsync(root / "MIXED.TXT"));
    }

    [Fact]
    public async Task A_path_under_the_root_slash_is_no_place_on_windows()
    {
        var files = new SystemFiles();
        await Assert.ThrowsAsync<ArgumentException>(() => files.ReadAsync(FilePath.Parse("/work/a.txt")).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => files.DeleteAsync(FilePath.Parse("/work"), tree: true).AsTask());
    }

    [Fact]
    public async Task Readers_beside_a_writer_always_read_one_whole_content()
    {
        var (files, root) = Open();
        byte[] one = [.. Enumerable.Repeat((byte)1, 4096)], two = [.. Enumerable.Repeat((byte)2, 4096)];
        await files.WriteWholeAsync(root / "a.bin", one);
        using var writing = new CancellationTokenSource();
        var reader = Task.Run(async () =>
        {
            var reads = 0;
            while (!writing.IsCancellationRequested)
            {
                var content = await files.ReadAsync(root / "a.bin");
                Assert.True(content!.SequenceEqual(one) || content!.SequenceEqual(two));
                reads++;
            }
            return reads;
        });
        for (var i = 0; i < 300 && !reader.IsCompleted; i++) await files.WriteWholeAsync(root / "a.bin", i % 2 == 0 ? two : one);
        writing.Cancel();
        Assert.True(await reader > 0);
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

    [Fact]
    public async Task A_tree_holding_a_read_only_file_is_deleted_whole()
    {
        var (files, root) = Open();
        await files.CreateFolderAsync(root / "tree" / "objects");
        await files.WriteWholeAsync(root / "tree" / "objects" / "pack", "p"u8.ToArray());
        File.SetAttributes(Path.Combine(scratch.Path, "tree", "objects", "pack"), FileAttributes.ReadOnly);
        await files.DeleteAsync(root / "tree", tree: true);
        Assert.Null(await files.StatAsync(root / "tree"));
    }
}
