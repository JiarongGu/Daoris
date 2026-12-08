using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Tests;

public class SnapshotTests
{
    [Fact]
    public async Task A_line_is_read_at_its_commit_with_each_files_blob_id_and_a_blobs_text_and_a_missing_line_has_no_commit()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit("a.txt", "one\n", "first");
        Directory.CreateDirectory(Path.Combine(repo.Folder, "src"));
        var tip = repo.Commit(Path.Combine("src", "b.json"), "{\"b\":1}\n", "second");
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")) { Scheduler = Quiet.Scheduler() });
        var id = new RepoId("r");

        Assert.Equal(tip, await copies.TipAsync(id, "main", CancellationToken.None));
        Assert.Null(await copies.TipAsync(id, "nowhere", CancellationToken.None));
        var files = await copies.FilesAsync(id, tip, CancellationToken.None);

        Assert.Equal(["a.txt", "src/b.json"], files.Select(f => f.Path).Order());
        Assert.All(files, f => Assert.Equal(repo.Git("rev-parse", $"{tip}:{f.Path}").Trim(), f.Blob));
        Assert.Equal("{\"b\":1}\n", await copies.TextAsync(id, files.Single(f => f.Path == "src/b.json").Blob, CancellationToken.None));
    }
}
