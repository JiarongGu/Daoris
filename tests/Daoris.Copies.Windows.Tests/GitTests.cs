using Daoris.Hal;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Windows.Tests;

public sealed class GitTests
{
    [Fact]
    public async Task Real_worktrees_save_both_index_and_disk_keep_the_candidate_and_leave_only_the_main_checkout()
    {
        var at = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(at, "Daoris.Rebuild.slnx"))) at = Path.GetDirectoryName(at)!;
        var root = new WindowsPaths().FromSystem(Path.Combine(at, "_fixtures", $"git {Guid.NewGuid():N}"));
        var repo = root / "main";
        var system = new SystemProcesses();
        var files = new SystemFiles();
        var path = Environment.GetEnvironmentVariable("PATH")!;
        var env = new Dictionary<string, string>(system.RequiredEnvironment) { ["PATH"] = path };
        using var bound = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var ct = bound.Token;
        var span = TimeSpan.FromMinutes(2);
        var by = TimeProvider.System.GetUtcNow() + span;

        async Task<string> Git(FilePath cwd, params string[] args)
        {
            var started = system.Start(new("git", ["-c", "core.longpaths=true", .. args], env, cwd));
            await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
            tree.Input.Close();
            var output = new StreamReader(tree.Output).ReadToEndAsync(ct);
            var error = new StreamReader(tree.Error).ReadToEndAsync(ct);
            var exit = await tree.Exited.WaitAsync(ct);
            Assert.True(exit.Code == 0, await error);
            return (await output).TrimEnd('\r', '\n');
        }

        await files.CreateFolderAsync(repo);
        try
        {
            await Git(repo, "init", "-b", "main");
            await Git(repo, "config", "user.name", "Test");
            await Git(repo, "config", "user.email", "test@example.invalid");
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
            await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None],
                [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
            var hal = await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, system, null, 2, span, clock, ct);
            var running = hal.RunAsync();
            var handle = kernel.Attach(kernel.Members[1]);
            var copies = await CopiesService.OpenAsync(handle, root.Text, 1 << 20, span, clock, ct, path);
            var serving = copies.RunAsync();
            try
            {
                var client = new CopyClient(kernel.Attach(kernel.Members[2]));
                var ask = new CopyRequest(repo.Text, "test", "main");
                var held = await client.TakeAsync(ask, "build", by, ct);
                var work = FilePath.Parse(held.Path);
                Assert.Equal("daoris/test", await Git(work, "branch", "--show-current"));
                Assert.Equal("base\r\n", await File.ReadAllTextAsync($"{work}/{name}", ct));
                Assert.Equal("same", await File.ReadAllTextAsync($"{work}/.env", ct));
                await File.WriteAllTextAsync($"{work}/{name}", "candidate\r\n", ct);
                await Git(work, "commit", "-am", "change");
                var candidate = await Git(work, "rev-parse", "HEAD");
                await File.WriteAllTextAsync($"{work}/{name}", "index\r\n", ct);
                await Git(work, "add", name);
                await File.WriteAllTextAsync($"{work}/{name}", "disk\r\n", ct);
                await File.WriteAllTextAsync($"{work}/new file", "untracked", ct);
                await File.WriteAllTextAsync($"{work}/.env.local", "only here", ct);
                var proof = await client.ProofAsync(ask with { Branch = held.Branch }, candidate, "check", by, ct);
                Assert.Equal("candidate\r\n", await File.ReadAllTextAsync($"{proof.Path}/{name}", ct));
                Assert.Null((await client.ReturnAsync(proof.Id, by, ct)).Pending);
                Assert.Equal(candidate, await Git(repo, "rev-parse", held.Branch));

                var returned = await client.ReturnAsync(held.Id, by, ct);
                Assert.Null(returned.Pending);
                Assert.Equal([".env.local"], returned.AtRisk);
                Assert.Equal($"refs/daoris/saves/{held.Id}", returned.Save);
                Assert.Equal("disk", await Git(repo, "show", $"{returned.Save}:{name}"));
                Assert.Equal("index", await Git(repo, "show", $"{returned.Save}^2:{name}"));
                Assert.Equal("untracked", await Git(repo, "show", $"{returned.Save}:new file"));
                Assert.Equal(candidate, await Git(repo, "rev-parse", $"{returned.Save}^"));
                Assert.Equal("", await Git(repo, "branch", "--list", held.Branch));
                Assert.DoesNotContain("daoris/", await Git(repo, "worktree", "list", "--porcelain"));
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
