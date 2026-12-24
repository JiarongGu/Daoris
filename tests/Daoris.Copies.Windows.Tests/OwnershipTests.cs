using Daoris.Hal;
using Daoris.Hal.Git;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Repositories;
using Daoris.Testing;
using Xunit;

namespace Daoris.Copies.Windows.Tests;

public sealed class OwnershipTests
{
    /// <summary>"linked" registers the repository by a name that leads to it, as a mapped drive letter does.</summary>
    [Theory]
    [InlineData("direct")]
    [InlineData("linked")]
    public async Task A_chosen_repository_another_account_owns_is_read_written_and_landed_and_no_other_folder_is(string named)
    {
        using var scratch = new Scratch("owner ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var repo = root / "it's 活动";
        if (named == "linked")
        {
            Directory.CreateDirectory(repo.Text);
            Directory.CreateSymbolicLink((root / "drive").Text, repo.Text);
        }
        // Git's own test switch makes every folder look so on an ordinary disk.
        try { await OwnedElsewhere(root, repo, named == "linked" ? root / "drive" : repo, ("GIT_TEST_ASSUME_DIFFERENT_OWNER", "1")); }
        finally { if (named == "linked") Directory.Delete($"{root}/drive"); }
    }

    /// <summary>The same with the ownership Windows actually reports and the copies on a drive here.</summary>
    [PlaceTheory("DAORIS_SHARE")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_repository_chosen_on_a_share_is_read_written_and_landed_and_no_other_folder_is(bool letter)
    {
        using var scratch = new Scratch("owner ");
        await using var place = await TestPlace.ShareAsync();
        await OwnedElsewhere(new WindowsPaths().FromSystem(scratch.Path), place.Real / "it's 活动", (letter ? place.Named : place.Real) / "it's 活动");
    }

    /// <summary>What Daoris does with a repository from choosing it to landing in it, where a share or a WSL folder shows Windows another owner, or none.</summary>
    static async Task OwnedElsewhere(FilePath root, FilePath repo, FilePath chosen, params (string Name, string Value)[] told)
    {
        var system = new SystemProcesses();
        var files = new SystemFiles();
        var span = TimeSpan.FromMinutes(2);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var by = TimeProvider.System.GetUtcNow() + span;
        var person = new GitFixture(system, ct, "-c", "safe.directory=*");
        var elsewhere = new Told(system, told);
        await files.CreateFolderAsync(repo / "sub");
        try
        {
            await person.InitAsync(repo);
            await File.WriteAllTextAsync($"{repo}/note", "base\n", ct);
            await File.WriteAllTextAsync($"{repo}/sub/part", "base\n", ct);
            // The repository's own setup asks Git about the copy it prepares.
            await File.WriteAllTextAsync($"{repo}/daoris.json", """{"copies":{"setup":["git","rev-parse","HEAD"]}}""", ct);
            await person.Run(repo, "add", ".");
            await person.Run(repo, "commit", "-m", "base");
            var tip = await person.Run(repo, "rev-parse", "main");
            // A repository's own hook asks Git about the checkout it was started for.
            await File.WriteAllTextAsync($"{repo}/.git/hooks/post-checkout", "#!/bin/sh\ngit rev-parse HEAD >/dev/null\n", ct);
            var config = await File.ReadAllTextAsync($"{repo}/.git/config", ct);

            using var store = new SqliteStore(":memory:");
            var clock = TimeProvider.System;
            await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None],
                [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
            var running = (await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, elsewhere, null, 2, span, clock, ct, new GitRepositories(new WindowsPaths()), person.Person)).RunAsync();
            var handle = kernel.Attach(kernel.Members[1]);
            var serving = (await CopiesService.OpenAsync(handle, root.Text, 1 << 20, span, clock, ct, new WindowsPaths().Portable)).RunAsync();
            try
            {
                var caller = kernel.Attach(kernel.Members[2]);
                var client = new CopyClient(caller);
                // A program Daoris starts in a folder, and the Git it runs, with a setting of the person's own already there.
                async Task<(string Said, bool Done)> Program(string? told, string folder, params string[] args)
                {
                    var had = new Dictionary<string, string>(system.RequiredEnvironment) { ["PATH"] = person.Person()["PATH"],
                        ["GIT_CONFIG_COUNT"] = "1", ["GIT_CONFIG_KEY_0"] = "user.name", ["GIT_CONFIG_VALUE_0"] = "Someone" };
                    var given = told is null ? had : await CopySettings.ForProgramAsync(new(caller), new(system.RequiredEnvironment, system.VariableNames), told, had, by, ct);
                    await using var tree = Assert.IsType<StartResult.Started>(elsewhere.Start(new("git", args, given, FilePath.Parse(folder)))).Tree;
                    tree.Input.Close();
                    var said = await Task.WhenAll(new StreamReader(tree.Output).ReadToEndAsync(ct), new StreamReader(tree.Error).ReadToEndAsync(ct));
                    return (string.Concat(said).Trim(), (await tree.Exited.WaitAsync(ct)).Code == 0);
                }
                var ask = new CopyRequest(chosen.Text, "test", "main");
                Task<CopyPage> Changes(string folder, string? lease = null) =>
                    client.BrowseAsync(new(folder, lease, null, null, new("", Mode: "changes")), by, ct);

                Assert.Equal(tip, (await client.CandidateAsync(ask, "main", "read", by, ct)).Commit);
                await File.WriteAllTextAsync($"{repo}/draft", "new\n", ct);
                var own = await Changes(chosen.Text);
                Assert.True(own.Issue is null, own.Reason ?? own.Issue);
                Assert.Equal(["draft"], own.Items!.Select(i => i.Path));

                var held = await client.TakeAsync(ask, "build", by, ct);
                var work = FilePath.Parse(held.Path);
                await File.WriteAllTextAsync($"{work}/note", "changed\n", ct);
                var changes = await Changes(held.Path, held.Id);
                Assert.True(changes.Issue is null, changes.Reason ?? changes.Issue);
                Assert.Equal(["note"], changes.Items!.Select(i => i.Path));
                // An agent runs Git by itself and from a shell, which hands the variables on in its own way.
                Assert.Equal((tip, true), await Program(held.Path, held.Path, "rev-parse", "HEAD"));
                var saved = await Program(held.Path, held.Path, "-c", "alias.save=!git commit -qam changed", "save");
                Assert.True(saved.Done, saved.Said);
                Assert.Equal("Someone", await person.Run(work, "log", "-1", "--format=%an"));
                Assert.Equal((tip, true), await Program(chosen.Text, chosen.Text, "-c", "alias.look=!git rev-parse HEAD", "look"));
                // Some servers report this user as the owner. Only the local cases force Git to see another owner.
                var outside = await Program(held.Path, chosen.Text, "rev-parse", "HEAD");
                if (told.Length == 0) Assert.Equal((await Program(null, chosen.Text, "rev-parse", "HEAD")).Done, outside.Done);
                if (outside.Done && told.Length == 0) Assert.Equal(tip, outside.Said);
                else Assert.Contains("dubious ownership", outside.Said);
                var commit = await person.Run(work, "rev-parse", "HEAD");
                await File.WriteAllTextAsync($"{work}/late", "keep\n", ct);
                var candidate = await client.CandidateAsync(ask with { Branch = held.Branch! }, "main", "candidate", by, ct, held.Id);
                Assert.Equal(commit, candidate.Commit);
                Assert.Equal(["late"], candidate.Left!.Untracked);

                // The push and the receiver it starts are two processes, each told of the folder it opens.
                var push = GitRoot.Publish(repo.Text, "main", tip, commit);
                await new GitFixture(elsewhere, ct).Run(chosen, push[1..]);
                Assert.Equal(commit, await person.Run(repo, "rev-parse", "main"));
                Assert.Equal("changed", (await File.ReadAllTextAsync($"{repo}/note", ct)).TrimEnd());

                await client.ReturnAsync(held.Id, by, ct);
                var back = await client.ReturnAsync(held.Id, by, ct);
                Assert.True(back.Pending is null, back.Pending);
                Assert.Equal("keep", await person.Run(repo, "show", $"{back.Save}:late"));
                Assert.False(Directory.Exists(work.Text));

                // The person chose this folder and not the repository around it. Git's answer about that one stands.
                var sub = await Changes($"{chosen}/sub");
                if (!outside.Done) Assert.Contains("dubious ownership", sub.Reason);
                else Assert.True(sub.Issue is null, sub.Reason ?? sub.Issue);
                Assert.Equal(config, await File.ReadAllTextAsync($"{repo}/.git/config", ct));
            }
            finally
            {
                await handle.DisposeAsync();
                await serving.WaitAsync(span);
                await kernel.DisposeAsync();
                await running.WaitAsync(span);
            }
        }
        finally
        {
            await files.DeleteAsync(repo, true).AsTask().WaitAsync(span);
        }
    }
}
