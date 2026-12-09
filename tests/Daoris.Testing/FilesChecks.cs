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
    public async Task A_whole_write_leaves_only_its_file_and_clears_a_stale_temp_of_that_file_alone()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / ".a.txt.left-by-a-crash.tmp", Bytes("half"));
        await files.WriteWholeAsync(root / ".b.txt.left-by-a-crash.tmp", Bytes("half"));
        await files.WriteWholeAsync(root / "a.txt", Bytes("whole"));
        Assert.Equal([".b.txt.left-by-a-crash.tmp", "a.txt"], await Names(files, root));
    }

    [Fact]
    public async Task A_whole_write_into_a_folder_that_does_not_exist_is_refused()
    {
        var (files, root) = Open();
        await Assert.ThrowsAnyAsync<DirectoryNotFoundException>(() => files.WriteWholeAsync(root / "no" / "a.txt", Bytes("x")).AsTask());
        Assert.Null(await files.StatAsync(root / "no"));
    }

    [Fact]
    public async Task A_reader_holding_a_file_neither_blocks_a_whole_write_nor_sees_it_half_done()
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
    public async Task A_read_stream_gives_the_content_and_an_absent_file_is_refused()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "a.txt", Bytes("content"));
        using (var text = new StreamReader(files.OpenRead(root / "a.txt"))) Assert.Equal("content", await text.ReadToEndAsync());
        Assert.ThrowsAny<FileNotFoundException>(() => files.OpenRead(root / "none.txt"));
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
}
