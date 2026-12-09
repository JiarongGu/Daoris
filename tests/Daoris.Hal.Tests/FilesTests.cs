using Daoris.Hal.Windows;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The stand-in the layers above test on, held to the files contract.</summary>
public sealed class MemoryFilesTests : FilesChecks
{
    protected override (IFiles Files, FilePath Root) Open()
    {
        var root = FilePath.Parse("C:/memory/root");
        var files = new MemoryFiles();
        files.CreateFolderAsync(root).AsTask().GetAwaiter().GetResult();
        return (files, root);
    }
}

/// <summary>The system's files, held to the same contract on a scratch folder of each test's own.</summary>
public sealed class SystemFilesTests : FilesChecks, IDisposable
{
    readonly Scratch scratch = new();

    protected override (IFiles Files, FilePath Root) Open() => (new SystemFiles(), FilePath.Parse(scratch.Path));

    public void Dispose() => scratch.Dispose();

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
