using Daoris.Host;
using Daoris.Kernel;
using Daoris.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Daoris.Desktop.Tests;

/// <summary>A new build started over the home of an earlier one (note 227), as somebody does who has unpacked it: real files and the system both entries run on, up to the dialog itself.</summary>
public sealed class EarlierHomeTests : IDisposable
{
    readonly Scratch scratch = new();
    readonly Catalogue words = new("en");
    string Named => Path.Combine(scratch.Path, "Daoris");
    string Beside(int version) => $"{Named}-{version}";

    public void Dispose() => scratch.Dispose();

    static void Keep(string folder, int version, params string[] from)
    {
        Directory.CreateDirectory(Path.Combine(folder, "conversations", "7"));
        File.WriteAllText(Path.Combine(folder, "conversations", "7", "list.txt"), $"oak {version}");
        // As an import that is done leaves it: where it came from, then its words.
        if (from.Length > 0) File.WriteAllLines(Path.Combine(folder, "imported.txt"), [.. from, "", "The earlier home is here."]);
        using (new SqliteStore(Path.Combine(folder, "record.db"))) { }
        using var db = new SqliteConnection($"Data Source={Path.Combine(folder, "record.db")};Pooling=False");
        db.Open();
        using var set = db.CreateCommand();
        set.CommandText = $"UPDATE meta SET value='{version}' WHERE key='version'";
        Assert.Equal(1, set.ExecuteNonQuery());
    }

    async Task<(string Home, string? Into)> Opening()
    {
        var (home, into) = await Home.OpeningAsync(Drivers.Installed.Platform, Named);
        return (home.Folder, into?.Folder);
    }

    async Task<EarlierHome.Outcome> Import(CancellationToken quit = default)
    {
        var (home, into) = await Home.OpeningAsync(Drivers.Installed.Platform, Named);
        return await EarlierHome.ImportAsync(Drivers.Installed.Start(home), into!, words, _ => { }, quit);
    }

    [Fact]
    public async Task An_earlier_home_is_brought_beside_itself_and_the_next_start_opens_that()
    {
        Keep(Named, SqliteStore.Version - 1);
        var record = File.ReadAllBytes(Path.Combine(Named, "record.db"));
        Assert.Equal((Named, Beside(SqliteStore.Version)), await Opening());

        var outcome = await Import();
        Assert.True(outcome.Done, outcome.Text);
        Assert.Contains(Beside(SqliteStore.Version), outcome.Text);
        // Nobody is sent to a setting for it, here or in what stays to be read later.
        Assert.DoesNotContain("DAORIS_HOME", outcome.Text + File.ReadAllText(Path.Combine(Beside(SqliteStore.Version), "imported.txt")));

        Assert.Equal((Beside(SqliteStore.Version), null), await Opening());
        Assert.Equal($"oak {SqliteStore.Version - 1}", File.ReadAllText(Path.Combine(Beside(SqliteStore.Version), "conversations", "7", "list.txt")));
        Assert.Equal(record, File.ReadAllBytes(Path.Combine(Named, "record.db")));
        Assert.Equal(["conversations", "record.db"], Directory.GetFileSystemEntries(Named).Select(Path.GetFileName).Order());
        // The person clears the earlier folder once all is well.
        Directory.Delete(Named, recursive: true);
        Assert.Equal((Beside(SqliteStore.Version), null), await Opening());
    }

    static (string, DateTime)[] Seen(string folder) => [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Prepend(folder)
        .Select(at => (at, Directory.GetLastWriteTimeUtc(at))).Order()];

    [Fact]
    public async Task The_home_that_was_named_opens_whenever_this_build_can_open_it()
    {
        Assert.Equal((Named, null), await Opening());
        Assert.False(Directory.Exists(Named));
        Keep(Named, SqliteStore.Version);
        Keep(Beside(SqliteStore.Version), SqliteStore.Version, Named);
        var before = Seen(scratch.Path);
        Assert.Equal((Named, null), await Opening());
        // Finding out writes nothing, so a start does not do its own checks twice.
        Assert.Equal(before, Seen(scratch.Path));
        // Open already: the start brings that window forward.
        using (new SqliteStore(Path.Combine(Named, "record.db"))) Assert.Equal((Named, null), await Opening());
        // Damaged: the start says so.
        File.WriteAllText(Path.Combine(Named, "record.db"), new string('x', 5000));
        Assert.Equal((Named, null), await Opening());
    }

    [Fact]
    public async Task Another_home_that_only_has_the_name_is_neither_opened_nor_written_into()
    {
        var other = Beside(SqliteStore.Version);
        Keep(other, SqliteStore.Version);
        // Nothing was ever kept under the name.
        Assert.Equal((Named, null), await Opening());
        Keep(Named, SqliteStore.Version - 1);
        Assert.Equal((Named, other + "-2"), await Opening());
        // It was brought from somewhere else, and only speaks of this one.
        File.WriteAllLines(Path.Combine(other, "imported.txt"), [Named + "-old", "", Named]);
        var before = Seen(other);
        Assert.Equal((Named, other + "-2"), await Opening());
        Assert.True((await Import()).Done);
        Assert.Equal((other + "-2", null), await Opening());
        Assert.Equal(before, Seen(other));
        // Clearing the unrelated folder later must not make the imported one disappear.
        Directory.Delete(other, recursive: true);
        Assert.Equal((other + "-2", null), await Opening());
    }

    [Fact]
    public async Task The_newest_home_brought_along_goes_on_and_is_known_by_the_first_name_after_the_next_import_too()
    {
        Keep(Named, 43);
        Keep(Beside(44), 44, Named);
        Keep(Beside(45), 45, Beside(44), Named);
        Keep(Beside(SqliteStore.Version + 1), SqliteStore.Version + 1, Named);
        Assert.Equal((Beside(45), Beside(SqliteStore.Version)), await Opening());
        Assert.True((await Import()).Done);
        Assert.Equal((Beside(SqliteStore.Version), null), await Opening());
        Assert.Equal("oak 45", File.ReadAllText(Path.Combine(Beside(SqliteStore.Version), "conversations", "7", "list.txt")));
    }

    [Fact]
    public async Task A_home_the_earlier_build_has_open_is_not_copied_and_its_new_one_opens_beside_it()
    {
        Keep(Named, SqliteStore.Version - 1);
        var system = Drivers.Installed.Platform;
        var (held, _) = await system.Files.TryHoldAsync(system.Paths.FromSystem(Path.Combine(Named, "host.lock")), new Dictionary<string, string>());
        using (held)
        {
            var outcome = await Import();
            Assert.False(outcome.Done);
            Assert.Contains("Quit", outcome.Text);
            Assert.False(Directory.Exists(Beside(SqliteStore.Version)));
        }
        Assert.True((await Import()).Done);
        (held, _) = await system.Files.TryHoldAsync(system.Paths.FromSystem(Path.Combine(Named, "host.lock")), new Dictionary<string, string>());
        using (held) Assert.Equal((Beside(SqliteStore.Version), null), await Opening());
    }

    [Fact]
    public async Task A_stopped_import_leaves_nothing_and_one_that_was_cut_off_says_what_to_clear()
    {
        Keep(Named, SqliteStore.Version - 1);
        var stopped = await Import(new CancellationToken(true));
        Assert.Equal((false, "", 0, false), (stopped.Done, stopped.Text, stopped.Named.Count, Directory.Exists(Beside(SqliteStore.Version))));

        // The machine went off in the middle.
        Keep(Beside(SqliteStore.Version), SqliteStore.Version);
        var mark = Path.Combine(Beside(SqliteStore.Version), "import.unfinished");
        File.WriteAllText(mark, "");
        Assert.Equal((Named, Beside(SqliteStore.Version)), await Opening());
        var again = await Import();
        Assert.False(again.Done);
        Assert.Contains(mark, again.Text);
        Assert.Contains("Delete the folder", again.Text);
        Assert.True(File.Exists(mark));
    }
}
