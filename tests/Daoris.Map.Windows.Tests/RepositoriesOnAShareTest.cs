using System.Diagnostics;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Windows;
using Daoris.Testing;
using Xunit;
using Xunit.Abstractions;

namespace Daoris.Map.Windows.Tests;

/// <summary>Repositories a person keeps on a share, registered by a drive's letter or by the share's name while whoever works there uses the other. These run
/// where DAORIS_SHARE names a folder this user can write on a mapped drive letter. Each works in one new folder there and removes it. Nothing else on the
/// share is read or changed, and no connection is made, ended or set.</summary>
sealed class ShareFactAttribute : FactAttribute
{
    public ShareFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DAORIS_SHARE") is not { Length: > 0 }) Skip = "DAORIS_SHARE is not set: no share is written";
    }
}

sealed class ShareRig : IAsyncDisposable
{
    readonly Scratch scratch = new("share ");
    readonly CancellationTokenSource bound = new(TimeSpan.FromMinutes(3));
    readonly GitFixture git;
    readonly ITestOutputHelper output;
    bool opened;

    ShareRig(ITestOutputHelper output)
    {
        this.output = output;
        var processes = new SystemProcesses();
        // The account behind a share is another one to Git here. Only this fixture's own programs are told to take that.
        git = new(processes, Ct, "-c", "safe.directory=*");
        Map = new(Home.Text, processes, TimeSpan.FromMinutes(3), Ct);
        Letter = new WindowsPaths().FromSystem(Environment.GetEnvironmentVariable("DAORIS_SHARE")!) / $"daoris-test-{Guid.NewGuid():N}";
    }

    public static async Task<ShareRig> OpenAsync(ITestOutputHelper output)
    {
        var rig = new ShareRig(output);
        await rig.Files.CreateFolderAsync(rig.Letter);
        rig.Share = (await rig.Files.StatAsync(rig.Letter))!.Value.Resolved!.Value;
        Assert.StartsWith("//", rig.Share.Text);
        Assert.NotEqual(rig.Letter, rig.Share);
        return rig;
    }

    public CancellationToken Ct => bound.Token;
    public SystemFiles Files { get; } = new();
    public MapRig Map { get; }

    /// <summary>The one folder on the share, by the drive's letter and by the share's name.</summary>
    public FilePath Letter { get; }
    public FilePath Share { get; private set; }

    FilePath Home => new WindowsPaths().FromSystem(scratch.Path);

    public async Task<string> Commit(FilePath repo, string version)
    {
        await File.WriteAllTextAsync($"{repo}/package.json", $$"""{"name":"{{repo.Name}}","version":"{{version}}"}""", Ct);
        await git.Run(repo, "add", ".");
        await git.Run(repo, "commit", "-q", "-m", version);
        return await git.Run(repo, "rev-parse", "HEAD");
    }

    /// <summary>Made here and copied, which takes a fraction of the time Git needs to make one there.</summary>
    public async Task<string> Make(string name, int manifests, params string[] init)
    {
        var (made, copy) = (Home / name, Letter / name);
        Directory.CreateDirectory(made.Text);
        await git.Run(made, ["init", "-q", "-b", "main", .. init]);
        await git.Run(made, "config", "user.name", "Test");
        await git.Run(made, "config", "user.email", "test@example.invalid");
        await File.WriteAllTextAsync($"{made}/daoris.json", "{}", Ct);
        for (var i = 0; i < manifests; i++)
        {
            Directory.CreateDirectory($"{made}/p{i}");
            await File.WriteAllTextAsync($"{made}/p{i}/package.json", $$"""{"name":"{{name}}{{i}}"}""", Ct);
        }
        var commit = await Commit(made, "1");
        Directory.CreateDirectory(copy.Text);
        foreach (var folder in Directory.EnumerateDirectories(made.Text, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(copy.Text + folder[made.Text.Length..]);
        foreach (var file in Directory.EnumerateFiles(made.Text, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Copy(file, copy.Text + file[made.Text.Length..]);
        }
        return commit;
    }

    public async Task Open(params string[] names)
    {
        opened = true;
        var (took, programs) = await Map.OpenAsync(git.Person, names);
        Say($"first look, {programs} Git programs", took);
    }

    public void Say(string what, TimeSpan? took) => output.WriteLine($"{what}: {(took is { } t ? $"{t.TotalMilliseconds:0} ms" : "never")}");

    public async Task<TimeSpan?> Told(string what, Task<TimeSpan?> until)
    {
        var took = await until;
        Say(what, took);
        return took;
    }

    public async ValueTask DisposeAsync()
    {
        if (opened) await Map.DisposeAsync();
        await Files.DeleteAsync(Letter, tree: true, CancellationToken.None);
        Assert.False(Directory.Exists(Letter.Text));
        bound.Dispose();
        scratch.Dispose();
    }
}

public sealed class RepositoriesOnAShareTest(ITestOutputHelper output)
{
    const int Manifests = 40;

    [ShareFact]
    public async Task Either_name_is_one_repository_and_a_commit_by_one_is_seen_by_the_other()
    {
        await using var rig = await ShareRig.OpenAsync(output);
        var map = rig.Map;
        await rig.Make("app", Manifests);
        await rig.Make("lib", Manifests, "--ref-format=reftable");
        await map.Register("app", rig.Letter / "app", "garden");
        await map.Register("lib", rig.Share / "lib", "garden");
        await rig.Open("app", "lib");
        async Task<int> Read(string name) => (await map.Coverage(name))!.Value.GetProperty("readers").GetProperty("npm").GetInt32();
        int[] counts = [await Read("app"), await Read("lib")];

        await map.Register("twin", rig.Share / "app", "garden");
        var refused = await rig.Told("the other name of a registered folder refused", map.Until(() => Task.FromResult(
            map.Broadcasts(ConfigurationService.Rejected).Any(m => m.Text!.Contains("already registered as app"))), 10));
        map.Unregister("twin");

        var byShare = await rig.Commit(rig.Share / "app", "2");
        var app = await rig.Told("commit by the share's name, registered by letter", map.Seen("app", byShare));
        var byLetter = await rig.Commit(rig.Letter / "lib", "2");
        var lib = await rig.Told("commit by letter, registered by the share's name", map.Seen("lib", byLetter));
        Assert.Multiple(
            () => Assert.Equal([Manifests + 1, Manifests + 1], counts),
            () => Assert.NotNull(refused),
            () => Assert.NotNull(app),
            () => Assert.NotNull(lib));
    }
}

public sealed class GitFolderOnAShareTest(ITestOutputHelper output)
{
    [ShareFact]
    public async Task Another_git_folder_is_followed_put_in_place_or_later_and_the_old_ones_are_let_go()
    {
        await using var rig = await ShareRig.OpenAsync(output);
        var (map, files) = (rig.Map, rig.Files);
        await rig.Make("app", 40);
        var second = await rig.Make("second", 0);
        var third = await rig.Make("third", 0);
        await map.Register("app", rig.Letter / "app", "garden");
        await rig.Open("app");
        async Task<string?> Failure() => (await map.Coverage("app"))?.GetProperty("failure").GetString();

        // Moved by the other name, and nothing committed after.
        var (there, old) = (rig.Share / "app" / ".git", rig.Share / "app" / ".git.old");
        var watches = map.Told(HalProtocol.OpenWatch);
        await files.MoveAsync(there, old);
        await files.MoveAsync(rig.Share / "second" / ".git", there);
        var placed = await rig.Told("another .git put in its place", map.Seen("app", second));
        var since = Stopwatch.StartNew();
        await files.DeleteAsync(old, tree: true, rig.Ct);
        rig.Say("the old .git deleted", since.Elapsed);
        // Everything in the folder goes into this one, all its manifests with it.
        var after = await rig.Told("commit of 41 manifests in the one put there", map.Seen("app", await rig.Commit(rig.Share / "app", "2")));
        var opened = map.Told(HalProtocol.OpenWatch) - watches;

        // Deleting the watched one ends its watch. The next is found by opening another.
        since.Restart();
        await files.DeleteAsync(there, tree: true, rig.Ct);
        rig.Say("the watched .git deleted", since.Elapsed);
        var missed = await rig.Told("said to be gone", map.Until(async () => await Failure() is not null));
        await files.MoveAsync(rig.Share / "third" / ".git", there);
        var back = await rig.Told("a .git put there after", map.Seen("app", third, 30));
        var again = await rig.Told("commit in that one", map.Seen("app", await rig.Commit(rig.Share / "app", "3")));

        // Nobody follows it any more, so the folder is the person's to move.
        map.Unregister("app");
        await map.Until(async () => await map.Coverage("app") is null);
        since.Restart();
        await files.MoveAsync(rig.Letter / "app", rig.Letter / "moved");
        rig.Say("the folder moved", since.Elapsed);
        Assert.Multiple(
            () => Assert.NotNull(placed),
            () => Assert.NotNull(after),
            () => Assert.Equal(1, opened),
            () => Assert.NotNull(missed),
            () => Assert.NotNull(back),
            () => Assert.NotNull(again));
    }
}
