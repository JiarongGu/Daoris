using Daoris.Copies;
using Daoris.Hal;
using Daoris.Hal.Git;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Land.Windows.Tests;

public sealed class LandingTest
{
    // Pause the actual Git write after every preparatory read has completed.
    sealed class AtMove(IProcesses system, CancellationToken ct) : IProcesses
    {
        public readonly TaskCompletionSource Reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Armed;
        public IReadOnlyDictionary<string, string> RequiredEnvironment => system.RequiredEnvironment;
        public StringComparison VariableNames => system.VariableNames;
        public IGroup OpenGroup() => system.OpenGroup();
        public StartResult Start(StartSpec spec)
        {
            if (Armed && spec.Arguments.Contains("update-ref"))
            {
                Reached.TrySetResult();
                Resume.Task.Wait(ct);
            }
            return system.Start(spec);
        }
    }

    [Theory]
    [InlineData("rewind")]
    [InlineData("squash")]
    [InlineData("revert")]
    [InlineData("resubmit")]
    [InlineData("conflict")]
    [InlineData("reorder")]
    [InlineData("daoris.json")]
    [InlineData("daoris.lock")]
    [InlineData("generated.g")]
    [InlineData("another system")]
    public async Task Landing_judges_the_result_against_the_line_and_retires_only_a_proven_tip(string scenario)
    {
        using var scratch = new Scratch("land ");
        await Judged(scenario, scratch, new WindowsPaths().FromSystem(scratch.Path) / "main");
    }

    [PlaceTheory("DAORIS_SHARE")]
    [InlineData("rewind")]
    [InlineData("squash")]
    [InlineData("another system")]
    public async Task On_a_share_the_line_is_judged_the_same(string scenario)
    {
        using var scratch = new Scratch("land ");
        await using var place = await TestPlace.ShareAsync();
        await Judged(scenario, scratch, place.Named / "main");
    }

    static async Task Judged(string scenario, Scratch scratch, FilePath repo)
    {
        var root = new WindowsPaths().FromSystem(scratch.Path);
        IProcesses system = new SystemProcesses();
        if (scenario == "another system") system = Told.WritesCrlf(system, scratch.Path);
        var files = new SystemFiles(TimeProvider.System);
        var span = TimeSpan.FromMinutes(2);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var by = DateTimeOffset.UtcNow + span;
        var fixture = new GitFixture(system, ct, "-c", "safe.directory=*");
        var Git = fixture.Run;
        async Task<string> Commit(FilePath folder, string label)
        {
            await Git(folder, "add", ".");
            await Git(folder, "commit", "-m", label);
            return await Git(folder, "rev-parse", "HEAD");
        }
        async Task<string> Edit(FilePath folder, string label, string rows)
        {
            await File.WriteAllTextAsync($"{folder}/report.g", label, ct);
            await File.WriteAllTextAsync($"{folder}/board", "| Id | Name |\n|---|---|\n" + rows, ct);
            return await Commit(folder, label);
        }
        await files.CreateFolderAsync(repo);
        await fixture.InitAsync(repo);
        await File.WriteAllTextAsync($"{repo}/template", "original\n", ct);
        var basis = await Edit(repo, "base", "| a | first |\n| b | second |\n");
        using var store = new SqliteStore(":memory:");
        var clock = TimeProvider.System;
        await using var bus = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None.With("service", "work"),
            Attrs.None.With("service", "delivery")], [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
        Handle Member(int i) => bus.Attach(bus.Members[i]);
        var move = new AtMove(system, ct);
        var hal = (await HalService.OpenAsync(Member(0), files, move, null, 2, span, clock, ct, new GitRepositories(new WindowsPaths()), fixture.Person)).RunAsync();
        var service = Member(1);
        var copies = (await CopiesService.OpenAsync(service, root.Text, 1 << 20, span, clock, ct, new WindowsPaths().Portable)).RunAsync();
        try
        {
            var work = new CopyClient(Member(2));
            var delivery = new CopyClient(Member(3));
            var held = await work.TakeAsync(new(repo.Text, "1", "main"), "one", by, ct);
            var task = FilePath.Parse(held.Path);
            var rules = new MergeRules(["*.g"], new() { ["board"] = "Id" });
            Task<LandResult> Prepare(string commit, string line, string key = "plan") =>
                delivery.PrepareAsync(held.Id, commit, line, rules, key, by, ct);
            if (scenario is "daoris.json" or "daoris.lock" or "generated.g" or "reorder")
            {
                var line = basis;
                if (scenario == "reorder")
                    await Edit(task, "task", "| b | second |\n| a | first |\n");
                else
                {
                    await Git(repo, "mv", "template", scenario);
                    line = await Commit(repo, "rename on the line");
                    await File.WriteAllTextAsync($"{task}/template", "edited\n", ct);
                    await Commit(task, "change under the old name");
                }
                var tip = await Git(task, "rev-parse", "HEAD");
                var plan = await Prepare(tip, line);
                if (scenario.StartsWith("daoris.", StringComparison.Ordinal))
                {
                    Assert.Equal("person", plan.State);
                    Assert.Equal([scenario], plan.Paths);
                }
                else if (scenario == "reorder")
                {
                    // The task's reorder of the record yields to the line's order; its edit of a generated path the line left is kept.
                    Assert.Equal("ready", plan.State);
                    Assert.Equal("task", await Git(repo, "show", $"{plan.Commit}:report.g"));
                    Assert.Equal(await Git(repo, "show", $"{line}:board"), await Git(repo, "show", $"{plan.Commit}:board"));
                    return;
                }
                else Assert.Equal("notLanded", plan.State);
                Assert.Equal(tip, await Git(task, "rev-parse", "HEAD"));
                Assert.Equal(line, await Git(repo, "rev-parse", "main"));
                return;
            }
            var candidate = await Edit(task, "task", "| a | first |\n| b | edited |\n");
            var head = await Edit(repo, "line", "| a | changed |\n| b | second |\n");
            if (scenario == "rewind")
            {
                move.Armed = true;
                var preparing = Prepare(candidate, head);
                try
                {
                    await move.Reached.Task.WaitAsync(ct);
                    await Git(repo, "update-ref", "refs/heads/main", basis, head);
                }
                finally { move.Resume.TrySetResult(); }
                Assert.Equal("moved", (await preparing).State);
                Assert.Equal(candidate, await Git(task, "rev-parse", "HEAD"));
                Assert.Equal(basis, await Git(repo, "rev-parse", "main"));
                return;
            }
            // Git of another system writes its own file times into the index, so none of them match here.
            if (scenario == "another system")
                foreach (var file in new[] { "board", "report.g", "template" }) File.SetLastWriteTimeUtc($"{task}/{file}", new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            var ready = await Prepare(candidate, head);
            var since = DateTime.UtcNow - File.GetLastWriteTimeUtc($"{task}/board");
            Assert.True(ready.State == "ready", ready.Reason);
            // The share dates the index, so the second the merge wrote the files in is over before anyone edits them.
            if (!repo.IsUnder(root)) Assert.True(since >= TimeSpan.FromSeconds(1), $"The next edit could come {since.TotalMilliseconds:0} ms after the merge wrote the files.");
            Assert.Equal(head, await Git(repo, "rev-parse", "main"));
            Assert.Equal(ready.Commit, await Git(repo, "rev-parse", held.Branch!));
            Assert.Equal("line", await Git(repo, "show", $"{ready.Commit}:report.g"));
            Assert.EndsWith("| a | changed |\n| b | edited |", await Git(repo, "show", $"{ready.Commit}:board"));
            Assert.Empty(await Git(task, "status", "--porcelain"));
            // Only a checkout Git of WSL can follow is written for both. One of a repository on a share is as the person's own Git writes it.
            if (scenario == "another system") Assert.Equal(!repo.IsUnder(root), (await File.ReadAllTextAsync($"{task}/board", ct)).Contains('\r'));
            Assert.Equal("notLanded", (await delivery.LandedAsync(held.Id, ready.Commit, head, "before", by, ct)).State);
            if (scenario == "conflict")
            {
                await Edit(repo, "line again", "| a | changed |\n| b | competing |\n");
                var conflict = await delivery.LandedAsync(held.Id, ready.Commit, head, "after", by, ct);
                Assert.Equal("unknown", conflict.State);
                Assert.Equal(["board"], conflict.Paths);
                return;
            }
            if (scenario == "squash")
            {
                await Git(repo, "merge", "--squash", ready.Commit);
                await Git(repo, "commit", "-m", "squashed");
                Assert.NotEqual(ready.Commit, await Git(repo, "rev-parse", "HEAD"));
            }
            else
            {
                await Git(repo, "merge", "--ff-only", ready.Commit);
                if (scenario == "revert") await Git(repo, "revert", "--no-edit", "-m", "2", ready.Commit);
            }
            var proof = scenario == "resubmit" ? await Prepare(ready.Commit, ready.Commit, "again") :
                await delivery.LandedAsync(held.Id, ready.Commit, head, "after", by, ct);
            Assert.Equal("landed", proof.State);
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
