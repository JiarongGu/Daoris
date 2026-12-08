using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Tests;

public class LandingProofTests
{
    static readonly RepoId Id = new("r");

    static Task<Proof> Ask(Repo repo, string candidate, string line = "main") =>
        new Copies(new CopiesOptions(_ => repo.Folder, "unused-root", "unused-state") { Scheduler = Quiet.Scheduler() }).IsOnAsync(Id, candidate, line, new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token);

    // main: base, then a feature branch with one commit adding b.txt
    static (Repo Repo, string Base, string Feature) Fork(Scratch scratch)
    {
        var repo = Repo.Seeded(scratch.Sub("repo"), ("a.txt", "one\n", "base"));
        var start = repo.Git("rev-parse", "HEAD").Trim();
        repo.Git("switch", "-q", "-c", "feature");
        var feature = repo.Commit("b.txt", "feature\n", "feature work");
        repo.Git("switch", "-q", "main");
        return (repo, start, feature);
    }

    [Fact]
    public async Task An_ancestor_of_the_line_is_landed()
    {
        using var scratch = new Scratch();
        var (repo, start, _) = Fork(scratch);
        repo.Commit("c.txt", "later\n", "line moves on");
        var proof = await Ask(repo, start);
        Assert.Equal(Landing.Landed, proof.Answer);
        Assert.Equal("ancestor", proof.How);
        Assert.Equal(repo.Git("rev-parse", "main").Trim(), proof.LineTip);
    }

    [Fact]
    public async Task A_cherry_pick_and_a_squash_on_the_line_are_landed_by_content()
    {
        using var scratch = new Scratch();
        var (repo, _, feature) = Fork(scratch);
        repo.Commit("c.txt", "later\n", "line moves on");
        repo.Git("cherry-pick", feature);
        var picked = await Ask(repo, "feature");
        Assert.Equal((Landing.Landed, "content"), (picked.Answer, picked.How));

        using var other = new Scratch();
        var (repo2, _, _) = Fork(other);
        repo2.Git("merge", "--squash", "feature");
        repo2.Git("commit", "-q", "-m", "squashed");
        var squashed = await Ask(repo2, "feature");
        Assert.Equal((Landing.Landed, "content"), (squashed.Answer, squashed.How));
    }

    [Fact]
    public async Task A_change_not_on_the_line_is_not_landed()
    {
        using var scratch = new Scratch();
        var (repo, _, _) = Fork(scratch);
        repo.Commit("c.txt", "later\n", "line moves on");
        Assert.Equal(Landing.NotLanded, (await Ask(repo, "feature")).Answer);
    }

    [Fact]
    public async Task A_conflicting_candidate_is_unknown_with_its_paths()
    {
        using var scratch = new Scratch();
        var (repo, _, _) = Fork(scratch);
        repo.Git("switch", "-q", "-c", "clash", "feature");
        repo.Commit("a.txt", "theirs\n", "clash edit");
        repo.Git("switch", "-q", "main");
        repo.Commit("a.txt", "ours\n", "line edit");
        var proof = await Ask(repo, "clash");
        Assert.Equal(Landing.Unknown, proof.Answer);
        Assert.Equal(["a.txt"], proof.ConflictPaths);
    }

    [Fact]
    public async Task A_failed_read_is_unknown_and_never_throws()
    {
        using var scratch = new Scratch();
        var (repo, _, _) = Fork(scratch);
        Assert.Equal(Landing.Unknown, (await Ask(repo, "no-such-branch")).Answer);
        Assert.Equal(Landing.Unknown, (await Ask(repo, "feature", "no-such-line")).Answer);
        File.WriteAllText(Path.Combine(repo.Folder, ".git", "info", "grafts"), "");
        var refused = await Ask(repo, "feature");
        Assert.Equal(Landing.Unknown, refused.Answer);
        Assert.Contains("grafts", refused.How);
    }
}
