using Daoris.Copies;
using Daoris.Hal;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Land.Windows.Tests;

public sealed class LandingTest
{
    [Fact]
    public async Task Only_the_resolved_tree_is_proved_after_a_squash_and_the_task_branch_is_then_retired()
    {
        using var scratch = new Scratch("land ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var repo = root / "main";
        var system = new SystemProcesses();
        var files = new SystemFiles(TimeProvider.System);
        var path = Environment.GetEnvironmentVariable("PATH")!;
        var env = new Dictionary<string, string>(system.RequiredEnvironment) { ["PATH"] = path };
        var span = TimeSpan.FromMinutes(2);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var by = DateTimeOffset.UtcNow + span;
        async Task<string> Git(FilePath dir, params string[] args)
        {
            await using var tree = Assert.IsType<StartResult.Started>(system.Start(new("git", args, env, dir))).Tree;
            tree.Input.Close();
            var output = new StreamReader(tree.Output).ReadToEndAsync(ct);
            var errors = new StreamReader(tree.Error).ReadToEndAsync(ct);
            Assert.True((await tree.Exited.WaitAsync(ct)).Code == 0, await errors);
            return (await output).TrimEnd('\r', '\n');
        }
        async Task<string> Edit(FilePath folder, string label, string rows)
        {
            await File.WriteAllTextAsync($"{folder}/report.g", label, ct);
            await File.WriteAllTextAsync($"{folder}/board", "| Id | Name |\n|---|---|\n" + rows, ct);
            await Git(folder, "add", ".");
            await Git(folder, "commit", "-m", label);
            return await Git(folder, "rev-parse", "HEAD");
        }
        await files.CreateFolderAsync(repo);
        await Git(repo, "init", "-b", "main");
        await Git(repo, "config", "user.name", "Test");
        await Git(repo, "config", "user.email", "test@example.invalid");
        await Edit(repo, "base", "| a | first |\n| b | second |\n");
        using var store = new SqliteStore(":memory:");
        var clock = TimeProvider.System;
        await using var bus = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None.With("service", "work"),
            Attrs.None.With("service", "delivery")], [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
        Handle Member(int i) => bus.Attach(bus.Members[i]);
        var hal = (await HalService.OpenAsync(Member(0), files, system, null, 2, span, clock, ct)).RunAsync();
        var service = Member(1);
        var copies = (await CopiesService.OpenAsync(service, root.Text, 1 << 20, span, clock, ct, path)).RunAsync();
        try
        {
            var work = new CopyClient(Member(2));
            var delivery = new CopyClient(Member(3));
            var held = await work.TakeAsync(new(repo.Text, "1", "main"), "one", by, ct);
            var candidate = await Edit(FilePath.Parse(held.Path), "task", "| a | first |\n| b | edited |\n");
            var head = await Edit(repo, "line", "| a | changed |\n| b | second |\n");
            var ready = await delivery.PrepareAsync(held.Id, candidate, head, new(["*.g"], new() { ["board"] = "Id" }), "plan", by, ct);
            Assert.True(ready.State == "ready", ready.Reason);
            Assert.Equal(head, await Git(repo, "rev-parse", "main"));
            Assert.Equal(ready.Commit, await Git(repo, "rev-parse", held.Branch!));
            Assert.Equal("line", await Git(repo, "show", $"{ready.Commit}:report.g"));
            Assert.EndsWith("| a | changed |\n| b | edited |", await Git(repo, "show", $"{ready.Commit}:board"));
            Assert.Equal("notLanded", (await delivery.LandedAsync(held.Id, ready.Commit, head, "before", by, ct)).State);
            await Git(repo, "merge", "--squash", ready.Commit);
            await Git(repo, "commit", "-m", "squashed");
            Assert.NotEqual(ready.Commit, await Git(repo, "rev-parse", "HEAD"));
            Assert.Equal("landed", (await delivery.LandedAsync(held.Id, ready.Commit, head, "after", by, ct)).State);
            await work.ReturnAsync(held.Id, by, ct);
            Assert.Null((await work.ReturnAsync(held.Id, by, ct)).Pending);
            Assert.Empty(await Git(repo, "branch", "--list", held.Branch!));
        }
        finally
        {
            await service.DisposeAsync();
            await copies.WaitAsync(span);
            await bus.DisposeAsync();
            await hal.WaitAsync(span);
        }
    }
}
