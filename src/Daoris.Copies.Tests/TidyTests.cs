using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Tests;

/// <summary>What a landed line leaves behind: its work, read from the landed commit, and what Daoris made for it, removed where it holds nothing unlanded.</summary>
public class TidyTests
{
    static readonly RepoId Id = new("r");

    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;

    [Fact]
    public async Task A_landed_commits_work_is_read_from_it_and_tidying_removes_daoris_landed_branches_and_free_copies_but_never_unlanded_work_or_anothers_branch()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit("old.txt", "same\n", "base");
        var before = repo.Commit("gone.txt", "a\nb\n", "more");
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")));
        var lease = await copies.TakeAsync(new CopyRequest(Id, "q-1", "main", "test"), Bound);
        await copies.ReturnAsync(await copies.TakeAsync(new CopyRequest(Id, "prove/run-1", "main", "test:prove"), Bound), Bound);
        Repo.GitIn(lease.Path, true, "mv", "old.txt", "moved.txt");
        Repo.GitIn(lease.Path, true, "rm", "-q", "gone.txt");
        File.WriteAllText(Path.Combine(lease.Path, "new.txt"), "x\n");
        Repo.GitIn(lease.Path, true, "add", "-A");
        Repo.GitIn(lease.Path, true, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit", "-q", "-m", "rename, delete, add");
        var tip = await copies.MergeToLineAsync(Id, await copies.HeadOfAsync(lease, Bound), "main", Bound);
        await copies.ReturnAsync(lease, Bound);
        repo.Git("branch", "k-9", tip);   // a copy's branch the library left, landed
        repo.Git("branch", "mine", tip);   // landed, but not Daoris's
        repo.Git("switch", "-q", "-c", "q-2");
        repo.Commit("w.txt", "w\n", "unlanded");
        repo.Git("switch", "-q", "main");

        var work = await copies.WorkOfAsync(Id, tip, before, Bound);
        Assert.Equal("rename, delete, add", work.Message);
        Assert.Equal([new FileChange("gone.txt", 0, 2, false), new FileChange("new.txt", 1, 0, false), new FileChange("old.txt → moved.txt", 0, 0, false)], work.Files.OrderBy(f => f.Path, StringComparer.Ordinal));

        await copies.TidyAsync(Id, "main", ["q-1", "prove/run-1", "q-2"], Bound);
        Assert.Equal(["main", "mine", "q-2"], repo.Git("branch", "--format=%(refname:short)").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal));
        Assert.Single(repo.Git("worktree", "list", "--porcelain").Split('\n'), l => l.StartsWith("worktree ", StringComparison.Ordinal));   // the free copies held nothing unlanded
    }
}
