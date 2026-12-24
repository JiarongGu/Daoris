using System.Diagnostics;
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

/// <summary>One checkout, handed between Git of Windows and Git of WSL. What nobody changed reads as unchanged to both.</summary>
public sealed class HandoverTests
{
    /// <summary>Starting a person's distribution is theirs to choose, so these run only where DAORIS_WSL is set. Nothing is written inside it.</summary>
    sealed class WslFactAttribute : FactAttribute
    {
        public WslFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("DAORIS_WSL") is not { Length: > 0 }) Skip = "DAORIS_WSL is not set: no distribution is started";
        }
    }

    /// <summary>A program's Git on either system, with what Daoris tells a program that starts in the folder. On Windows the person's own settings
    /// convert line endings, as Git's installer there sets them; in WSL nobody set anything.</summary>
    sealed class Side(HalClient hal, DateTimeOffset by, CancellationToken ct, string? person)
    {
        // The drive as WSL mounts it by default.
        static readonly SitePaths Wsl = new("wsl", "/", [.. DriveInfo.GetDrives().Select(d => d.Name[..2])
            .Select(drive => new SharedFolder(drive, $"/mnt/{char.ToLowerInvariant(drive[0])}"))]);

        public async Task<(int Code, string Said)> Try(string start, string folder, params string[] args)
        {
            var system = new ProgramEnvironment(new Dictionary<string, string>(), StringComparison.OrdinalIgnoreCase) { Site = person is null ? Wsl : null };
            var told = await CopySettings.ForProgramAsync(hal, system, start,
                person is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["GIT_CONFIG_GLOBAL"] = person }, by, ct);
            string[] git = ["git", "-C", system.Folder(folder), .. args];
            var info = new ProcessStartInfo(person is null ? "wsl.exe" : "git") { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (var arg in person is null ? ["--cd", "/", "-e", "env", .. told.Select(v => $"{v.Key}={v.Value}"), .. git] : git[1..]) info.ArgumentList.Add(arg);
            if (person is not null) foreach (var (name, value) in told) info.Environment[name] = value;
            using var program = Process.Start(info)!;
            var said = await Task.WhenAll(program.StandardOutput.ReadToEndAsync(ct), program.StandardError.ReadToEndAsync(ct));
            await program.WaitForExitAsync(ct);
            return (program.ExitCode, string.Concat(said).TrimEnd());
        }

        public async Task<string> Run(string folder, params string[] args)
        {
            var (code, said) = await Try(folder, folder, args);
            Assert.True(code == 0, said);
            return said;
        }
    }

    static async Task Served(Func<string, GitFixture, CopyClient, Func<string?, Side>, DateTimeOffset, CancellationToken, Task> test)
    {
        using var scratch = new Scratch("handover ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var span = TimeSpan.FromMinutes(1);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var clock = TimeProvider.System;
        var by = clock.GetUtcNow() + span;
        var system = new SystemProcesses();
        var files = new SystemFiles();
        var fixture = new GitFixture(system, ct);
        var repo = root / "it's 活动";
        await files.CreateFolderAsync(repo);
        await fixture.InitAsync(repo);
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
        var running = (await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, system, null, 2, span, clock, ct, new GitRepositories(new WindowsPaths()), fixture.Person)).RunAsync();
        var handle = kernel.Attach(kernel.Members[1]);
        var serving = (await CopiesService.OpenAsync(handle, root.Text, 1 << 20, span, clock, ct, new WindowsPaths().Portable)).RunAsync();
        try
        {
            var caller = kernel.Attach(kernel.Members[2]);
            await test(repo.Text, fixture, new(caller), person => new(new(caller), by, ct, person), by, ct);
        }
        finally
        {
            await handle.DisposeAsync();
            await serving.WaitAsync(span);
            await kernel.DisposeAsync();
            await running.WaitAsync(span);
        }
    }

    static async Task<string> CommitAsync(string repo, GitFixture fixture, CancellationToken ct, params (string Name, string Text)[] files)
    {
        foreach (var (name, text) in files) await File.WriteAllTextAsync($"{repo}/{name}", text, ct);
        await fixture.Run(FilePath.Parse(repo), "-c", "core.autocrlf=false", "-c", "core.safecrlf=false", "add", ".");
        await fixture.Run(FilePath.Parse(repo), "commit", "-qm", "base");
        var person = $"{repo}/../person.gitconfig";
        await File.WriteAllTextAsync(person, "[core]\n\tautocrlf = true\n", ct);
        return Path.GetFullPath(person);
    }

    [WslFact]
    public Task Files_nobody_changed_stay_unchanged_as_a_checkout_goes_back_and_forth() => Served(async (repo, fixture, client, side, by, ct) =>
    {
        var person = await CommitAsync(repo, fixture, ct, ("run.sh", "#!/bin/sh\necho hi\n"), ("plain", "one\ntwo\n"), ("note.md", "a\nb\n"),
            ("go.bat", "a\nb\n"), ("old", "x\r\ny\r\n"), (".gitattributes", "*.md text=auto\n*.bat text eol=crlf\n"));
        // Git of Linux notes that files carry an executable bit. Neither side sees it as it is on this drive.
        await fixture.Run(FilePath.Parse(repo), "update-index", "--chmod=+x", "run.sh");
        await fixture.Run(FilePath.Parse(repo), "commit", "-qm", "script");
        await fixture.Run(FilePath.Parse(repo), "config", "core.filemode", "true");
        var held = await client.TakeAsync(new(repo, "test", "main"), "build", by, ct);
        var (windows, linux) = (side(person), side(null));
        // Plumbing answers from the index alone, and an agent's script asks it as readily as it asks for the status.
        async Task Unchanged(Side git, params string[] changed)
        {
            Assert.Equal(changed, (await git.Run(held.Path, "diff-files", "--name-only")).Split('\n', StringSplitOptions.RemoveEmptyEntries));
            Assert.Equal(changed.Select(c => $" M {c}"), (await git.Run(held.Path, "status", "--short")).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => $" {l.Trim()}"));
        }
        foreach (var git in new[] { linux, windows, linux }) await Unchanged(git);

        // Each writes the files again, and the endings stay: LF, but for what the repository names and what is saved with CRLF.
        foreach (var (git, other) in new[] { (windows, linux), (linux, windows) })
        {
            foreach (var name in new[] { "run.sh", "plain", "note.md", "go.bat", "old" }) File.Delete($"{held.Path}/{name}");
            await git.Run(held.Path, "checkout", "--", ".");
            Assert.Equal("#!/bin/sh\necho hi\n", await File.ReadAllTextAsync($"{held.Path}/run.sh", ct));
            Assert.Equal("a\nb\n", await File.ReadAllTextAsync($"{held.Path}/note.md", ct));
            Assert.Equal("a\r\nb\r\n", await File.ReadAllTextAsync($"{held.Path}/go.bat", ct));
            Assert.Equal("x\r\ny\r\n", await File.ReadAllTextAsync($"{held.Path}/old", ct));
            await Unchanged(other);
        }

        // A change of the same size, made as soon as the other has looked, is still a change, and one alone.
        await File.WriteAllTextAsync($"{held.Path}/plain", "one\nsix\n", ct);
        await Unchanged(linux, "plain");
        await Unchanged(windows, "plain");
        await linux.Run(held.Path, "-c", "user.name=T", "-c", "user.email=t@example.invalid", "commit", "-qam", "there");
        await Unchanged(windows);
        await File.WriteAllTextAsync($"{held.Path}/plain", "one\r\nten\r\n", ct);
        await windows.Run(held.Path, "-c", "user.name=T", "-c", "user.email=t@example.invalid", "commit", "-qam", "here");
        await Unchanged(linux);
        Assert.Equal("i/lf", (await linux.Run(held.Path, "ls-files", "--eol", "plain")).Split(' ')[0]);
    });

    /// <summary>Git of Linux says nothing of links in a repository it makes. On a drive Git of Windows then writes them as files, as its installer has it.</summary>
    [WslFact]
    public Task A_link_on_a_drive_is_the_same_to_both_and_stays_a_link_in_what_either_saves() => Served(async (repo, fixture, client, side, by, ct) =>
    {
        var person = await CommitAsync(repo, fixture, ct, ("run.sh", "#!/bin/sh\n"), ("target", "run.sh"));
        var (here, blob) = (FilePath.Parse(repo), await fixture.Run(FilePath.Parse(repo), "rev-parse", "HEAD:target"));
        await fixture.Run(here, "update-index", "--add", "--cacheinfo", $"120000,{blob},go");
        await fixture.Run(here, "commit", "-qm", "link");
        await fixture.Run(here, "config", "--unset-all", "core.symlinks");
        var held = await client.TakeAsync(new(repo, "test", "main"), "build", by, ct);
        foreach (var git in new[] { side(null), side(person) }) Assert.Equal("", await git.Run(held.Path, "status", "--short"));
        await side(null).Run(held.Path, "-c", "user.name=T", "-c", "user.email=t@example.invalid", "commit", "-qa", "--allow-empty", "-m", "there");
        Assert.StartsWith("120000 ", await side(person).Run(held.Path, "ls-tree", "HEAD", "go"));
    });

    sealed class ShareFactAttribute : FactAttribute
    {
        public static string Through(string path) => $"//localhost/{path[0]}${path[2..].Replace('\\', '/')}";
        public ShareFactAttribute()
        {
            if (!Directory.Exists(Through(AppContext.BaseDirectory))) Skip = "This account cannot open its own drive as a share";
        }
    }

    /// <summary>WSL's own folders reach Windows as a share. Its Git made the repository, and a person there finds what landed as their Git leaves it.</summary>
    [ShareFact]
    public Task A_repository_behind_a_share_is_read_and_landed_as_its_own_system_has_it() => Served(async (repo, fixture, client, side, by, ct) =>
    {
        var here = FilePath.Parse(repo);
        var person = await CommitAsync(repo, fixture, ct, ("run.sh", "#!/bin/sh\n"), ("plain", "one\n"));
        await fixture.Run(here, "update-index", "--chmod=+x", "run.sh");
        await fixture.Run(here, "commit", "-qm", "script");
        var tip = await fixture.Run(here, "rev-parse", "HEAD");
        await fixture.Run(here, "checkout", "-q", "-b", "next");
        await File.WriteAllTextAsync($"{repo}/plain", "one\ntwo\n", ct);
        await fixture.Run(here, "commit", "-qam", "next");
        var next = await fixture.Run(here, "rev-parse", "HEAD");
        await fixture.Run(here, "-c", "core.autocrlf=input", "checkout", "-q", "main");
        await fixture.Run(here, "config", "core.filemode", "true");

        var share = ShareFactAttribute.Through(repo);
        Assert.Equal("", await side(person).Run(share, "status", "--short"));
        var seen = await client.BrowseAsync(new(share, null, null, null, new("", Mode: "changes")), by, ct);
        Assert.True(seen.Issue is null, seen.Reason ?? seen.Issue);
        Assert.Empty(seen.Items!);
        await fixture.Run(FilePath.Parse(share), GitRoot.Publish(share, "main", tip, next)[1..]);
        Assert.Equal(next, await fixture.Run(here, "rev-parse", "main"));
        Assert.Equal("one\ntwo\n", await File.ReadAllTextAsync($"{repo}/plain", ct));
    });

    [Theory]
    [InlineData(null, "a\nb\n", "a\nb\n")]
    [InlineData("core.autocrlf=true", "a\r\nb\r\n", "a\r\nb\r\n")]
    [InlineData("core.eol=crlf", "a\nb\n", "a\r\nb\r\n")]
    public Task The_repositorys_own_settings_stand_and_a_checkouts_stay_with_it(string? own, string plain, string marked) => Served(async (repo, fixture, client, side, by, ct) =>
    {
        var person = await CommitAsync(repo, fixture, ct, ("plain", "a\nb\n"), ("note.md", "a\nb\n"), (".gitattributes", "*.md text\n"));
        if (own?.Split('=') is [var key, var value]) await fixture.Run(FilePath.Parse(repo), "config", key, value);
        var config = await File.ReadAllTextAsync($"{repo}/.git/config", ct);
        var held = await client.TakeAsync(new(repo, "test", "main"), "build", by, ct);
        Assert.Equal(plain, await File.ReadAllTextAsync($"{held.Path}/plain", ct));
        Assert.Equal(marked, await File.ReadAllTextAsync($"{held.Path}/note.md", ct));

        var git = side(person);
        Assert.Equal(own is null ? "input" : own == "core.eol=crlf" ? "false" : "true", await git.Run(held.Path, "config", "core.autocrlf"));
        // A shell hands them on in its own way.
        Assert.Equal("minimal", await git.Run(held.Path, "-c", "alias.look=!git config core.checkStat", "look"));
        // A program that starts in the checkout and goes on to the repository finds the person's settings there.
        Assert.Equal((0, "true"), await git.Try(held.Path, repo, "config", "core.autocrlf"));
        Assert.Equal(1, (await git.Try(held.Path, repo, "config", "core.checkStat")).Code);
        Assert.Equal(config, await File.ReadAllTextAsync($"{repo}/.git/config", ct));

        await client.ReturnAsync(held.Id, by, ct);
        var back = await client.ReturnAsync(held.Id, by, ct);
        Assert.True(back is { Pending: null, Save: null }, back.Pending ?? back.Save);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(held.Path)!));
    });
}
