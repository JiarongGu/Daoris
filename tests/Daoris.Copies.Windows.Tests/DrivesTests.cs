using System.Diagnostics;
using Daoris.Hal;
using Daoris.Hal.Git;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Copies.Windows.Tests;

/// <summary>Daoris's home on one drive and the repository on another, as they are where projects are kept off the system's drive. Most stand on one drive and are told
/// of two. Those on a <see cref="TestPlace"/> have the home really there.</summary>
public sealed class DrivesTests
{
    /// <summary>Tells everything under the home as really being on another drive, which is how Copies knows two drives apart. The files, the link and
    /// both Gits are real, on the one drive a test may write.</summary>
    sealed class HomeElsewhere(IFiles system, FilePath home, bool links = true) : FilesThrough(system)
    {
        public override async ValueTask<Entry?> StatAsync(FilePath path) => await base.StatAsync(path) is { } entry
            ? entry.Resolved?.RelativeTo(home, StringComparer.OrdinalIgnoreCase) is { } under ? entry with { Resolved = FilePath.Parse($"Q:/{under}") } : entry
            : null;

        public override ValueTask LinkFolderAsync(FilePath path, FilePath folder) => links ? base.LinkFolderAsync(path, folder)
            : ValueTask.FromException(new FileFault(FileFaultKind.Other, path, "this volume keeps no links"));
    }

    static async Task Served(bool links, Func<FilePath, FilePath, GitFixture, CopyClient, DateTimeOffset, CancellationToken, Task> test,
        bool throughLink = false, FilePath? there = null, FilePath? kept = null)
    {
        using var scratch = new Scratch("drives ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var (home, repo) = ((there ?? (throughLink ? root / "via" : root)) / "home", (kept ?? root) / "it's 活动");
        var span = TimeSpan.FromMinutes(1);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        var clock = TimeProvider.System;
        var system = new SystemProcesses();
        var files = new SystemFiles();
        // What is on a share is another account's to the person's own Git.
        var fixture = new GitFixture(system, ct, (there ?? kept) is null ? [] : ["-c", "safe.directory=*"]);
        if (throughLink)
        {
            await files.CreateFolderAsync(root / "actual");
            await files.LinkFolderAsync(root / "via", root / "actual");
        }
        await files.CreateFolderAsync(home);
        await files.CreateFolderAsync(repo);
        await fixture.InitAsync(repo);
        await File.WriteAllTextAsync($"{repo}/note", "one\ntwo\n", ct);
        await fixture.Run(repo, "-c", "core.autocrlf=false", "add", ".");
        await fixture.Run(repo, "commit", "-qm", "base");
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
        var running = (await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), throughLink || (there ?? kept) is not null ? files : new HomeElsewhere(files, home, links),
            system, null, 2, span, clock, ct, kept is null ? null : new GitRepositories(new WindowsPaths()), fixture.Person)).RunAsync();
        var handle = kernel.Attach(kernel.Members[1]);
        var serving = (await CopiesService.OpenAsync(handle, home.Text, 1 << 20, span, clock, ct, new WindowsPaths().Portable)).RunAsync();
        try { await test(home / "copies", repo, fixture, new(kernel.Attach(kernel.Members[2])), clock.GetUtcNow() + span, ct); }
        finally
        {
            await handle.DisposeAsync();
            await serving.WaitAsync(span);
            await kernel.DisposeAsync();
            await running.WaitAsync(span);
            if (throughLink) await files.DeleteAsync(root / "via");
            if (kept is not null) await files.DeleteAsync(repo, true);
        }
    }

    static async Task<CopyReturn> Return(CopyClient client, string id, DateTimeOffset by, CancellationToken ct)
    {
        await client.ReturnAsync(id, by, ct);
        return await client.ReturnAsync(id, by, ct);
    }

    [Fact]
    public Task A_checkout_reaches_its_repository_through_a_link_that_goes_back_with_it() => Linked(null);

    [PlaceFact("DAORIS_DRIVE")]
    public async Task Between_two_real_drives_the_checkout_reaches_its_repository_through_a_link_too()
    {
        await using var place = await TestPlace.OpenAsync("DAORIS_DRIVE");
        Assert.NotEqual(place.Real.Text[0], AppContext.BaseDirectory[0], (one, other) => char.ToUpperInvariant(one) == char.ToUpperInvariant(other));
        await Linked(place.Named);
    }

    static Task Linked(FilePath? there) => Served(true, async (copies, repo, git, client, by, ct) =>
    {
        var config = await File.ReadAllTextAsync($"{repo}/.git/config", ct);
        var held = await client.TakeAsync(new(repo.Text, "test", "main"), "build", by, ct);
        var work = FilePath.Parse(held.Path);
        // No drive is named where another system reads, and the repository's own side is as Git wrote it.
        Assert.Equal($"gitdir: ../{held.Id}.repository/worktrees/{held.Id}\n", await File.ReadAllTextAsync($"{work}/.git", ct));
        Assert.Equal($"{held.Path}/.git", (await File.ReadAllTextAsync($"{repo}/.git/worktrees/{held.Id}/gitdir", ct)).TrimEnd());
        Assert.Equal(config, await File.ReadAllTextAsync($"{repo}/.git/config", ct));
        // Git takes the link as the way there and goes by where it leads, so all it does afterwards is as in any checkout.
        Assert.Equal($"{repo}/.git/worktrees/{held.Id}", await git.Run(work, "rev-parse", "--git-dir"), ignoreCase: true);
        await File.WriteAllTextAsync($"{work}/note", "one\nsix\n", ct);
        await git.Run(work, "commit", "-qam", "here");
        if (Environment.GetEnvironmentVariable("DAORIS_WSL") is { Length: > 0 })
        {
            await Linux(ct, held.Path, "commit", "-q", "--allow-empty", "-m", "there");
            Assert.Empty(await Linux(ct, held.Path, "status", "--short"));
            Assert.Equal("there", await git.Run(work, "log", "-1", "--format=%s"));
        }
        var tip = await git.Run(work, "rev-parse", "HEAD");
        await File.WriteAllTextAsync($"{work}/left", "kept in a save", ct);

        var back = await Return(client, held.Id, by, ct);
        Assert.True(back.Pending is null, back.Pending);
        Assert.Equal("kept in a save", await git.Run(repo, "show", $"{back.Save}:left"));
        Assert.Equal(tip, await git.Run(repo, "rev-parse", held.Branch!));
        Assert.Empty(Directory.EnumerateFileSystemEntries(copies.Text));
        Assert.False(Directory.Exists($"{repo}/.git/worktrees/{held.Id}"));
        Assert.Empty(await git.Run(repo, "fsck", "--no-dangling"));
    }, there: there);

    [Fact]
    public Task A_home_reached_through_a_junction_keeps_the_same_registration_until_removal() => Served(true, async (copies, repo, git, client, by, ct) =>
    {
        var held = await client.TakeAsync(new(repo.Text, "test", "main"), "build", by, ct);
        Assert.Equal("one\ntwo", await git.Run(FilePath.Parse(held.Path), "show", "HEAD:note"));
        await File.WriteAllTextAsync($"{held.Path}/left", "keep", ct);
        var back = await Return(client, held.Id, by, ct);
        Assert.Null(back.Pending);
        Assert.Equal("keep", await git.Run(repo, "show", $"{back.Save}:left"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(copies.Text));
        Assert.False(Directory.Exists($"{repo}/.git/worktrees/{held.Id}"));
    }, throughLink: true);

    /// <summary>What stands at the link's place now is not the way to this checkout's registration.</summary>
    [Theory]
    [InlineData("another repository")]
    [InlineData("a folder")]
    public Task A_link_that_leads_elsewhere_stops_the_return_and_nothing_there_is_taken(string now) => Served(true, async (copies, repo, git, client, by, ct) =>
    {
        var held = await client.TakeAsync(new(repo.Text, "test", "main"), "build", by, ct);
        var link = FilePath.Parse($"{held.Path}.repository");
        var other = repo.Parent!.Value / "other";
        IFiles files = new SystemFiles();
        // It answers for the same registration, down to the names in it.
        await files.CreateFolderAsync(other / "worktrees" / held.Id);
        foreach (var file in Directory.GetFiles($"{repo}/.git/worktrees/{held.Id}")) File.Copy(file, $"{other}/worktrees/{held.Id}/{Path.GetFileName(file)}");
        await files.MoveAsync(link, copies / "aside");
        if (now == "a folder") await files.MoveAsync(other, link);
        else await files.LinkFolderAsync(link, other);

        var stopped = await Return(client, held.Id, by, ct);
        Assert.Contains("identity changed", stopped.Pending);
        Assert.True(File.Exists($"{held.Path}/note"));
        Assert.True(File.Exists($"{(now == "a folder" ? link : other)}/worktrees/{held.Id}/HEAD"));

        // Put right, the same return finishes.
        if (now == "a folder") await files.MoveAsync(link, other);
        else await files.DeleteAsync(link);
        await files.MoveAsync(copies / "aside", link);
        var back = await Return(client, held.Id, by, ct);
        Assert.True(back.Pending is null, back.Pending);
        Assert.Empty(Directory.EnumerateFileSystemEntries(copies.Text));
        Assert.True(File.Exists($"{other}/worktrees/{held.Id}/HEAD"));
    });

    [Fact]
    public Task Where_no_link_can_be_made_the_checkout_is_as_this_systems_Git_makes_it() => Unlinked(null);

    [PlaceTheory("DAORIS_SHARE")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_home_on_a_share_takes_and_returns_a_checkout_of_a_repository_on_a_drive(bool letter)
    {
        await using var place = await TestPlace.ShareAsync();
        await Unlinked(letter ? place.Named : place.Real);
    }

    static Task Unlinked(FilePath? there) => Served(false, async (copies, repo, git, client, by, ct) =>
    {
        var held = await client.TakeAsync(new(repo.Text, "test", "main"), "build", by, ct);
        Assert.Equal($"gitdir: {repo}/.git/worktrees/{held.Id}", (await File.ReadAllTextAsync($"{held.Path}/.git", ct)).TrimEnd());
        Assert.Equal([held.Id], Directory.EnumerateFileSystemEntries(copies.Text).Select(Path.GetFileName));
        var back = await Return(client, held.Id, by, ct);
        Assert.True(back is { Pending: null, Save: null }, back.Pending ?? back.Save);
        Assert.Empty(Directory.EnumerateFileSystemEntries(copies.Text));
    }, there: there);

    [PlaceFact("DAORIS_SHARE")]
    public async Task An_edit_right_after_the_hand_over_is_in_the_commit_though_a_share_dates_the_index()
    {
        await using var place = await TestPlace.ShareAsync();
        await Served(false, async (copies, repo, git, client, by, ct) =>
        {
            var held = await client.TakeAsync(new(repo.Text, "test", "main"), "build", by, ct);
            var note = $"{held.Path}/note";
            var since = DateTime.UtcNow - File.GetLastWriteTimeUtc(note);
            // Git takes a file of the same length and second for unchanged once its index is dated later, and the clock of a share can be ahead.
            await File.WriteAllTextAsync(note, (await File.ReadAllTextAsync(note, ct)).Replace("two", "six"), ct);
            await git.Run(FilePath.Parse(held.Path), "commit", "-qam", "here");
            Assert.Equal("one\nsix", await git.Run(repo, "show", $"{held.Branch}:note"));
            Assert.True(since >= TimeSpan.FromSeconds(1), $"The first edit could come {since.TotalMilliseconds:0} ms after the files were written.");
            // Its own Git can pass one over later too, staged and written again within a second. The save reads the file.
            var at = File.GetLastWriteTimeUtc(note);
            await File.WriteAllTextAsync(note, (await File.ReadAllTextAsync(note, ct)).Replace("six", "ten"), ct);
            File.SetLastWriteTimeUtc(note, at);
            var back = await Return(client, held.Id, by, ct);
            Assert.True(back.Pending is null, back.Pending);
            Assert.Equal("one\nten", await git.Run(repo, "show", $"{back.Save}:note"));
        }, kept: place.Named);
    }

    /// <summary>Git of WSL on a folder of this drive, mounted as WSL does by default. It runs only where the person chose to have a distribution started.</summary>
    static async Task<string> Linux(CancellationToken ct, string folder, params string[] args)
    {
        var there = $"/mnt/{char.ToLowerInvariant(folder[0])}{folder[2..]}";
        var info = new ProcessStartInfo("wsl.exe", ["--cd", "/", "-e", "git", "-c", $"safe.directory={there}", "-c", "user.name=T", "-c", "user.email=t@example.invalid",
            "-C", there, .. args]) { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        using var program = Process.Start(info)!;
        var said = await Task.WhenAll(program.StandardOutput.ReadToEndAsync(ct), program.StandardError.ReadToEndAsync(ct));
        await program.WaitForExitAsync(ct);
        Assert.True(program.ExitCode == 0, said[1]);
        return said[0].TrimEnd();
    }
}
