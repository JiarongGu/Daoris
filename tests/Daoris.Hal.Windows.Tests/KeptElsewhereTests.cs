using System.Diagnostics;
using System.Reflection;
using System.Text;
using Daoris.Hal.Wsl;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>Files another system keeps: the owner's home in a distribution where DAORIS_WSL is set, and a mapped share where DAORIS_SHARE names a folder
/// this user can write there. Each case makes one folder of its own and removes it, and reads nothing else there.</summary>
public sealed class KeptElsewhereTests
{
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
    public async Task On_a_share_an_edit_with_its_time_put_back_and_another_file_in_the_place_are_told()
    {
        await using var place = await TestPlace.ShareAsync();
        await Tells(place.Named, null);
    }

    sealed class OnAShare(FilePath root) : FilesChecks
    {
        protected override (IFiles Files, FilePath Root) Open() => (Platform.Files, root);
    }

    /// <summary>Every check of the files contract, but that a file is replaced while a reader has it open: a share refuses that, as the case above holds.</summary>
    public static TheoryData<string, bool> Contract()
    {
        var rows = new TheoryData<string, bool>();
        foreach (var check in typeof(FilesChecks).GetMethods().Where(m => m.IsDefined(typeof(FactAttribute))))
            if (check.Name != nameof(FilesChecks.A_reader_holding_a_file_keeps_what_it_opened_and_does_not_block_a_move_over_it_or_a_whole_write))
                foreach (var letter in new[] { true, false }) rows.Add(check.Name, letter);
        return rows;
    }

    [PlaceTheory("DAORIS_SHARE")]
    [MemberData(nameof(Contract))]
    public async Task A_share_keeps_the_files_contract_by_its_letter_and_by_its_name(string check, bool letter)
    {
        var run = typeof(FilesChecks).GetMethod(check)!;
        object[][] given = [.. run.GetCustomAttributes<InlineDataAttribute>().SelectMany(row => row.GetData(run))];
        foreach (var arguments in given.Length == 0 ? [[]] : given)
        {
            await using var place = await TestPlace.ShareAsync();
            await (Task)run.Invoke(new OnAShare(letter ? place.Named : place.Real), arguments)!;
        }
    }

    /// <summary>A path past the system's usual length, a file that is read-only as Git's objects are, and moves from one of the share's names to the other.</summary>
    [PlaceFact("DAORIS_SHARE")]
    public async Task On_a_share_a_deep_tree_is_written_moved_between_its_two_names_and_deleted()
    {
        await using var place = await TestPlace.ShareAsync();
        var files = Platform.Files;
        var below = string.Join('/', Enumerable.Range(0, 6).Select(i => new string((char)('a' + i), 50)));
        await files.CreateFolderAsync(place.Real / "tree" / below);
        await files.WriteWholeAsync(place.Real / "tree" / below / "活动 note.txt", new byte[] { 1 });
        await files.MoveAsync(place.Real / "tree", place.Named / "moved");
        var note = place.Named / "moved" / below / "note";
        await files.MoveAsync(place.Real / "moved" / below / "活动 note.txt", note);
        Assert.Equal(1, (await files.StatAsync(note))!.Value.Length);
        File.SetAttributes(WindowsPaths.Verbatim(note), FileAttributes.ReadOnly);
        await files.DeleteAsync(place.Real / "moved", tree: true);
        Assert.Null(await files.StatAsync(place.Named / "moved"));
    }

    /// <summary>The server dates what is written there. With its clock behind this one, a holder seems to have begun after its own file.</summary>
    [PlaceFact("DAORIS_SHARE")]
    public async Task On_a_share_a_running_holder_keeps_a_file_the_clock_there_dates_before_it_began()
    {
        await using var place = await TestPlace.ShareAsync();
        var path = place.Named / "land.lock";
        var says = new Dictionary<string, string> { ["branch"] = "tool" };
        var written = HeldFile.By(Environment.ProcessId, says);   // as a tool outside Daoris holds one: no handle kept
        await Platform.Files.WriteWholeAsync(path, written);
        using var itself = Process.GetCurrentProcess();
        File.SetLastWriteTimeUtc(path.Text, itself.StartTime.ToUniversalTime().AddMinutes(-1));
        var (hold, holder) = await Platform.Files.TryHoldAsync(path, says);
        hold?.Dispose();
        Assert.Equal((null, Encoding.UTF8.GetString(written)), (hold, holder));
    }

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
