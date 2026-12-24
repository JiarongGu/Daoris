using System.Collections.Concurrent;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Git.Tests;

/// <summary>The package alone, over repositories laid out here file by file as Git documents them, so neither Git nor the library is its own witness.</summary>
public sealed class LocalRepositoryTests : IDisposable
{
    // Each names a program that is not there: a call that ran one would fail.
    const string Config = "[core]\n\trepositoryformatversion = 0\n\tautocrlf = true\n[filter \"gone\"]\n\tclean = gone\n\tsmudge = gone\n\trequired = true\n" +
        "[diff \"gone\"]\n\tcommand = gone\n\ttextconv = gone\n";
    const string Later = "[core]\n\trepositoryformatversion = 1\n[extensions]\n\t";
    const string Absent = "1111111111111111111111111111111111111111";
    const string Other = "2222222222222222222222222222222222222222";
    const string By = "枝 <a@example.invalid> 1767337445 -0330";
    static readonly DateTimeOffset At = new(2026, 1, 2, 3, 34, 5, new TimeSpan(-3, -30, 0));

    readonly Scratch scratch = new("git ");
    readonly GitRepositories repositories = new(new MemoryPaths());
    readonly IRepository held;

    // No Git is to be found from this process.
    static LocalRepositoryTests() => Environment.SetEnvironmentVariable("PATH", "");

    public LocalRepositoryTests()
    {
        held = Lay("repo");
        Write("repo/.gitattributes", "* text eol=crlf filter=gone diff=gone\n");
    }

    public void Dispose()
    {
        // Objects are marked read-only, and Windows deletes no such file.
        foreach (var file in Directory.GetFiles(scratch.Path, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        scratch.Dispose();
    }

    FilePath Folder(string name) => FilePath.Parse(scratch.Sub(name).Replace('\\', '/'));

    void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(scratch.Sub(path))!);
        File.WriteAllText(scratch.Sub(path), text);
    }

    IRepository Lay(string name)
    {
        Write($"{name}/.git/HEAD", "ref: refs/heads/main\n");
        Write($"{name}/.git/config", Config);
        foreach (var folder in new[] { "objects", "refs" }) Directory.CreateDirectory(scratch.Sub($"{name}/.git/{folder}"));
        return repositories.Open(Folder(name));
    }

    // A checkout beside the repository, registered there on the branch `side`, by the link given.
    IRepository Linked(string link)
    {
        Write("repo/.git/worktrees/w/HEAD", "ref: refs/heads/side\n");
        Write("repo/.git/worktrees/w/commondir", "../..\n");
        Write("repo/.git/worktrees/w/gitdir", $"{Folder("work")}/.git\n");
        Write("work/.git", $"gitdir: {link}\n");
        return repositories.Open(Folder("work"));
    }

    static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    static byte[] Whole(string kind, byte[] content) => [.. Bytes($"{kind} {content.Length}\0"), .. content];

    static string Id(string kind, byte[] content) => Convert.ToHexStringLower(SHA1.HashData(Whole(kind, content)));

    static byte[] Listing(params (string Mode, byte[] Name, string Id)[] entries) =>
        [.. entries.SelectMany(e => (byte[])[.. Bytes(e.Mode + " "), .. e.Name, 0, .. Convert.FromHexString(e.Id)])];

    string Keep(string repository, string kind, byte[] content)
    {
        var id = Id(kind, content);
        Directory.CreateDirectory(scratch.Sub($"{repository}/.git/objects/{id[..2]}"));
        using var file = new ZLibStream(File.Create(scratch.Sub($"{repository}/.git/objects/{id[..2]}/{id[2..]}")), CompressionLevel.Fastest);
        file.Write(Whole(kind, content));
        return id;
    }

    string Tree(params (string Path, string Text)[] files) => held.AddTree(null, [.. files.Select(f => (f.Path, "100644", held.AddBlob(Bytes(f.Text))))]);

    string Commit(string tree, params string[] parents) => held.AddCommit(tree, parents, "x", ("枝", "a@example.invalid", At));

    [Fact]
    public void What_is_added_is_the_object_Git_defines_and_reads_back_whole()
    {
        byte[] bytes = [0, 13, 10, 0xE9, 10];
        var blob = held.AddBlob(bytes);
        Assert.Equal(Id("blob", bytes), blob);
        Assert.Equal(bytes, held.Blob(blob, bytes.Length));
        Assert.Null(held.Blob(blob, bytes.Length - 1));
        Assert.Empty(held.Blob(held.AddBlob(default), 0)!);

        // A folder sorts as if its name ended in a slash, and a module's commit is in no store here.
        var tree = held.AddTree(null, [("枝", "160000", Absent), ("b0", "120000", blob), ("b/c", "100755", blob), ("b.txt", "100644", blob)]);
        var inner = Id("tree", Listing(("100755", Bytes("c"), blob)));
        Assert.Equal(Id("tree", Listing(("100644", Bytes("b.txt"), blob), ("40000", Bytes("b"), inner), ("120000", Bytes("b0"), blob),
            ("160000", Bytes("枝"), Absent))), tree);
        Assert.Equal([("b.txt", "100644", blob), ("b/c", "100755", blob), ("b0", "120000", blob), ("枝", "160000", Absent)], held.Files(tree, 4, default));
        Assert.Null(held.Files(tree, 3, default));
        Assert.Equal(("b", "040000", inner), held.Entry(tree, "b"));
        Assert.Null(held.Entry(tree, "b/d"));
        // Git keeps no empty folder.
        Assert.Equal(held.AddTree(null, [("b.txt", "100644", blob)]), held.AddTree(tree, [("b/c", null, null), ("b0", null, null), ("枝", null, null)]));

        var (one, two) = (Commit(tree), Commit(inner));
        var both = held.AddCommit(tree, [one, two], "Subject 枝\n\nBody", ("枝", "a@example.invalid", At));
        Assert.Equal(Id("commit", Bytes($"tree {tree}\nparent {one}\nparent {two}\nauthor {By}\ncommitter {By}\n\nSubject 枝\n\nBody\n")), both);
        Assert.Equal(tree, held.Tree(both));
    }

    [Fact]
    public void Each_kind_of_reference_is_read_as_it_stands_at_the_call()
    {
        Assert.Equal(("main", null), held.Head());
        Assert.Empty(held.References("refs"));
        var (first, second) = (Commit(Tree(("a", "1"))), Commit(Tree(("a", "2"))));
        var tag = Keep("repo", "tag", Bytes($"object {first}\ntype commit\ntag v1\ntagger {By}\n\nx\n"));
        Write("repo/.git/packed-refs", "# pack-refs with: peeled fully-peeled sorted \n" +
            $"{first} refs/heads/deep/枝\n{first} refs/heads/main\n{tag} refs/tags/v1\n^{first}\n");
        Assert.Equal(("main", first), held.Head());
        // One in a file of its own stands before a packed one.
        Write("repo/.git/refs/heads/main", second + "\n");
        Assert.Equal(("main", second), held.Head());
        Write("repo/.git/refs/remotes/origin/main", second + "\n");
        Write("repo/.git/refs/remotes/origin/HEAD", "ref: refs/remotes/origin/main\n");

        Assert.Equal(["refs/heads/deep/枝", "refs/heads/main", "refs/remotes/origin/HEAD", "refs/remotes/origin/main", "refs/tags/v1"],
            held.References("refs"));
        Assert.Equal(["refs/heads/deep/枝"], held.References("refs/heads/deep"));
        Assert.Equal(["refs/heads/main"], held.References("refs/heads/main"));
        Assert.Empty(held.References("refs/heads/dee"));
        Assert.Equal(first, held.Commit("refs/heads/deep/枝"));
        Assert.Equal(second, held.Commit("refs/remotes/origin/HEAD"));
        // The id there is the tag's own.
        Assert.ThrowsAny<Exception>(() => held.Commit("refs/tags/v1"));
        File.Delete(scratch.Sub("repo/.git/refs/remotes/origin/main"));
        Assert.ThrowsAny<Exception>(() => held.Commit("refs/remotes/origin/HEAD"));
        Assert.Empty(held.References("refs/remotes/origin"));
        Assert.Empty(held.References("refs/remotes/origin/HEAD"));

        Write("repo/.git/HEAD", "ref: refs/heads/deep/枝\n");
        Assert.Equal(("deep/枝", first), held.Head());
        Write("repo/.git/HEAD", second + "\n");
        Assert.Equal((null, second), held.Head());

        Assert.DoesNotContain("core.eol", held.LocalKeys());
        Write("repo/.git/config", Config + "[Core]\n\tEOL = lf\n");
        Assert.Contains("core.eol", held.LocalKeys());
    }

    [Fact]
    public void Packed_and_packed_again_while_it_is_held_it_reads_the_same_and_keeps_no_file()
    {
        var lines = string.Concat(Enumerable.Range(0, 500).Select(n => $"line {n}\n"));
        var first = Commit(Tree(("a", lines), ("b/c", "x")));
        var second = Commit(Tree(("a", lines + "more\n"), ("b/c", "x")), first);
        Write("repo/.git/packed-refs", $"{second} refs/heads/main\n");
        object?[] Read() => [held.Head(), held.MergeBase(second, first), .. held.Files(second, 9, default)!, .. held.Changes(first, second, true, default),
            Encoding.UTF8.GetString(held.Blob(held.Entry("HEAD", "a")!.Value.Id, 1 << 20)!)];
        var loose = Read();
        foreach (var round in new[] { "1", "2" })
        {
            held.AddBlob(Bytes(round));
            var before = Directory.GetFiles(scratch.Sub("repo/.git/objects"), "*", SearchOption.AllDirectories);
            using (var library = new LibGit2Sharp.Repository(scratch.Sub("repo")))
                library.ObjectDatabase.Pack(new(Directory.CreateDirectory(scratch.Sub("repo/.git/objects/pack")).FullName));
            // Windows lets go of no file that is still mapped.
            foreach (var file in before)
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }
            Assert.Equal([".idx", ".pack"],
                Directory.GetFiles(scratch.Sub("repo/.git/objects"), "*", SearchOption.AllDirectories).Select(Path.GetExtension).Order());
            Assert.Equal(loose, Read());
        }
        Directory.Move(scratch.Sub("repo"), scratch.Sub("moved"));
    }

    [Fact]
    public void History_goes_on_into_a_borrowed_store_and_ends_where_a_shallow_one_does()
    {
        var first = Commit(Tree(("a", "1")));
        var (left, right, alone) = (Commit(Tree(("a", "2")), first), Commit(Tree(("a", "3")), first), Commit(Tree(("a", "4"))));
        var borrower = Lay("borrower");
        Write("borrower/.git/objects/info/alternates", $"{Folder("repo")}/.git/objects\n");
        foreach (var at in new[] { held, borrower })
        {
            Assert.Equal(first, at.MergeBase(left, right));
            Assert.Null(at.MergeBase(left, alone));
            Assert.True(at.IsAncestor(first, left) && at.IsAncestor(left, left));
            Assert.False(at.IsAncestor(left, first) || at.IsAncestor(left, right));
        }
        var own = borrower.AddBlob(Bytes("own"));
        Assert.ThrowsAny<Exception>(() => held.Blob(own, 9));

        var shallow = Lay("shallow");
        string Tip(string tree) => Keep("shallow", "commit", Bytes($"tree {tree}\nparent {first}\nauthor {By}\ncommitter {By}\n\nx\n"));
        var (one, two) = (Tip(Absent), Tip(Other));
        Assert.ThrowsAny<Exception>(() => shallow.MergeBase(one, two));
        Write("shallow/.git/shallow", $"{one}\n{two}\n");
        Assert.Null(shallow.MergeBase(one, two));
        Assert.False(shallow.IsAncestor(one, two));
    }

    [Fact]
    public void A_linked_checkout_has_its_own_HEAD_and_shares_the_rest_by_either_spelling_of_its_link()
    {
        var first = Commit(Tree(("a", "1")));
        Write("repo/.git/refs/heads/side", first + "\n");
        foreach (var link in new[] { $"{Folder("repo")}/.git/worktrees/w", "../repo/.git/worktrees/w" })
        {
            // A newer Git marks the repository that has a relative one.
            if (link.StartsWith('.')) Write("repo/.git/config", Later + "relativeworktrees = true\n");
            var work = Linked(link);
            Assert.Equal(("side", first), work.Head());
            Assert.Equal(["refs/heads/side"], work.References("refs"));
            Assert.Equal(Bytes(link), held.Blob(work.AddBlob(Bytes(link)), 999));
        }
        Assert.Equal(("main", null), held.Head());
        Write("repo/.git/info/grafts", first + "\n");
        Assert.ThrowsAny<Exception>(() => repositories.Open(Folder("work")));
        File.Delete(scratch.Sub("repo/.git/info/grafts"));
        repositories.Open(Folder("work"));
        // As the other system may have written it.
        Write("work/.git", "gitdir: /mnt/none/repo/.git/worktrees/w\n");
        Assert.ThrowsAny<Exception>(() => repositories.Open(Folder("work")));
    }

    [Theory]
    [InlineData("config", Later + "objectformat = sha256\n")]
    [InlineData("config", Later + "refstorage = reftable\n")]
    [InlineData("config", Later + "partialclone = origin\n")]
    [InlineData("config", Later + "later = true\n")]
    [InlineData("config", "[core]\n\trepositoryformatversion = 2\n")]
    [InlineData("refs/replace/" + Absent, Other + "\n")]
    [InlineData("packed-refs", Other + " refs/replace/" + Absent + "\n")]
    [InlineData("info/grafts", Absent + "\n")]
    public void What_only_Git_reads_right_is_refused_at_the_opening(string file, string text)
    {
        Write("repo/.git/" + file, text);
        Assert.ThrowsAny<Exception>(() => repositories.Open(Folder("repo")));
    }

    [Fact]
    public void Only_the_folder_named_is_looked_in()
    {
        Directory.CreateDirectory(scratch.Sub("repo/inside"));
        Assert.ThrowsAny<Exception>(() => repositories.Open(Folder("repo/inside")));
        Assert.ThrowsAny<Exception>(() => repositories.Open(Folder("none")));
    }

    [Fact]
    public void A_comparison_counts_every_kind_of_change_and_shows_the_one_path_named()
    {
        string text = held.AddBlob(Bytes("one\ntwo\n")), other = held.AddBlob(Bytes("one\n2\nthree\n"));
        string picture = held.AddBlob(Bytes("a\0b")), later = held.AddBlob(Bytes("a\0c"));
        var before = held.AddTree(null, [("[a] b", "100644", text), ("a b", "100644", text), ("from", "100644", text), ("mode", "100644", text),
            ("module", "160000", Absent), ("picture", "100644", picture), ("place", "100644", text), ("same", "100644", text)]);
        var after = held.AddTree(null, [("[a] b", "100644", other), ("a b", "100644", other), ("mode", "100755", text), ("module", "160000", Other),
            ("picture", "100644", later), ("place/in", "100644", text), ("same", "100644", text), ("to", "100644", text)]);
        (string Path, int?, int?)[] counted = [("[a] b", 2, 1), ("a b", 2, 1), ("from", 0, 2), ("mode", 0, 0), ("module", 1, 1), ("picture", null, null),
            ("place", 0, 2), ("place/in", 2, 0), ("to", 2, 0)];
        Assert.Equal(counted, held.Changes(before, after, true, default));
        Assert.Equal(counted.Select(c => (c.Path, default(int?), default(int?))), held.Changes(before, after, false, default));

        string Patch(string path) => Encoding.UTF8.GetString(held.Patch(before, after, path));
        // Git ends a name with a space in it with a tab.
        Assert.Equal($"diff --git a/[a] b b/[a] b\nindex {text[..7]}..{other[..7]} 100644\n--- a/[a] b\t\n+++ b/[a] b\t\n" +
            "@@ -1,2 +1,3 @@\n one\n-two\n+2\n+three\n", Patch("[a] b"));
        Assert.Equal("diff --git a/mode b/mode\nold mode 100644\nnew mode 100755\n", Patch("mode"));
        Assert.EndsWith($"\n-Subproject commit {Absent}\n+Subproject commit {Other}\n", Patch("module"));
        Assert.EndsWith("\nBinary files a/picture and b/picture differ\n", Patch("picture"));
        Assert.Empty(Patch("same"));
    }

    [Fact]
    public void What_it_cannot_tell_as_Git_does_is_refused_and_never_told_otherwise()
    {
        byte[] name = [(byte)'c', 0xE9], line = [0xE9, (byte)'\n'];
        var (none, blob) = (held.AddTree(null, []), held.AddBlob(line));
        var named = Keep("repo", "tree", Listing(("100644", name, blob)));
        Assert.ThrowsAny<Exception>(() => held.Files(named, 9, default));
        Assert.ThrowsAny<Exception>(() => held.Changes(none, named, false, default));
        var written = held.AddTree(null, [("a", "100644", blob)]);
        Assert.Equal([("a", 1, 0)], held.Changes(none, written, true, default));
        Assert.ThrowsAny<Exception>(() => held.Patch(none, written, "a"));

        Assert.ThrowsAny<Exception>(() => held.Tree(written[..10]));
        Assert.ThrowsAny<Exception>(() => held.Blob(Absent, 9));
        Assert.ThrowsAny<Exception>(() => held.AddTree(null, [("a", "100644", Absent)]));
        foreach (var path in new[] { "../a", ".git/config", "a//b", "/a" })
            Assert.ThrowsAny<Exception>(() => held.AddTree(null, [(path, "100644", blob)]));
    }

    [Fact]
    public void A_comparison_too_large_or_called_off_gives_no_part_of_itself()
    {
        var large = held.AddBlob(new byte[1 << 20]);
        var (none, many) = (held.AddTree(null, []), held.AddTree(null, [.. Enumerable.Range(0, 65).Select(n => ($"d/{n}", "100644", large))]));
        Assert.Equal(65, held.Changes(none, many, false, default).Count);
        Assert.ThrowsAny<Exception>(() => held.Changes(none, many, true, default));
        Assert.ThrowsAny<Exception>(() => held.Patch(none, many, "d"));
        Assert.NotEmpty(held.Patch(none, many, "d/0"));
        Assert.ThrowsAny<OperationCanceledException>(() => held.Files(many, 99, new(true)));
        Assert.ThrowsAny<OperationCanceledException>(() => held.Changes(none, many, true, new(true)));
    }

    [Fact]
    public void A_change_of_file_kind_needs_the_runtime_for_its_two_sided_patch_and_counts()
    {
        var file = Tree(("a", "first\nsecond\n"));
        var link = held.AddTree(null, [("a", "120000", held.AddBlob(Bytes("target")))]);
        Assert.Throws<NotSupportedException>(() => held.Patch(file, link, "a"));
        Assert.Throws<NotSupportedException>(() => held.Changes(link, file, true, default));
    }

    [Fact]
    public void Adding_a_file_cannot_silently_destroy_a_subtree_or_a_parent_file()
    {
        var basis = Tree(("a/b", "keep"), ("file", "keep too"));
        var id = held.AddBlob(Bytes("replacement"));
        Assert.Throws<NotSupportedException>(() => held.AddTree(basis, [("a", "100644", id)]));
        Assert.Throws<NotSupportedException>(() => held.AddTree(basis, [("file/child", "100644", id)]));
    }

    [Fact]
    public void Worktree_configuration_must_not_be_silently_ignored()
    {
        Write("repo/.git/config", Later + "worktreeConfig = true\n");
        Write("repo/.git/config.worktree", "[core]\n\teol = lf\n");
        Assert.Throws<NotSupportedException>(() => held.LocalKeys());
    }

    [Fact]
    public void Many_calls_at_once_each_get_their_own_answer_and_write_only_objects()
    {
        Write("repo/a", "a\n");
        string[] Rest() => [.. Directory.GetFiles(scratch.Path, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(scratch.Path, f).Replace('\\', '/').StartsWith("repo/.git/objects/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(f => $"{f} {File.GetLastWriteTimeUtc(f):O} {File.ReadAllText(f)}")];
        var rest = Rest();
        var shared = Tree(("a", "a\n"), ("b/c", "c"));
        Parallel.For(0, 32, new ParallelOptions { MaxDegreeOfParallelism = 8 }, n =>
        {
            var tree = held.AddTree(shared, [("own", "100644", held.AddBlob(Bytes($"{n}")))]);
            Assert.Equal(3, held.Files(held.AddCommit(tree, [], $"{n}", ("a", "a@example.invalid", At)), 9, default)!.Count);
            Assert.Equal([("own", 1, 0)], held.Changes(shared, tree, true, default));
        });
        Assert.Equal(rest, Rest());
    }

    // On Windows a call that puts an object in place shuts out the others that open it, and the library waits a second for each and can give up.
    [Fact]
    public void The_same_object_added_at_once_through_two_checkouts_is_there_for_every_call()
    {
        IRepository[] both = [held, Linked("../repo/.git/worktrees/w")];
        var faults = new ConcurrentQueue<Exception>();
        using var gate = new Barrier(8);
        var adding = Enumerable.Range(0, 8).Select(t => new Thread(() =>
        {
            for (var n = 0; n < 30; n++)
            {
                gate.SignalAndWait();
                try { Assert.Equal(Bytes($"{n}"), both[t % 2].Blob(both[t % 2].AddBlob(Bytes($"{n}")), 9)); }
                catch (Exception fault) { faults.Enqueue(fault); }
            }
        })).ToArray();
        foreach (var thread in adding) thread.Start();
        foreach (var thread in adding) thread.Join();
        Assert.Empty(faults);
    }

    [Fact]
    public void It_needs_its_contract_and_the_library_alone_and_has_no_way_to_start_a_program()
    {
        var (all, own) = (new HashSet<string>(), new List<string>());
        void Follow(Assembly assembly)
        {
            own.Add(assembly.GetName().Name!);
            foreach (var next in assembly.GetReferencedAssemblies())
                if (all.Add(next.Name!) && !next.Name!.StartsWith("System.", StringComparison.Ordinal)) Follow(Assembly.Load(next));
        }
        Follow(typeof(GitRepositories).Assembly);
        Assert.Equal(["Daoris.Hal", "Daoris.Hal.Git", "LibGit2Sharp"], own.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("System.Diagnostics.Process", all);
    }
}
