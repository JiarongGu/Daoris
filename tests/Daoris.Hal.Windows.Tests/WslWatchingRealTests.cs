using System.Text;
using System.Threading.Channels;
using Daoris.Hal.Wsl;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>A watch of a distribution's own files, changed from inside it and from here. Each test keeps to a folder of its own under `_fixtures` in the
/// owner's home there and removes it. They run only where DAORIS_WSL is set, as <see cref="WslRealTests"/> do, and end no distribution.</summary>
public sealed class WslWatchingRealTests : IAsyncLifetime
{
    sealed class WslFactAttribute : FactAttribute
    {
        public WslFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("DAORIS_WSL") is not { Length: > 0 }) Skip = "DAORIS_WSL is not set: no distribution is started";
            else if (WslSites.Registered().Count == 0) Skip = "no distribution is registered here";
        }
    }

    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly WindowsPlatform Platform = new();
    static readonly IProcesses Processes = Platform.Processes;
    static readonly IFiles Files = Platform.Files;
    static readonly Lazy<Task<(string Id, SiteReading Site)>> Opened = new(async () =>
    {
        var sites = Assert.IsAssignableFrom<ISites>(Processes.Sites);
        var id = sites.List()[0].Id;
        var opened = await sites.OpenAsync(id, false, default);
        return (id, (opened as SiteResult.Read)?.Reading ?? throw new InvalidOperationException(((SiteResult.NotRead)opened).Detail));
    });

    string id = "", there = "";
    SiteReading site = null!;
    FilePath fixtures, root;

    public async Task InitializeAsync()
    {
        (id, site) = await Opened.Value;
        var name = $"inlet-events-{Guid.NewGuid():N}";
        there = $"{site.Home}/_fixtures/{name}";
        fixtures = FilePath.Parse(site.Roots.First(r => r.There.Length == 0).Here + site.Home + "/_fixtures");
        root = fixtures / name;
        await Files.CreateFolderAsync(root / "seen");
    }

    public async Task DisposeAsync()
    {
        await Sh("rm -rf ./*");   // from inside: a test can leave thousands of files
        await Files.DeleteAsync(root, tree: true);
    }

    [WslFact]
    public async Task A_native_checkout_keeps_its_identity_when_moved_aside_and_can_be_returned_by_that_identity()
    {
        var copy = root / "seen";
        var aside = root / "aside";
        var identity = (await Files.StatAsync(copy))?.Identity;
        Assert.NotNull(identity);
        await Files.MoveAsync(copy, aside);
        Assert.Equal(identity, (await Files.StatAsync(aside))?.Identity);
        await Files.DeleteAsync(aside, tree: true, identity: identity);
        Assert.Null(await Files.StatAsync(aside));
    }

    async Task<string> Sh(string script)
    {
        var started = Processes.Start(new("/bin/sh", ["-ec", script.ReplaceLineEndings("\n")], site.Environment, FilePath.Parse(there)) { Site = id });
        await using var tree = ((StartResult.Started)started).Tree;
        await tree.Input.DisposeAsync();
        var (output, error) = (new StreamReader(tree.Output, Encoding.UTF8).ReadToEndAsync(), new StreamReader(tree.Error, Encoding.UTF8).ReadToEndAsync());
        var exit = await tree.Exited.WaitAsync(Bound);
        Assert.True(exit.Code == 0, await error);
        return (await output).Trim();
    }

    /// <summary>What runs there in the watched folder or below: the watch's own program, by its id.</summary>
    Task<string> Watchers() => Sh("""
        for p in /proc/[0-9]*; do
          [ "$p" = "/proc/$$" ] || case $(readlink "$p/cwd" 2>/dev/null) in "$PWD"/*) printf '%s ' "${p#/proc/}" ;; esac
        done
        """);

    /// <summary>Takes changes until each of these was told, in any order.</summary>
    static async Task<List<Change>> Told(IWatch watch, params Change[] wanted)
    {
        var (taken, missing) = (new List<Change>(), wanted.ToHashSet());
        using var bound = new CancellationTokenSource(Bound);
        try
        {
            while (missing.Count > 0)
            {
                taken.Add(await watch.Changes.ReadAsync(bound.Token));
                missing.Remove(taken[^1]);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ChannelClosedException)
        {
            Assert.Fail($"never told: {string.Join(", ", missing)}; told: {string.Join(", ", taken.TakeLast(20))}");
        }
        return taken;
    }

    static Change Touched(FilePath path) => new Change.Touched(path);
    static Change Rescan(FilePath path) => new Change.Rescan(path);

    [WslFact]
    public async Task Files_and_folders_made_changed_renamed_and_removed_on_either_side_are_told_by_their_place()
    {
        var seen = root / "seen";
        await Sh("mkdir -p outside/deep seen/old/deep");
        await using var watch = Files.Watch(seen, most: 1000);
        await watch.Ready.WaitAsync(Bound);

        await Sh("echo 1 > seen/创建.txt");
        await Told(watch, Touched(seen / "创建.txt"));
        await Sh("mv seen/创建.txt seen/改名.txt");
        await Told(watch, Touched(seen / "创建.txt"), Touched(seen / "改名.txt"));
        await Sh("rm seen/改名.txt; echo 2 > seen/old/deep/a");
        await Told(watch, Touched(seen / "改名.txt"), Touched(seen / "old" / "deep" / "a"));

        // A name Windows cannot hold is told as Windows spells it, so its reader finds it.
        await Sh("echo odd > 'seen/a:b?.txt'");
        var odd = Assert.IsType<Change.Touched>((await Told(watch, Touched(seen / "a\uF03Ab\uF03F.txt")))[^1]);
        Assert.Equal("odd\n", Encoding.UTF8.GetString((await Files.ReadAsync(odd.Path))!));

        // A folder made, moved in or renamed is looked at whole, and from then on by its new name.
        await Sh("mkdir -p seen/new/below; mv outside seen/in; mv seen/old seen/renamed");
        await Told(watch, Rescan(seen / "new"), Rescan(seen / "in"), Touched(seen / "old"), Rescan(seen / "renamed"));
        await Sh("echo 3 | tee seen/new/below/a seen/in/deep/a seen/renamed/deep/b > /dev/null");
        await Told(watch, Touched(seen / "new" / "below" / "a"), Touched(seen / "in" / "deep" / "a"), Touched(seen / "renamed" / "deep" / "b"));

        // What left is no longer told.
        await Sh("mv seen/in outside; echo 4 > outside/deep/after; echo 5 > seen/last");
        Assert.DoesNotContain(Touched(seen / "in" / "deep" / "after"), await Told(watch, Touched(seen / "in"), Touched(seen / "last")));

        await Files.WriteWholeAsync(seen / "from-here.txt", new byte[] { 1 });
        await Files.DeleteAsync(seen / "new", tree: true);
        await Told(watch, Touched(seen / "from-here.txt"), Touched(seen / "new"));
    }

    [WslFact]
    public async Task More_changes_than_the_system_keeps_are_one_rescan_after_which_folders_made_meanwhile_are_watched()
    {
        var seen = root / "seen";
        await using var watch = Files.Watch(seen, most: 100_000);   // the reader keeps up, so the loss is the system's
        await watch.Ready.WaitAsync(Bound);
        var watcher = await Watchers();
        Assert.NotEqual("", watcher);
        await Sh($$"""
            kill -STOP {{watcher}}
            python3 -c 'for i in range(9000): open("seen/%d" % i, "w").write("x")'
            mkdir -p seen/late/below
            kill -CONT {{watcher}}
            """);
        await Told(watch, Rescan(seen));
        var told = Told(watch, Touched(seen / "late" / "below" / "a"));   // read meanwhile: a rescan that waits stands for what follows it
        await Sh("for i in 1 2 3 4 5; do echo $i > seen/late/below/a; sleep 0.1; done");
        await told;
    }

    [WslFact]
    public async Task A_watched_folder_is_followed_when_it_moves_and_ends_the_watch_when_it_is_removed()
    {
        var seen = root / "seen";
        await using var watch = Files.Watch(seen, most: 1000);
        await watch.Ready.WaitAsync(Bound);
        await Sh("mkdir aside; mv seen aside/moved; mkdir aside/moved/sub; echo 1 > aside/moved/sub/a");
        await Told(watch, Rescan(seen / "sub"));
        await Sh("echo 2 > aside/moved/sub/b");
        await Told(watch, Touched(seen / "sub" / "b"));

        await Files.DeleteAsync(root / "aside" / "moved", tree: true);
        await foreach (var change in watch.Changes.ReadAllAsync(new CancellationTokenSource(Bound).Token))
            if (change is Change.Ended { Why: var why })
            {
                Assert.Equal((FileFaultKind.NotFound, seen), (why.Kind, why.Path));
                Assert.False(await watch.Changes.WaitToReadAsync());
                Assert.Equal("", await Watchers());
                return;
            }
        Assert.Fail("the watch completed without its end");
    }

    [WslFact]
    public async Task A_watch_let_go_leaves_nothing_there_and_one_whose_program_dies_says_so()
    {
        var seen = root / "seen";
        var watch = Files.Watch(seen, most: 10);
        await watch.Ready.WaitAsync(Bound);
        var waiting = watch.Changes.WaitToReadAsync().AsTask();
        Assert.NotEqual("", await Watchers());
        Assert.False(waiting.IsCompleted);   // nothing changed: it waits
        await watch.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.False(await waiting.WaitAsync(Bound));
        Assert.Equal("", await Watchers());

        await using var other = Files.Watch(seen, most: 10);
        await other.Ready.WaitAsync(Bound);
        await Sh($"kill -KILL {await Watchers()}");
        var ended = Assert.IsType<Change.Ended>(await other.Changes.ReadAsync(new CancellationTokenSource(Bound).Token));
        Assert.Equal((FileFaultKind.Other, seen), (ended.Why.Kind, ended.Why.Path));
        await other.Changes.Completion.WaitAsync(Bound);
    }

    [WslFact]
    public async Task What_cannot_be_watched_there_is_refused_with_the_reason()
    {
        await Sh("echo 1 > file; mkdir closed; chmod 000 closed");
        async Task<FileFault> Refused(IWatch watch)
        {
            await using (watch) return await Assert.ThrowsAsync<FileFault>(() => watch.Ready.WaitAsync(Bound));
        }
        Assert.Equal(FileFaultKind.NotFound, (await Refused(Files.Watch(root / "not-there", most: 10))).Kind);
        Assert.Equal(FileFaultKind.Taken, (await Refused(Files.Watch(root / "file", most: 10))).Kind);
        try { Assert.Equal(FileFaultKind.Denied, (await Refused(Files.Watch(root / "closed", most: 10))).Kind); }
        finally { await Sh("chmod 700 closed"); }

        // A drive of Windows, which Windows changes without Linux being told. Asked for by its place there: some versions refuse it before that.
        var drive = FilePath.Parse(site.Roots.First(r => r.Here.Length == 2).There);
        var named = WslSites.Registered().First(s => s.Id == id);
        Assert.Contains("own path", (await Refused(WslSites.Watch(Processes.Start, named, drive, root, 10, TimeProvider.System))).Message);
    }
}
