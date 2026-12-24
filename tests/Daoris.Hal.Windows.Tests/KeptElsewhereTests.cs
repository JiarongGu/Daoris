using Daoris.Hal.Wsl;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>What a stat tells of files another system keeps: the owner's home in a distribution where DAORIS_WSL is set, and a mapped share where DAORIS_SHARE names a folder
/// this user can write there. Each case makes one folder of its own and removes it, and reads nothing else there.</summary>
public sealed class KeptElsewhereTests
{
    sealed class PlaceFactAttribute : FactAttribute
    {
        public PlaceFactAttribute(string place)
        {
            if (Environment.GetEnvironmentVariable(place) is not { Length: > 0 }) Skip = $"{place} is not set: nothing is written there";
        }
    }

    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly WindowsPlatform Platform = new();

    [PlaceFact("DAORIS_WSL")]
    public async Task In_a_distribution_an_edit_with_its_time_put_back_and_another_file_in_the_place_are_told()
    {
        var sites = Platform.Processes.Sites!;
        var id = sites.List()[0].Id;
        var site = Assert.IsType<SiteResult.Read>(await sites.OpenAsync(id, false, default)).Reading;
        var there = $"{site.Home}/_fixtures";
        await Tells(FilePath.Parse(site.Roots.First(r => r.There.Length == 0).Here + there), async (folder, script) =>
        {
            // By a program there: Windows takes no part in the write.
            var started = Platform.Processes.Start(new("/bin/sh", ["-ec", script], site.Environment, FilePath.Parse($"{there}/{folder.Name}")) { Site = id });
            await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
            await tree.Input.DisposeAsync();
            Assert.Equal(0, (await tree.Exited.WaitAsync(Bound)).Code);
        });
    }

    [PlaceFact("DAORIS_SHARE")]
    public Task On_a_share_an_edit_with_its_time_put_back_and_another_file_in_the_place_are_told() =>
        Tells(new WindowsPaths().FromSystem(Environment.GetEnvironmentVariable("DAORIS_SHARE")!), null);

    static async Task Tells(FilePath place, Func<FilePath, string, Task>? inside)
    {
        var files = Platform.Files;
        var folder = place / $"daoris-test-{Guid.NewGuid():N}";
        await files.CreateFolderAsync(folder);
        try
        {
            var (at, native) = (folder / "page.txt", (folder / "page.txt").Text);
            File.WriteAllText(native, "one");
            var before = (await files.StatAsync(at))!.Value;
            Assert.Equal((at, EntryKind.File, 3L, false), (before.Path, before.Kind, before.Length, before.Link));
            Assert.Equal(File.GetLastWriteTimeUtc(native), before.Modified.UtcDateTime);
            Assert.NotNull(before.Identity);
            Assert.NotNull(before.Changed);
            Assert.Null(before.Now);   // the clock that gave it is there

            // Writes within one tick of the clock there carry one time.
            Entry edited;
            var end = DateTime.UtcNow + Bound;
            do
            {
                if (inside is not null) await inside(folder, "touch -r page.txt time; printf two > page.txt; touch -r time page.txt");
                else
                {
                    File.WriteAllText(native, "two");
                    File.SetLastWriteTimeUtc(native, before.Modified.UtcDateTime);
                }
                edited = (await files.StatAsync(at))!.Value;
            }
            while (edited.Changed == before.Changed && DateTime.UtcNow < end);
            Assert.Equal((before.Length, before.Modified, before.Identity), (edited.Length, edited.Modified, edited.Identity));
            Assert.True(edited.Changed > before.Changed);

            File.WriteAllText($"{native}.new", "six");
            File.SetLastWriteTimeUtc($"{native}.new", before.Modified.UtcDateTime);
            using (var open = files.OpenRead(at))
            {
                // While a reader has it open, no program of Windows puts another in its place there. One inside does, and the reader keeps what it opened.
                Assert.Equal(FileFaultKind.Denied, (await Assert.ThrowsAsync<FileFault>(() => files.MoveAsync(folder / "page.txt.new", at).AsTask())).Kind);
                if (inside is not null) await inside(folder, "mv page.txt.new page.txt");
                Assert.Equal("two", await new StreamReader(open).ReadToEndAsync());
            }
            if (inside is null) await files.MoveAsync(folder / "page.txt.new", at);
            var another = (await files.StatAsync(at))!.Value;
            Assert.Equal((before.Length, before.Modified), (another.Length, another.Modified));
            Assert.NotEqual(before.Identity, another.Identity);

            var itself = (await files.StatAsync(folder))!.Value;
            Assert.Equal((EntryKind.Folder, 0L, (DateTimeOffset?)null), (itself.Kind, itself.Length, itself.Changed));
            Assert.StartsWith("//", itself.Resolved!.Value.Text);
            Assert.Null(await files.StatAsync(folder / "none.txt"));
        }
        finally { await files.DeleteAsync(folder, tree: true); }
        Assert.Null(await files.StatAsync(folder));
    }
}
