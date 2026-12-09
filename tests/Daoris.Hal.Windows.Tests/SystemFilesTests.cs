using System.Runtime.InteropServices;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's files, held to the files contract on a scratch folder of each test's own.</summary>
public sealed class SystemFilesTests : FilesChecks, IDisposable
{
    readonly Scratch scratch = new();

    protected override (IFiles Files, FilePath Root) Open() => (new SystemFiles(), FilePath.Parse(scratch.Path));

    public void Dispose() => scratch.Dispose();

    /// <summary>Another program holding the file as a scanner or an indexer does: reading, not sharing its deletion.</summary>
    FileStream Held(string name) => new(Path.Combine(scratch.Path, name), FileMode.Open, FileAccess.Read, FileShare.Read);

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
    public async Task A_whole_write_waits_out_another_program_holding_the_file_and_lands()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.bin", new byte[] { 1 });
        using var holder = Held("a.bin");
        var waits = 0;
        var files = new SystemFiles(new AtOnce(_ =>
        {
            if (++waits == 2) holder.Dispose();   // let go while the writer waits
        }));
        await files.WriteWholeAsync(root / "a.bin", new byte[] { 2 });
        Assert.Equal(new byte[] { 2 }, await files.ReadAsync(root / "a.bin"));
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

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr LoadLibraryExW(string name, IntPtr file, uint flags);

    [DllImport("kernel32.dll")]
    static extern bool FreeLibrary(IntPtr module);

    [Fact]
    public async Task A_whole_write_waits_out_a_program_image_mapped_from_the_file_and_lands()
    {
        var root = FilePath.Parse(scratch.Path);
        await new SystemFiles().WriteWholeAsync(root / "a.dll", await File.ReadAllBytesAsync(typeof(SystemFiles).Assembly.Location));
        var image = LoadLibraryExW(Path.Combine(scratch.Path, "a.dll"), IntPtr.Zero, 0x20 | 0x2);   // as an image, as a loader or a scanner maps it
        Assert.NotEqual(IntPtr.Zero, image);
        var waits = 0;
        try
        {
            var files = new SystemFiles(new AtOnce(_ =>
            {
                if (++waits == 2 && FreeLibrary(image)) image = IntPtr.Zero;   // refused meanwhile as access denied, not shared
            }));
            await files.WriteWholeAsync(root / "a.dll", new byte[] { 2 });
            Assert.Equal(new byte[] { 2 }, await files.ReadAsync(root / "a.dll"));
        }
        finally
        {
            if (image != IntPtr.Zero) FreeLibrary(image);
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
