using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Tests;

public class MergeToLineTests
{
    static readonly RepoId Id = new("r");

    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;

    static Copies Open(Scratch scratch, Repo repo) => new(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")) { Scheduler = Quiet.Scheduler(), Processes = new HeldProcesses(scratch.Sub("held")) });

    /// <summary>main: base, then `feature` with b.txt; the line is left at base and checked out in the main checkout.</summary>
    static (Repo Repo, string Feature) Fork(Scratch scratch)
    {
        var repo = new Repo(scratch);
        repo.Commit("a.txt", "one\n", "base");
        repo.Git("switch", "-q", "-c", "feature");
        var feature = repo.Commit("b.txt", "feature\n", "feature work");
        repo.Git("switch", "-q", "main");
        return (repo, feature);
    }

    [Fact]
    public async Task A_line_that_is_an_ancestor_fast_forwards_and_the_checkout_follows()
    {
        using var scratch = new Scratch();
        var (repo, feature) = Fork(scratch);
        var tip = await Open(scratch, repo).MergeToLineAsync(Id, feature, "main", Bound);
        Assert.Equal(feature, tip);
        Assert.Equal(feature, repo.Git("rev-parse", "main").Trim());
        Assert.True(File.Exists(Path.Combine(repo.Folder, "b.txt")));
        Assert.Equal("", repo.Git("status", "--porcelain").Trim());
    }

    [Fact]
    public async Task A_line_that_moved_gets_a_merge_commit_of_both_and_a_landed_candidate_changes_nothing()
    {
        using var scratch = new Scratch();
        var (repo, feature) = Fork(scratch);
        var moved = repo.Commit("c.txt", "later\n", "line moves on");
        var copies = Open(scratch, repo);
        var tip = await copies.MergeToLineAsync(Id, feature, "main", Bound);
        Assert.Equal(tip, repo.Git("rev-parse", "main").Trim());
        Assert.Equal([moved, feature], repo.Git("rev-list", "--parents", "-n", "1", "main").Trim().Split(' ')[1..]);
        Assert.True(File.Exists(Path.Combine(repo.Folder, "b.txt")) && File.Exists(Path.Combine(repo.Folder, "c.txt")));
        Assert.Equal(Landing.Landed, (await copies.IsOnAsync(Id, feature, "main", Bound)).Answer);

        Assert.Equal(tip, await copies.MergeToLineAsync(Id, feature, "main", Bound));
    }

    [Fact]
    public async Task A_line_that_is_not_at_the_proved_tip_refuses_as_moved_and_is_left_as_found()
    {
        using var scratch = new Scratch();
        var (repo, feature) = Fork(scratch);
        var proved = repo.Git("rev-parse", "main").Trim();
        var moved = repo.Commit("c.txt", "later\n", "a commit from outside");
        var copies = Open(scratch, repo);
        var refused = await Assert.ThrowsAsync<CopyRefusedException>(() => copies.MergeToLineAsync(Id, feature, "main", Bound, null, proved));
        Assert.Equal(CopyRefusedException.Moved, refused.Reason.Key);
        Assert.Equal(moved, repo.Git("rev-parse", "main").Trim());
        Assert.False(File.Exists(Path.Combine(repo.Folder, "b.txt")));

        await copies.MergeToLineAsync(Id, feature, "main", Bound, null, moved);   // at the tip it was proved at: lands
        Assert.True(File.Exists(Path.Combine(repo.Folder, "b.txt")));
    }

    [Fact]
    public async Task A_conflict_or_work_in_the_checkout_refuses_and_leaves_the_line_and_the_files_as_found()
    {
        using var scratch = new Scratch();
        var (repo, feature) = Fork(scratch);
        repo.Git("switch", "-q", "-c", "clash", "feature");
        var clash = repo.Commit("a.txt", "theirs\n", "clash edit");
        repo.Git("switch", "-q", "main");
        var edit = repo.Commit("a.txt", "ours\n", "line edit");
        var copies = Open(scratch, repo);
        await Assert.ThrowsAsync<CopyRefusedException>(() => copies.MergeToLineAsync(Id, clash, "main", Bound));
        Assert.Equal(edit, repo.Git("rev-parse", "main").Trim());

        File.WriteAllText(Path.Combine(repo.Folder, "mine.txt"), "work in progress\n");
        await Assert.ThrowsAsync<CopyRefusedException>(() => copies.MergeToLineAsync(Id, feature, "main", Bound));
        Assert.Equal(edit, repo.Git("rev-parse", "main").Trim());
        Assert.Equal("work in progress\n", File.ReadAllText(Path.Combine(repo.Folder, "mine.txt")));
    }

    [Fact]
    public async Task An_operation_open_in_the_checkout_or_an_ignored_file_in_the_merges_way_refuses_and_nothing_is_lost()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit(".gitignore", "b.txt\n", "ignore");
        var start = repo.Commit("a.txt", "one\n", "base");
        repo.Git("switch", "-q", "-c", "feature");
        File.WriteAllText(Path.Combine(repo.Folder, "b.txt"), "feature\n");
        repo.Git("add", "-f", "b.txt");
        repo.Git("commit", "-q", "-m", "feature work");
        var feature = repo.Git("rev-parse", "HEAD").Trim();
        repo.Git("switch", "-q", "main");
        var copies = Open(scratch, repo);

        File.WriteAllText(Path.Combine(repo.Folder, "b.txt"), "mine\n");   // ignored, and the merge would write it
        await Assert.ThrowsAsync<CopyRefusedException>(() => copies.MergeToLineAsync(Id, feature, "main", Bound));
        Assert.Equal("mine\n", File.ReadAllText(Path.Combine(repo.Folder, "b.txt")));
        File.Delete(Path.Combine(repo.Folder, "b.txt"));

        File.WriteAllText(Path.Combine(repo.Folder, ".git", "MERGE_HEAD"), feature + "\n");   // a merge is open, with nothing yet changed
        await Assert.ThrowsAsync<CopyRefusedException>(() => copies.MergeToLineAsync(Id, feature, "main", Bound));
        Assert.Equal(start, repo.Git("rev-parse", "main").Trim());
    }

    [Fact]
    public async Task A_push_sends_the_line_to_the_remote_and_a_remote_that_will_not_take_it_is_refused()
    {
        using var scratch = new Scratch();
        var (repo, feature) = Fork(scratch);
        var remote = scratch.Sub("remote.git");
        Directory.CreateDirectory(remote);
        Repo.GitIn(remote, true, "init", "-q", "--bare");
        repo.Git("remote", "add", "origin", remote);
        var copies = Open(scratch, repo);
        await copies.MergeToLineAsync(Id, feature, "main", Bound);
        await copies.PushAsync(Id, "main", Bound);
        Assert.Equal(feature, Repo.GitIn(remote, true, "rev-parse", "main").Trim());

        repo.Git("remote", "set-url", "origin", scratch.Sub("nowhere.git"));
        await Assert.ThrowsAsync<CopyRefusedException>(() => copies.PushAsync(Id, "main", Bound));
    }
}
