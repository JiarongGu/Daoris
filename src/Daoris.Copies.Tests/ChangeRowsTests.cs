using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Copies.Tests;

/// <summary>What a held copy tells of itself for the session rail: where it is and what it holds against its base, computed here and not by the window.</summary>
public class ChangeRowsTests
{
    static CancellationToken Guard() => new CancellationTokenSource(TimeSpan.FromSeconds(120)).Token;

    [Fact]
    public async Task A_held_copy_states_its_folder_its_commits_and_the_files_that_differ_from_its_base_with_their_counts_each_about_its_branch()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit("a.txt", "one\n", "base");
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("copies"), scratch.Sub("state")));
        var lease = await copies.TakeAsync(new CopyRequest(new RepoId("r"), "work", "main", "test"), Guard());
        Repo.GitIn(lease.Path, true, "config", "user.name", "t");
        File.WriteAllText(Path.Combine(lease.Path, "b.txt"), "x\ny\n");
        Repo.GitIn(lease.Path, true, "add", "-A");
        Repo.GitIn(lease.Path, true, "commit", "-q", "-m", "add b");
        File.WriteAllText(Path.Combine(lease.Path, "a.txt"), "uno\n");   // edited and not committed: the copy's work still

        var rows = new List<Row>();
        await foreach (var change in copies.Rows.Watch(new CancellationTokenSource(TimeSpan.FromSeconds(15)).Token))
        {
            if (change is Upserted u) rows.Add(u.Row);
            if (rows.Count(r => r.Kind == "change" && r.Class == "file") == 2) break;
        }

        Assert.All(rows.Where(r => r.Kind is "fact" or "change"), r => Assert.Equal("work", r.Subject));
        Assert.Equal(lease.Path, rows.Single(r => r.Kind == "fact" && r.Class == "folder").Detail!.Authored);
        Assert.Equal(["add b"], rows.Where(r => r.Class == "commit").Select(r => r.Title.Authored));
        var files = rows.Where(r => r.Class == "file").ToDictionary(r => r.Title.Authored!, r => (r.Detail!.Words!.Key, r.Detail.Words.Args!["added"], r.Detail.Words.Args["removed"]));
        Assert.Equal(("copies.file", "2", "0"), files["b.txt"]);
        Assert.Equal(("copies.file", "1", "1"), files["a.txt"]);
        Assert.Equal("work", rows.Single(r => r.Kind == "copy").Subject);
    }
}
