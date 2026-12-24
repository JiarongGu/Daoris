using System.Collections.Concurrent;
using Daoris.Hal;
using Daoris.Hal.Git;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Repositories;
using Daoris.Testing;
using Xunit;
using Xunit.Abstractions;

namespace Daoris.Copies.Windows.Tests;

public sealed class LibraryTests(ITestOutputHelper output)
{
    // The Git commands Daoris itself started. The test's own go to the system past this.
    sealed class Seen(IProcesses system) : IProcesses
    {
        readonly ConcurrentQueue<string> commands = new();

        public IReadOnlyDictionary<string, string> RequiredEnvironment => system.RequiredEnvironment;
        public StringComparison VariableNames => system.VariableNames;
        public IGroup OpenGroup() => system.OpenGroup();

        public StartResult Start(StartSpec spec)
        {
            var args = spec.Arguments.ToList();
            while (args is ["-c", _, ..]) args.RemoveRange(0, 2);
            args.RemoveAll(a => a is "--literal-pathspecs" or "--no-optional-locks");
            commands.Enqueue(args[0] is "worktree" or "stash" or "submodule" ? $"{args[0]} {args[1]}" : args[0]);
            return system.Start(spec);
        }

        public string[] Take()
        {
            var taken = commands.ToArray();
            commands.Clear();
            return taken;
        }
    }

    // Never started where the library reads the repository.
    static readonly string[] Library = ["rev-parse", "for-each-ref", "merge-base", "ls-tree", "cat-file", "config", "check-ref-format", "show-ref", "hash-object", "write-tree", "commit-tree", "symbolic-ref"];

    // The package in a host of its own, with no Copies: the same answer from the library and from Git, also where Git's short name for a branch is another.
    [Fact]
    public async Task Where_a_checkout_stands_is_the_same_from_the_library_and_from_Git()
    {
        using var scratch = new Scratch("stands ");
        var paths = new WindowsPaths();
        var repo = paths.FromSystem(scratch.Path) / "main";
        var span = TimeSpan.FromMinutes(1);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var system = new SystemProcesses();
        var fixture = new GitFixture(system, ct);
        await new SystemFiles().CreateFolderAsync(repo);
        await fixture.InitAsync(repo);
        async Task<(string? Branch, string? Commit)> Stands(FilePath at, bool library)
        {
            await using var bus = Microkernel.Open(new SqliteStore(":memory:"), TimeProvider.System, new([Attrs.None, Attrs.None], [new(0, Effect.Allow, new("*", []))]),
                TimeSpan.FromMilliseconds(100), span);
            var seen = new Seen(system);
            _ = (await HalService.OpenAsync(bus.Attach(bus.Members[0]), new SystemFiles(), seen, null, 2, span, TimeProvider.System, ct,
                library ? new GitRepositories(paths) : null)).RunAsync();
            var handle = bus.Attach(bus.Members[1]);
            var writes = new RecordWrites(handle, TimeProvider.System, span, TimeSpan.FromMilliseconds(100));
            var repositories = new RepositoryCalls(new(new(writes, async until =>
            {
                var read = (await handle.ReadAsync(until))!;
                await handle.Acknowledge(read.Receipt);
                return read.Message.Message;
            }), fixture.Handed));
            var stands = await repositories.AskAsync(at.Text, r => r.HeadAsync(ct), ct);
            Assert.True(await repositories.OwnsAsync(at.Text, ct));
            repositories.Release();
            Assert.Equal(library, seen.Take().Length == 0);
            return stands;
        }
        async Task Both(string? branch, string? commit, string at = "main")
        {
            Assert.Equal((branch, commit), await Stands(repo.Parent!.Value / at, true));
            Assert.Equal((branch, commit), await Stands(repo.Parent!.Value / at, false));
        }
        await Both("main", null);
        await fixture.Run(repo, "commit", "--allow-empty", "-m", "first");
        var first = await fixture.Run(repo, "rev-parse", "HEAD");
        await fixture.Run(repo, "tag", "main");
        await Both("main", first);
        // A linked checkout stands somewhere of its own.
        await fixture.Run(repo, "worktree", "add", "-q", "-b", "side", (repo.Parent!.Value / "desk").Text);
        await fixture.Run(repo, "checkout", "--detach", "--quiet");
        await Both(null, first);
        await Both("side", first, "desk");
    }

    // One task from its checkout to its line, with the library and with Git alone. Both give the same answers.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Work_goes_from_its_checkout_to_its_line_and_what_only_looks_at_commits_starts_no_Git(bool library)
    {
        using var scratch = new Scratch("tandem ");
        var paths = new WindowsPaths();
        var root = paths.FromSystem(scratch.Path);
        var repo = root / "main";
        var system = new SystemProcesses();
        var seen = new Seen(system);
        var files = new SystemFiles();
        var span = TimeSpan.FromMinutes(2);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var by = DateTimeOffset.UtcNow + span;
        var fixture = new GitFixture(system, ct);
        var Git = fixture.Run;
        async Task<string> Commit(FilePath folder, string file, string text)
        {
            await File.WriteAllTextAsync($"{folder}/{file}", text, ct);
            await Git(folder, "add", ".");
            await Git(folder, "commit", "-m", file);
            return await Git(folder, "rev-parse", "HEAD");
        }
        await files.CreateFolderAsync(repo);
        await fixture.InitAsync(repo);
        await File.WriteAllTextAsync($"{repo}/daoris.json", "{}", ct);
        await Commit(repo, "report.g", "base\n");
        var first = await Commit(repo, "枝 page.md", "one\ntwo\n");
        using var store = new SqliteStore(":memory:");
        var clock = TimeProvider.System;
        await using var bus = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None.With("service", "work"),
            Attrs.None.With("service", "delivery")], [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
        Handle Member(int i) => bus.Attach(bus.Members[i]);
        var hal = (await HalService.OpenAsync(Member(0), files, seen, null, 2, span, clock, ct, library ? new GitRepositories(paths) : null)).RunAsync();
        var service = Member(1);
        var copies = (await CopiesService.OpenAsync(service, root.Text, 1 << 20, span, clock, ct, fixture.Handed, paths.Portable)).RunAsync();
        var total = 0;
        string[] Started(string step)
        {
            var commands = seen.Take();
            total += commands.Length;
            output.WriteLine($"{(library ? "library" : "git")} | {step} | {commands.Length} | {string.Join(", ", commands)}");
            if (library) Assert.Empty(commands.Intersect(Library));
            return commands;
        }
        // A step that only looks at commits, or adds objects no reference has yet.
        void Looked(string step)
        {
            var commands = Started(step);
            if (library) Assert.Empty(commands);
            else Assert.NotEmpty(commands);
        }
        try
        {
            var work = new CopyClient(Member(2));
            var delivery = new CopyClient(Member(3));
            Started("start");
            var ask = new CopyRequest(repo.Text, "1", "main");
            var held = await work.TakeAsync(ask, "one", by, ct);
            Started("take");
            Assert.Equal(first, held.Commit);

            var task = FilePath.Parse(held.Path);
            await File.WriteAllTextAsync($"{task}/枝 page.md", "one\nTWO\n", ct);
            Task<CopyPage> Browse(string path, string mode) => work.BrowseAsync(new(held.Path, held.Id, null, "main", new(path, Mode: mode)), by, ct);
            Assert.Contains("+TWO", (await Browse("枝 page.md", "changes")).Text);
            Started("read what is not committed");
            await Commit(task, "report.g", "task\n");
            var tip = await Commit(task, "new.md", "new\n");

            var candidate = await work.CandidateAsync(ask with { Branch = held.Branch! }, "main", "submit", by, ct);
            Assert.Equal((tip, first, "{}"), (candidate.Commit, candidate.Head, candidate.Declaration));
            Looked("submit a candidate");
            var listed = await Browse("", "committed");
            Assert.Equal([("new.md", 1, 0), ("report.g", 1, 1), ("枝 page.md", 1, 1)],
                listed.Items!.Select(i => (i.Path, i.Added!.Value, i.Removed!.Value)));
            Looked("list what is committed");
            var page = await Browse("枝 page.md", "committed");
            Assert.StartsWith("diff --git \"a/\\346\\236\\235 page.md\" \"b/\\346\\236\\235 page.md\"\nindex 814f4a4..", page.Text);
            Assert.EndsWith("\n--- \"a/\\346\\236\\235 page.md\"\t\n+++ \"b/\\346\\236\\235 page.md\"\t\n@@ -1,2 +1,2 @@\n one\n-two\n+TWO\n", page.Text);
            Looked("read a committed change");
            Assert.Equal("one\nTWO\n", (await Browse("枝 page.md", "file")).Text);
            Looked("read a file of a checkout");

            var line = await Commit(repo, "report.g", "line\n");
            var ready = await delivery.PrepareAsync(held.Id, tip, line, new(["*.g"], []), "plan", by, ct);
            Assert.True(ready.State == "ready", ready.Reason);
            Started("prepare a landing");
            Assert.Equal("line", await Git(repo, "show", $"{ready.Commit}:report.g"));
            Assert.Equal("one\nTWO", await Git(repo, "show", $"{ready.Commit}:枝 page.md"));
            Assert.Equal($"{tip} {line}", await Git(repo, "show", "-s", "--format=%P", ready.Commit));
            Assert.Equal(ready.Commit, await Git(repo, "rev-parse", held.Branch!));

            await Git(repo, "merge", "--ff-only", ready.Commit);
            Assert.Equal("landed", (await delivery.LandedAsync(held.Id, ready.Commit, line, "after", by, ct)).State);
            Looked("prove it landed");
            await work.ReturnAsync(held.Id, by, ct);
            Assert.Null((await work.ReturnAsync(held.Id, by, ct)).Pending);
            Started("return the checkout");
            Assert.Empty(await Git(repo, "branch", "--list", held.Branch!));
            await Git(repo, "fsck", "--strict", "--no-dangling");
            output.WriteLine($"{(library ? "library" : "git")} | all | {total} |");
        }
        finally
        {
            await service.DisposeAsync();
            await copies.WaitAsync(span);
            await bus.DisposeAsync();
            await hal.WaitAsync(span);
            await files.DeleteAsync(root, true).AsTask().WaitAsync(span);
        }
    }
}
