using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Copies.Tests;

/// <summary>What a landed line leaves behind: its work, read from the line before it landed to after, and what Daoris made for it on root's repository,
/// removed where it holds nothing unlanded; the copies themselves stay, and a copy removed is saved first.</summary>
public class TidyTests
{
    static readonly RepoId Id = new("r");

    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;

    static readonly string[] Identity = ["-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false"];

    [Fact]
    public async Task A_landed_lines_work_is_read_from_the_line_before_it_to_after_and_tidying_removes_daoris_landed_branches_and_keeps_every_copy_and_unlanded_work()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit("old.txt", "same\n", "base");
        repo.Commit("gone.txt", "a\nb\n", "more");
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")) { Scheduler = Quiet.Scheduler() });
        var lease = await copies.TakeAsync(new CopyRequest(Id, "q-1", "main", "test"), Bound);
        await copies.ReturnAsync(await copies.TakeAsync(new CopyRequest(Id, "prove/run-1", "main", "test:prove"), Bound), Bound);
        Repo.GitIn(lease.Path, true, "mv", "old.txt", "moved.txt");
        Repo.GitIn(lease.Path, true, "rm", "-q", "gone.txt");
        File.WriteAllText(Path.Combine(lease.Path, "new.txt"), "x\n");
        Repo.GitIn(lease.Path, true, "add", "-A");
        Repo.GitIn(lease.Path, true, [.. Identity, "commit", "-q", "-m", "rename, delete, add"]);
        var before = repo.Commit("line.txt", "l\n", "the line moves on");
        Repo.GitIn(lease.Path, true, [.. Identity, "merge", "-q", "--no-edit", "main"]);   // the builder merges the line into its branch: the landing is a fast-forward to that merge
        var tip = await copies.MergeToLineAsync(Id, await copies.HeadOfAsync(lease, Bound), "main", Bound);
        await copies.ReturnAsync(lease, Bound);

        var work = await copies.WorkOfAsync(Id, tip, before, Bound);
        Assert.Equal([new FileChange("gone.txt", 0, 2, false), new FileChange("new.txt", 1, 0, false), new FileChange("old.txt → moved.txt", 0, 0, false)], work.Files.OrderBy(f => f.Path, StringComparer.Ordinal));

        var held = await copies.TakeAsync(new CopyRequest(Id, "q-3", "main", "test"), Bound);   // a held copy is never touched
        File.WriteAllText(Path.Combine(held.Path, "mine.txt"), "m\n");
        var free = Path.Combine(scratch.Sub("root"), "r", "k-2");
        File.WriteAllText(Path.Combine(free, "late.txt"), "late\n");   // a write that came after its holder left
        repo.Git("branch", "k-9", tip);   // a copy's branch the library left, landed
        repo.Git("branch", "mine", tip);   // landed, but not Daoris's
        repo.Git("switch", "-q", "-c", "q-2");
        repo.Commit("w.txt", "w\n", "unlanded");
        repo.Git("switch", "-q", "main");

        Assert.Equal(["q-2"], await copies.TidyAsync(Id, "main", ["q-1", "prove/run-1", "q-2", "q-3"], [], Bound));   // the one named branch with unlanded work stays, said so
        Assert.Equal(["main", "mine", "q-2", "q-3"], repo.Git("branch", "--format=%(refname:short)").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal));
        Assert.Equal(3, repo.Git("worktree", "list", "--porcelain").Split('\n').Count(l => l.StartsWith("worktree ", StringComparison.Ordinal)));   // the copies stay, and their built files
        Assert.True(File.Exists(Path.Combine(free, "late.txt")) && File.Exists(Path.Combine(held.Path, "mine.txt")));
    }

    [Fact]
    public async Task A_copy_removed_is_saved_first_and_one_whose_folder_will_not_go_is_left_unusable_never_free()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit("a.txt", "a\n", "base");
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")) { Scheduler = Quiet.Scheduler() });
        var first = await copies.TakeAsync(new CopyRequest(Id, "q-1", "main", "test"), Bound);
        var second = await copies.TakeAsync(new CopyRequest(Id, "q-2", "main", "test"), Bound);
        await copies.ReturnAsync(first, Bound);
        await copies.ReturnAsync(second, Bound);
        File.WriteAllText(Path.Combine(first.Path, "late.txt"), "late\n");   // a turn's late edit, after its copy was returned

        Assert.Null((await copies.Rows.PressAsync(new Press("r/k-1", "remove", null), Bound)).Refusal);
        var saved = repo.Git("for-each-ref", "--format=%(refname)", "refs/daoris/saves").Split('\n', StringSplitOptions.RemoveEmptyEntries).Last();
        Assert.Equal("late\n", repo.Git("show", $"{saved}:late.txt"));

        using (new FileStream(Path.Combine(second.Path, "a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))   // a file the system will not let go
        {
            Assert.NotNull((await copies.Rows.PressAsync(new Press("r/k-2", "remove", null), Bound)).Refusal);
            Row? row = null;
            await foreach (var change in copies.Rows.Watch(Bound))
                if (change is Upserted { Row.Id: "r/k-2" } u) { row = u.Row; break; }
            Assert.Equal((RowState.NeedsYou, "copies.unusable", null), (row!.State, row.Detail!.Words!.Key, row.WaitsOn));
            Assert.NotEqual(second.Path, (await copies.TakeAsync(new CopyRequest(Id, "q-3", "main", "test"), Bound)).Path);   // never handed out
        }
    }
}
