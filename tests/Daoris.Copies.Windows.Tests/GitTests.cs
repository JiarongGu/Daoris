using Daoris.Hal;
using Daoris.Hal.Git;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Passages;
using Daoris.Repositories;
using Daoris.Testing;
using Xunit;

namespace Daoris.Copies.Windows.Tests;

public sealed class GitTests
{
    sealed class OnHold : TimeProvider
    {
        public Action? Release;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Interlocked.Exchange(ref Release, null)?.Invoke();
            return System.CreateTimer(callback, state, dueTime, period);
        }
    }

    [Fact]
    public async Task A_new_project_repository_is_made_once_and_found_again_without_taking_what_it_did_not_write()
    {
        using var scratch = new Scratch("init ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var system = new SystemProcesses();
        var files = new SystemFiles();
        var span = TimeSpan.FromMinutes(2);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var by = TimeProvider.System.GetUtcNow() + span;
        var fixture = new GitFixture(system, ct, "-c", "user.name=Test", "-c", "user.email=test@example.invalid");
        var Git = fixture.Run;
        const string declaration = """{"checks":[]}""";
        try
        {
            using var store = new SqliteStore(":memory:");
            var clock = TimeProvider.System;
            await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None],
                [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
            var hal = await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, system, null, 2, span, clock, ct, new GitRepositories(new WindowsPaths()));
            var running = hal.RunAsync();
            var handle = kernel.Attach(kernel.Members[1]);
            var serving = (await CopiesService.OpenAsync(handle, root.Text, 1 << 20, span, clock, ct, fixture.Handed, new WindowsPaths().Portable)).RunAsync();
            try
            {
                var client = new CopyClient(kernel.Attach(kernel.Members[2]));
                var folder = await client.InitAsync("library", "club-site", declaration, by, ct);
                var repo = FilePath.Parse(folder);
                var shelf = repo.Parent!.Value;
                Assert.StartsWith((root / "projects").Text, shelf.Text, StringComparison.Ordinal);
                Assert.Equal("club-site", repo.Name);
                var first = await Git(repo, "rev-parse", "main");
                Assert.Equal("daoris.json", await Git(repo, "ls-tree", "-r", "--name-only", "main"));
                Assert.Equal(declaration, await Git(repo, "show", "main:daoris.json"));
                Assert.Empty(await Git(repo, "status", "--porcelain", "--untracked-files=all"));
                Assert.Empty(await Git(repo, "remote"));

                var held = await client.TakeAsync(new(folder, "notice", "main"), "notice", by, ct);
                Assert.Equal(first, held.Commit);
                await client.ReturnAsync(held.Id, by, ct);

                // Later work changes even the declaration. A restarted Copies finds the same repository and keeps it.
                await File.WriteAllTextAsync($"{repo}/daoris.json", """{"checks":["later"]}""", ct);
                await File.WriteAllTextAsync($"{repo}/page.md", "later", ct);
                await Git(repo, "add", ".");
                await Git(repo, "commit", "-m", "later");
                var later = await Git(repo, "rev-parse", "main");
                await handle.DisposeAsync();
                await serving.WaitAsync(ct);
                handle = kernel.Attach(kernel.Members[1]);
                serving = (await CopiesService.OpenAsync(handle, root.Text, 1 << 20, span, clock, ct, fixture.Handed, new WindowsPaths().Portable)).RunAsync();
                Assert.Equal(folder, await client.InitAsync("library", "club-site", declaration, by, ct));
                Assert.Equal(later, await Git(repo, "rev-parse", "main"));
                Assert.Equal("later", await File.ReadAllTextAsync($"{repo}/page.md", ct));
                var second = await client.InitAsync("Library", "club-site", declaration, by, ct);
                Assert.False(File.Exists($"{second}/page.md"));
                Assert.Single((await Git(FilePath.Parse(second), "rev-list", "main")).Split('\n'));
                await Assert.ThrowsAsync<CopyRefusedException>(() => client.InitAsync("library", "club-site", """{"other":1}""", by, ct));
                Assert.Equal(later, await Git(repo, "rev-parse", "main"));

                // A first creation interrupted before its commit continues; anything else already there is refused untouched.
                var empty = shelf / "empty";
                await files.CreateFolderAsync(empty / ".git");
                await client.InitAsync("library", "empty", declaration, by, ct);
                Assert.Equal(declaration, await Git(empty, "show", "main:daoris.json"));

                var half = shelf / "half";
                await files.CreateFolderAsync(half);
                await Git(half, "init", "-b", "main");
                await File.WriteAllTextAsync($"{half}/daoris.json", declaration, ct);
                using (File.Create($"{half}/.git/index.lock", 1, FileOptions.DeleteOnClose))
                {
                    await Assert.ThrowsAsync<CopyRefusedException>(() => client.InitAsync("library", "half", declaration, by, ct));
                    Assert.Empty(await Git(half, "for-each-ref"));
                }
                await client.InitAsync("library", "half", declaration, by, ct);
                Assert.Equal(declaration, await Git(half, "show", "main:daoris.json"));
                Assert.Single((await Git(half, "rev-list", "main")).Split('\n'));

                var other = shelf / "other";
                await files.CreateFolderAsync(other);
                await File.WriteAllTextAsync($"{other}/notes.txt", "mine", ct);
                await Assert.ThrowsAsync<CopyRefusedException>(() => client.InitAsync("library", "other", declaration, by, ct));
                await File.WriteAllTextAsync($"{half}/stray.txt", "mine", ct);
                await Git(half, "update-ref", "-d", "refs/heads/main");
                await Assert.ThrowsAsync<CopyRefusedException>(() => client.InitAsync("library", "half", declaration, by, ct));
                Assert.False(Directory.Exists($"{other}/.git"));
                Assert.Equal(["notes.txt"], Directory.GetFileSystemEntries(other.Text).Select(Path.GetFileName));
                Assert.Empty(await Git(half, "for-each-ref"));
                await Assert.ThrowsAsync<CopyRefusedException>(() => client.InitAsync("library", "../escape", declaration, by, ct));
                Assert.Equal(0, (await client.UsageAsync(by, ct)).Bytes);
            }
            finally
            {
                await handle.DisposeAsync();
                await serving.WaitAsync(span);
                await kernel.DisposeAsync();
                await running.WaitAsync(span);
            }
        }
        finally { await files.DeleteAsync(root, true).AsTask().WaitAsync(span); }
    }

    [Theory]
    [InlineData("save")]
    [InlineData("relative")]
    [InlineData("tracked")]
    [InlineData("untracked")]
    [InlineData("new folder with ignored files")]
    [InlineData("linked root")]
    [InlineData("held deletion")]
    [InlineData("partial deletion")]
    [InlineData("setup")]
    [InlineData("line endings")]
    [InlineData("another system")]
    [InlineData("submodule")]
    [InlineData("deinitialized")]
    public async Task Real_worktrees_keep_the_candidate_and_the_work_they_hold(string scenario)
    {
        using var scratch = new Scratch("git ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var repo = root / "main";
        IProcesses system = new SystemProcesses();
        if (scenario == "another system") system = Told.WritesCrlf(system, scratch.Path);
        var holds = new OnHold();
        var files = new SystemFiles(holds);
        var span = TimeSpan.FromMinutes(2);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var by = TimeProvider.System.GetUtcNow() + span;
        var fixture = new GitFixture(system, ct, "-c", "core.longpaths=true");
        var Git = fixture.Run;

        await files.CreateFolderAsync(repo);
        try
        {
            await fixture.InitAsync(repo);
            await File.WriteAllTextAsync($"{repo}/.gitattributes", "*.txt text eol=crlf\n", ct);
            await File.WriteAllTextAsync($"{repo}/.gitignore", ".env*\n", ct);
            await File.WriteAllTextAsync($"{repo}/daoris.json", """{"copies":{"carry":[".env"]}}""", ct);
            await File.WriteAllTextAsync($"{repo}/.env", "same", ct);
            var name = new string('x', 185) + ".txt";
            await File.WriteAllTextAsync($"{repo}/{name}", "base\n", ct);
            await Git(repo, "add", ".");
            await Git(repo, "commit", "-m", "base");
            using var store = new SqliteStore(":memory:");
            var clock = TimeProvider.System;
            var owner = scenario == "new folder with ignored files" ? Attrs.None.With("service", "work") : Attrs.None;
            await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, owner],
                [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
            var hal = await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, system, null, 2, span, clock, ct, new GitRepositories(new WindowsPaths()));
            var running = hal.RunAsync();
            var handle = kernel.Attach(kernel.Members[1]);
            var copies = await CopiesService.OpenAsync(handle, root.Text, 1 << 20, span, clock, ct, fixture.Handed, new WindowsPaths().Portable);
            var serving = copies.RunAsync();
            try
            {
                var caller = kernel.Attach(kernel.Members[2]);
                var client = new CopyClient(caller);
                async Task<CopyReturn> Return(string id)
                {
                    await client.ReturnAsync(id, by, ct);
                    return await client.ReturnAsync(id, by, ct);
                }
                var ask = new CopyRequest(repo.Text, "test", "main");
                if (scenario == "relative")
                {
                    var sub = repo / "sub";
                    await files.CreateFolderAsync(sub);
                    await File.WriteAllTextAsync($"{sub}/tracked", "before", ct);
                    await Git(repo, "add", "sub");
                    await Git(repo, "commit", "-m", "subdirectory");
                    await File.WriteAllTextAsync($"{sub}/tracked", "changed", ct);
                    await File.WriteAllTextAsync($"{sub}/new", "added", ct);
                    await File.WriteAllTextAsync($"{repo}/daoris.json", "outside", ct);
                    Task<CopyPage> Changes(string path) => client.BrowseAsync(new(sub.Text, null, null, null,
                        new(path, Mode: "changes")), by, ct);
                    var listed = await Changes("");
                    Assert.True(listed.Issue is null, listed.Reason ?? listed.Issue);
                    Assert.Equal(["new", "tracked"], listed.Items!.Select(i => i.Path));
                    Assert.Contains("+changed", (await Changes("tracked")).Text);
                    Assert.Contains("+added", (await Changes("new")).Text);
                    return;
                }
                if (scenario is "tracked" or "untracked")
                {
                    var path = $"{repo}/evidence";
                    var prefix = new string('x', 80000);
                    await File.WriteAllTextAsync(path, prefix + "a", ct);
                    if (scenario == "tracked") await Git(repo, "add", "evidence");
                    var modified = File.GetLastWriteTimeUtc(path);
                    Task<CopyPage> Read(long at = 0, string? stamp = null) =>
                        client.BrowseAsync(new(repo.Text, null, null, null, new("evidence", at, stamp)), by, ct);
                    var first = await Read();
                    Assert.NotNull(first.Next);
                    await File.WriteAllTextAsync(path, prefix + "b", ct);
                    File.SetLastWriteTimeUtc(path, modified);
                    Assert.Equal("changed", (await Read(first.Next.Value, first.Stamp)).Issue);
                    await File.WriteAllTextAsync(path, prefix + "a", ct);
                    File.SetLastWriteTimeUtc(path, modified.AddMinutes(1));
                    Assert.EndsWith("a", (await Read(first.Next.Value, first.Stamp)).Text);
                    var blob = await Git(repo, "hash-object", "--no-filters", "evidence");
                    Assert.Contains(blob, first.Stamp);
                    Assert.Equal(blob, GitBlob.Id(await File.ReadAllBytesAsync(path, ct)));
                    return;
                }
                if (scenario == "held deletion")
                {
                    var trash = root / "checkout.trash";
                    await files.CreateFolderAsync(trash);
                    await File.WriteAllTextAsync($"{trash}/held", "saved", ct);
                    var identity = (await files.StatAsync(trash))!.Value.Identity!;
                    using var heldFile = File.OpenRead($"{trash}/held");
                    holds.Release = heldFile.Dispose;
                    var answer = await new HalClient(caller).DeleteAsync(trash.Text, by, recursive: true, cancel: ct, identity: identity);
                    Assert.False(answer.Done);
                    Assert.True(File.Exists($"{trash}/held"));
                    return;
                }
                if (scenario == "linked root")
                {
                    Directory.CreateSymbolicLink(scratch.Sub("copies"), repo.Text);
                    Assert.Equal(0, (await client.UsageAsync(by, ct)).Bytes);
                    return;
                }
                if (scenario == "setup")
                {
                    await File.WriteAllTextAsync($"{repo}/daoris.json", """{"copies":{"setup":["git","rm","daoris.json"]}}""", ct);
                    await Git(repo, "commit", "-am", "setup changes a tracked file");
                    var tip = await Git(repo, "rev-parse", "HEAD");
                    await Assert.ThrowsAsync<CopyRefusedException>(() => client.ProofAsync(ask, tip, "changed", by, ct));
                    return;
                }
                if (scenario == "another system")
                {
                    await File.WriteAllTextAsync($"{repo}/.gitattributes", "*.txt text eol=crlf\n*.md text=auto\n", ct);
                    foreach (var file in new[] { "plain", "note.md" }) await File.WriteAllTextAsync($"{repo}/{file}", "one\ntwo\n", ct);
                    await Git(repo, "add", ".");
                    await Git(repo, "commit", "-m", "text");
                }
                var config = await File.ReadAllTextAsync($"{repo}/.git/config", ct);
                var held = await client.TakeAsync(ask, "build", by, ct);
                var work = FilePath.Parse(held.Path);
                if (scenario == "another system")
                {
                    // Git of Linux reads no drive letter and no setting of this system's Git. What it needs is in the checkout and the repository.
                    Assert.Equal($"gitdir: ../../main/.git/worktrees/{held.Id}\n", await File.ReadAllTextAsync($"{work}/.git", ct));
                    Assert.Equal($"{held.Path}/.git", (await File.ReadAllTextAsync($"{repo}/.git/worktrees/{held.Id}/gitdir", ct)).TrimEnd());
                    Assert.Equal(config, await File.ReadAllTextAsync($"{repo}/.git/config", ct));
                    foreach (var file in new[] { "plain", "note.md" })
                        Assert.Equal("one\ntwo\n", await File.ReadAllTextAsync($"{work}/{file}", ct));
                    Assert.Equal("base\r\n", await File.ReadAllTextAsync($"{work}/{name}", ct));
                    Assert.Empty(await Git(work, "status", "--porcelain"));
                    await File.WriteAllTextAsync($"{work}/plain", "one\nthree\n", ct);
                    var back = await Return(held.Id);
                    Assert.True(back.Pending is null, back.Pending);
                    Assert.Equal("one\nthree", await Git(repo, "show", $"{back.Save}:plain"));
                    Assert.False(Directory.Exists($"{repo}/.git/worktrees/{held.Id}"));
                    return;
                }
                if (scenario == "new folder with ignored files")
                {
                    await files.CreateFolderAsync(work / "fresh");
                    await File.WriteAllTextAsync($"{work}/fresh/note", "keep in save", ct);
                    await File.WriteAllTextAsync($"{work}/fresh/.env", "keep here", ct);
                    var pending = await Return(held.Id);
                    Assert.Equal(["fresh/.env"], pending.AtRisk);
                    Assert.Equal("keep here", await File.ReadAllTextAsync($"{work}/fresh/.env", ct));
                    Assert.Equal("keep in save", await Git(repo, "show", $"{pending.Save}:fresh/note"));
                    return;
                }
                if (scenario == "partial deletion")
                {
                    var aside = FilePath.Parse(held.Path + ".trash");
                    await files.MoveAsync(work, aside);
                    await File.WriteAllTextAsync($"{aside}/held", "save me", ct);
                    CopyReturn pending;
                    using (File.OpenRead($"{aside}/held"))
                    {
                        pending = await Return(held.Id);
                        Assert.NotNull(pending.Pending);
                        Assert.False(File.Exists($"{aside}/.git"));
                        Assert.True(File.Exists($"{aside}/held"));
                        Assert.Equal("save me", await Git(repo, "show", $"{pending.Save}:held"));
                        await client.UsageAsync(by, ct);
                    }
                    await handle.DisposeAsync();
                    await serving.WaitAsync(ct);
                    handle = kernel.Attach(kernel.Members[1]);
                    copies = await CopiesService.OpenAsync(handle, root.Text, 1 << 20, span, clock, ct, fixture.Handed, new WindowsPaths().Portable);
                    serving = copies.RunAsync();
                    Assert.False(Directory.Exists(aside.Text));
                    var done = await client.ReturnAsync(held.Id, by, ct);
                    Assert.Null(done.Pending);
                    Assert.Equal(pending.Save, done.Save);
                    return;
                }
                if (scenario is "submodule" or "deinitialized")
                {
                    await Git(work, "-c", "protocol.file.allow=always", "submodule", "add", repo.Text, "nested");
                    await Git(work, "commit", "-am", "nested");
                    if (scenario == "deinitialized")
                    {
                        await Git(work, "submodule", "deinit", "-f", "--", "nested");
                        var modules = $"{repo}/.git/worktrees/{held.Id}/modules";
                        Assert.True(Directory.Exists(modules));
                        Assert.Contains("modules", (await Return(held.Id)).Pending);
                        Assert.True(Directory.Exists(modules));
                        Assert.True(Directory.Exists(work.Text));
                        return;
                    }
                    await Git(work, "config", "submodule.nested.ignore", "all");
                    await File.WriteAllTextAsync($"{work}/nested/unique", "edit", ct);
                    Assert.Empty(await Git(work, "status", "--porcelain"));
                    Assert.NotNull((await Return(held.Id)).Pending);
                    Assert.Equal("edit", await File.ReadAllTextAsync($"{work}/nested/unique", ct));
                    return;
                }
                if (scenario == "line endings")
                {
                    // Git for Windows' own default: a file with bare line feeds draws a warning from every scan, on a clean exit.
                    await Git(repo, "config", "core.autocrlf", "true");
                    await File.WriteAllTextAsync($"{work}/plain", "one\ntwo\n", ct);
                    await Git(work, "add", "plain");
                    await Git(work, "commit", "-m", "plain");
                    await File.WriteAllTextAsync($"{work}/plain", "one\nthree\n", ct);
                    await Git(work, "mv", name, "moved.txt");
                    await File.WriteAllTextAsync($"{work}/new file", "new\n", ct);
                    var source = ask with { Branch = held.Branch! };
                    var left = (await client.CandidateAsync(source, "main", "left", by, ct, held.Id)).Left!;
                    Assert.Equal((null, false), (left.Elsewhere, left.Empty));
                    Assert.Equal(["moved.txt", "plain"], left.Changed.Order());
                    Assert.Equal(["new file"], left.Untracked);
                    var page = await client.BrowseAsync(new(held.Path, held.Id, null, "main", new("plain", Mode: "changes")), by, ct);
                    Assert.Contains("+three", page.Text);
                    var kept = await Return(held.Id);
                    Assert.Null(kept.Pending);
                    Assert.Equal("one\nthree", await Git(repo, "show", $"{kept.Save}:plain"));
                    return;
                }
                Assert.NotNull(held.Branch);
                Assert.Equal("daoris/test", await Git(work, "branch", "--show-current"));
                Assert.Equal("base\r\n", await File.ReadAllTextAsync($"{work}/{name}", ct));
                Assert.Equal("same", await File.ReadAllTextAsync($"{work}/.env", ct));
                await File.WriteAllTextAsync($"{work}/{name}", "candidate\r\n", ct);
                await Git(work, "commit", "-am", "change");
                var candidate = await Git(work, "rev-parse", "HEAD");
                await File.WriteAllTextAsync($"{repo}/daoris.json", "uncommitted", ct);
                var pinned = await client.CandidateAsync(ask with { Branch = held.Branch }, "main", "submit", by, ct);
                Assert.Equal((candidate, await Git(work, "rev-parse", "HEAD^{tree}"), await Git(repo, "rev-parse", "main")),
                    (pinned.Commit, pinned.Tree, pinned.Head));
                Assert.Equal(await Git(repo, "show", "main:daoris.json"), pinned.Declaration);
                await Git(repo, "restore", "--", "daoris.json");
                await File.WriteAllTextAsync($"{work}/{name}", "index\r\n", ct);
                await Git(work, "add", name);
                await File.WriteAllTextAsync($"{work}/{name}", "disk\r\n", ct);
                await File.WriteAllTextAsync($"{work}/new file", "untracked", ct);
                Task<CopyPage> Browse(string path, string mode) =>
                    client.BrowseAsync(new(held.Path, held.Id, null, "main", new(path, Mode: mode)), by, ct);
                var changes = await Browse("", "changes");
                Assert.Null(changes.Issue);
                Assert.Equal((held.Commit, candidate), (changes.Base, changes.Candidate));
                Assert.Contains(changes.Items!, i => i.Untracked && i.Path == "new file" && i.Added is null);
                Assert.Contains(changes.Items!, i => i.Path == name && (i.Added, i.Removed) == (1, 1));
                Assert.Contains("+disk", (await Browse(name, "changes")).Text);
                Assert.Contains("+candidate", (await Browse(name, "committed")).Text);
                Assert.Contains("+untracked", (await Browse("new file", "changes")).Text);
                var proof = await client.ProofAsync(ask with { Branch = held.Branch }, candidate, "check", by, ct);
                var detached = await client.BrowseAsync(new(proof.Path, proof.Id, null, "main", new(name, Mode: "committed")), by, ct);
                Assert.Contains("+candidate", detached.Text);
                Assert.Empty(await Git(FilePath.Parse(proof.Path), "branch", "--show-current"));
                Assert.Equal("candidate\r\n", await File.ReadAllTextAsync($"{proof.Path}/{name}", ct));
                Assert.Null((await Return(proof.Id)).Pending);
                Assert.Equal(candidate, await Git(repo, "rev-parse", held.Branch));

                using var writer = File.Open($"{work}/new file", FileMode.Append, FileAccess.Write, FileShare.Read);
                holds.Release = () =>
                {
                    writer.Write(" during hold"u8);
                    writer.Dispose();
                };
                var returned = await Return(held.Id);
                Assert.Null(returned.Pending);
                Assert.Equal("untracked during hold", await Git(repo, "show", $"{returned.Save}:new file"));
                Assert.StartsWith($"refs/daoris/saves/{held.Id}/", returned.Save);
                Assert.Equal("disk", await Git(repo, "show", $"{returned.Save}:{name}"));
                Assert.Equal("index", await Git(repo, "show", $"{returned.Save}^2:{name}"));
                Assert.Equal(candidate, await Git(repo, "rev-parse", $"{returned.Save}^"));
                Assert.Equal(candidate, await Git(repo, "rev-parse", held.Branch));
                Assert.Single((await Git(repo, "worktree", "list", "--porcelain")).Split('\n'), row => row.StartsWith("worktree "));
                Assert.False(Directory.Exists(work.Text) || Directory.Exists(proof.Path));
                Assert.Equal(0, (await client.UsageAsync(by, ct)).Bytes);
            }
            finally
            {
                await handle.DisposeAsync();
                await serving.WaitAsync(span);
                await kernel.DisposeAsync();
                await running.WaitAsync(span);
            }
        }
        finally { await files.DeleteAsync(root, true).AsTask().WaitAsync(span); }
    }
}
