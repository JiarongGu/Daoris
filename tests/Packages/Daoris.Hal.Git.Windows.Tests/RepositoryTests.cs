using System.Text;
using System.Text.RegularExpressions;
using Daoris.Hal.Windows;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Git.Tests;

/// <summary>Held to the installed Git over the same repository.</summary>
public sealed class RepositoryTests : IAsyncLifetime
{
    static readonly WindowsPaths Paths = new();
    readonly Scratch scratch = new("library ");
    readonly CancellationTokenSource bound = new(TimeSpan.FromMinutes(2));
    readonly GitRepositories repositories = new(Paths);
    GitFixture git = null!;
    FilePath repo;
    CancellationToken Until => bound.Token;

    Task<string> Git(params string[] args) => git.Run(repo, args);
    Task Write(string path, string text) => File.WriteAllTextAsync(scratch.Sub("repo/" + path), text, new UTF8Encoding(false), Until);

    async Task<string> Commit(string message)
    {
        await Git("add", "-A");
        await Git("commit", "-q", "-m", message);
        return await Git("rev-parse", "HEAD");
    }

    public async Task InitializeAsync()
    {
        git = new(new SystemProcesses(), Until, "-c", "core.autocrlf=false", "-c", "core.quotePath=false");
        Directory.CreateDirectory(scratch.Sub("repo/枝 dir"));
        repo = Paths.FromSystem(scratch.Sub("repo"));
        await git.InitAsync(repo);
        await Write(".gitattributes", "*.dat binary\n");
        await Write("[a].txt", "a\nb\n");
        await Write("枝 dir/b.txt", "one\r\ntwo\r\n");
        await Write("k.dat", "text\n");
        await Write("end", "no newline");
        await Commit("first");
    }

    public Task DisposeAsync()
    {
        bound.Dispose();
        // Git marks its objects read-only, and Windows deletes no such file.
        foreach (var file in new DirectoryInfo(scratch.Path).EnumerateFiles("*", SearchOption.AllDirectories)) file.Attributes = FileAttributes.Normal;
        scratch.Dispose();
        return Task.CompletedTask;
    }

    // Git gives an id as many digits as it needs, and leaves off the space where it cuts the line a hunk is named after.
    static string Even(string patch) => Regex.Replace(Regex.Replace(patch.TrimEnd('\r', '\n'), "(?m)^index ([0-9a-f]{7})[0-9a-f]*\\.\\.([0-9a-f]{7})[0-9a-f]*",
        "index $1..$2"), "(?m)^(@@ .*?) +$", "$1");

    [Fact]
    public async Task Everything_it_reads_is_what_Git_reads()
    {
        var first = await Git("rev-parse", "HEAD");
        await Write("[a].txt", "a\nB\n");
        await Write("枝 dir/b.txt", "one\r\nTWO\r\nthree\r\n");
        await Write("k.dat", "more\n");
        await Write("end", "no newline\n");
        await Write("new", "");
        await File.WriteAllBytesAsync(scratch.Sub("repo/bytes"), [0, 1, 2], Until);
        await Git("update-index", "--add", "--cacheinfo", "160000", first, "module");
        await Git("mv", "end", "moved");
        var second = await Commit("second");
        // Both sides merge the other's first commit, so two bases are as good as each other.
        await Git("switch", "-q", "-c", "left");
        await Write("l", "1");
        var left = await Commit("left");
        await Git("switch", "-q", "-c", "deep/right", "main");
        await Write("r", "1");
        var right = await Commit("right");
        await Git("merge", "-q", "-m", "over", "left");
        await Git("switch", "-q", "left");
        await Git("merge", "-q", "-m", "back", right);
        await Git("pack-refs", "--all");
        await Git("branch", "loose", first);
        var held = repositories.Open(repo);
        Assert.DoesNotContain("core.checkstat", held.LocalKeys());
        await Git("config", "core.checkStat", "default");
        Assert.Contains("core.checkstat", held.LocalKeys());

        Assert.Equal(("left", await Git("rev-parse", "HEAD")), held.Head());
        Assert.Equal((await Git("for-each-ref", "--format=%(refname)", "refs")).Split('\n'), held.References("refs"));
        Assert.Equal(["refs/heads/deep/right"], held.References("refs/heads/deep"));
        Assert.Equal(["refs/heads/left"], held.References("refs/heads/left"));
        Assert.Empty(held.References("refs/heads/lef"));
        Assert.Equal(first, held.Commit("refs/heads/loose"));
        Assert.ThrowsAny<Exception>(() => held.Commit("refs/heads/none"));
        Assert.ThrowsAny<Exception>(() => held.Commit("refs/heads/loose~0"));
        Assert.Equal(await Git("rev-parse", $"{second}^{{tree}}"), held.Tree(second));

        var commits = (await Git("rev-list", "--all")).Split('\n');
        foreach (var (one, other) in commits.SelectMany((a, at) => commits[at..].Select(b => (a, b))))
        {
            var bases = (await Git("merge-base", "--all", one, other)).Split('\n');
            foreach (var (earlier, later) in new[] { (one, other), (other, one) })
            {
                Assert.Contains(held.MergeBase(earlier, later), bases);
                Assert.Equal(bases.Contains(earlier), held.IsAncestor(earlier, later));
            }
        }

        Assert.Equal((await Git("ls-tree", "-r", "-z", "--full-tree", second)).Split('\0', StringSplitOptions.RemoveEmptyEntries),
            held.Files(second, 100, Until)!.Select(f => $"{f.Mode} {(f.Mode == "160000" ? "commit" : "blob")} {f.Id}\t{f.Path}"));
        Assert.Null(held.Files(second, 2, Until));
        var name = held.Entry("HEAD", "枝 dir/b.txt")!.Value;
        Assert.Equal(await Git("rev-parse", "HEAD:枝 dir/b.txt"), name.Id);
        Assert.Equal("one\r\nTWO\r\nthree\r\n", Encoding.UTF8.GetString(held.Blob(name.Id, 100)!));
        Assert.Null(held.Blob(name.Id, 10));
        Assert.Null(held.Entry(second, "missing"));

        // Copies asks Git with the names escaped, as Git does unless told otherwise.
        string[] compare = ["-c", "core.quotePath=true", "diff", "--no-ext-diff", "--no-textconv", "--no-color", "--no-renames"];
        var counted = (await Git([.. compare, "--numstat", "-z", first, second, "--"])).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("-\t-\tk.dat", counted);
        Assert.Equal(counted, held.Changes(first, second, true, Until).Select(c => $"{(object?)c.Added ?? "-"}\t{(object?)c.Removed ?? "-"}\t{c.Path}"));
        Assert.Equal(counted.Select(c => c.Split('\t')[2]), held.Changes(first, held.Tree(second), false, Until).Select(c => c.Path));
        foreach (var path in counted.Select(c => c.Split('\t')[2]))
            Assert.Equal(Even(await Git([.. compare, first, second, "--", $":(literal){path}"])), Even(Encoding.UTF8.GetString(held.Patch(first, second, path))));
        Assert.Empty(held.Patch(first, second, ".gitattributes"));

        await Git("switch", "-q", "--detach", first);
        Assert.Equal((null, first), held.Head());
        await Git("switch", "-q", "--orphan", "fresh");
        Assert.Equal(("fresh", null), held.Head());
    }

    [Fact]
    public async Task What_it_adds_is_what_Git_would_have_added_and_no_reference_or_file_changes()
    {
        var first = await Git("rev-parse", "HEAD");
        var before = (await Git("for-each-ref"), await Git("status", "--porcelain"));
        var held = repositories.Open(repo);
        // The repository's own filters see none of it.
        var text = "a\r\nb\r\n"u8.ToArray();
        await File.WriteAllBytesAsync(scratch.Sub("given"), text, Until);
        var blob = held.AddBlob(text);
        Assert.Equal(await Git("hash-object", "--no-filters", scratch.Sub("given")), blob);
        var tree = held.AddTree(first, [("枝 dir/deep/x", "100755", blob), ("[a].txt", null, null), ("end", "100644", blob)]);
        Assert.Equal([".gitattributes", "end", "k.dat", "枝 dir/b.txt", "枝 dir/deep/x"], held.Files(tree, 10, Until)!.Select(f => f.Path));
        Assert.Equal($"100755 blob {blob}\t枝 dir/deep/x", await Git("ls-tree", tree, "枝 dir/deep/x"));
        Assert.Equal([("only", "100644", blob)], held.Files(held.AddTree(null, [("only", "100644", blob)]), 10, Until)!);
        var at = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(8));
        var commit = held.AddCommit(tree, [first, first], "Subject 枝\n\nBody", ("Daoris", "daoris@example.invalid", at));
        Assert.Equal($"tree {tree}\nparent {first}\nparent {first}\nauthor Daoris <daoris@example.invalid> 1767294245 +0800\n" +
            "committer Daoris <daoris@example.invalid> 1767294245 +0800\n\nSubject 枝\n\nBody", await Git("cat-file", "commit", commit));
        await Git("fsck", "--strict", "--no-dangling");
        Assert.Equal(before, (await Git("for-each-ref"), await Git("status", "--porcelain")));
    }

    [Fact]
    public async Task A_long_junction_name_does_not_hide_the_short_registration()
    {
        var work = Paths.FromSystem(scratch.Sub("work"));
        await Git("worktree", "add", "-q", "-b", "side", work.Text);
        var name = new string('a', Math.Max(32, 210 - scratch.Path.Length));
        var link = Paths.FromSystem(scratch.Sub(name));
        var files = new SystemFiles();
        await files.LinkFolderAsync(link, repo / ".git");
        try
        {
            File.SetAttributes(scratch.Sub("work/.git"), FileAttributes.Normal);
            await File.WriteAllTextAsync(scratch.Sub("work/.git"), $"gitdir: ../{name}/worktrees/work\n", Until);
            var current = repositories.Open(work);
            Assert.Equal(("side", await Git("rev-parse", "main")), current.Head());
            Assert.Equal("a\nb\n"u8.ToArray(), current.Blob(current.Entry("HEAD", "[a].txt")!.Value.Id, 10));
        }
        finally { await files.DeleteAsync(link); }
    }

    // Both systems follow a relative link, and a newer Git marks the repository that has one.
    [Fact]
    public async Task A_linked_checkout_is_read_through_either_link_and_nothing_of_it_stays_open()
    {
        var work = Paths.FromSystem(scratch.Sub("work"));
        await Git("worktree", "add", "-q", "-b", "side", work.Text);
        await Git("config", "core.repositoryformatversion", "1");
        await Git("config", "extensions.relativeWorktrees", "true");
        await Git("gc", "-q");
        foreach (var link in new[] { $"{repo}/.git/worktrees/work", "../repo/.git/worktrees/work" })
        {
            // Git for Windows hides the file.
            File.SetAttributes(scratch.Sub("work/.git"), FileAttributes.Normal);
            await File.WriteAllTextAsync(scratch.Sub("work/.git"), $"gitdir: {link}\n", Until);
            var held = repositories.Open(work);
            var (branch, commit) = held.Head();
            Assert.Equal("side", branch);
            Assert.Equal(await Git("rev-parse", "main"), commit);
            Assert.Equal("a\nb\n"u8.ToArray(), held.Blob(held.Entry("HEAD", "[a].txt")!.Value.Id, 10));
        }
        // Windows refuses this while any file inside is open.
        Directory.Move(scratch.Sub("work"), scratch.Sub("work.trash"));
        Directory.Move(scratch.Sub("repo"), scratch.Sub("elsewhere"));
    }

    [Theory]
    [InlineData("sha256")]
    [InlineData("reftable")]
    [InlineData("replaced")]
    [InlineData("grafted")]
    [InlineData("partial")]
    [InlineData("unknown")]
    [InlineData("inside")]
    [InlineData("none")]
    public async Task What_only_Git_reads_right_is_refused_before_anything_is_answered(string kind)
    {
        var at = repo;
        async Task Extend(string name, string value)
        {
            await Git("config", "core.repositoryformatversion", "1");
            await Git("config", name, value);
        }
        switch (kind)
        {
            case "sha256" or "reftable":
                Directory.CreateDirectory(scratch.Sub(kind));
                at = Paths.FromSystem(scratch.Sub(kind));
                await git.Run(at, "init", "-q", kind == "sha256" ? "--object-format=sha256" : "--ref-format=reftable");
                break;
            case "replaced":
                await Write("more", "");
                await Commit("second");
                await Git("replace", "HEAD", "HEAD~1");
                await Git("pack-refs", "--all");
                break;
            case "grafted":
                Directory.CreateDirectory(scratch.Sub("repo/.git/info"));
                await File.WriteAllTextAsync(scratch.Sub("repo/.git/info/grafts"), await Git("rev-parse", "HEAD") + "\n", Until);
                // The checkout's own registration has no such file.
                at = Paths.FromSystem(scratch.Sub("work"));
                await Git("worktree", "add", "-q", "--detach", at.Text);
                break;
            case "partial": await Extend("extensions.partialClone", "origin"); break;
            case "unknown": await Extend("extensions.later", "true"); break;
            // Git would answer for the repository around it.
            case "inside": at = repo / "枝 dir"; break;
            case "none": at = Paths.FromSystem(scratch.Path); break;
        }
        Assert.ThrowsAny<Exception>(() => repositories.Open(at));
    }
}
