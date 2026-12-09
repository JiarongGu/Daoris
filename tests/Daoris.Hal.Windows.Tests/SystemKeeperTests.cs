using System.Security.Cryptography;
using System.Text;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The key on Windows, against the system's own data protection and files.</summary>
public sealed class SystemKeeperTests : IDisposable
{
    static readonly byte[] Token = Encoding.UTF8.GetBytes("a token the owner pasted");
    readonly Scratch scratch = new();

    string KeysFolder => scratch.Sub("keys");   // not there yet: the keeper makes it
    string KeyFile => Path.Combine(KeysFolder, "key");
    FilePath Folder => FilePath.Parse(KeysFolder);

    static async Task<Kept.Key> Key(Task<Kept> asked) => Assert.IsType<Kept.Key>(await asked);
    static Task<Kept> Ask(FilePath folder) => new SystemKeeper(folder).KeyAsync().AsTask();
    static Task<Kept> Replace(FilePath folder, string found) => new SystemKeeper(folder).ReplaceAsync(found).AsTask();

    /// <summary>What the owner is shown of a key file: the first 16 bytes of its SHA-256.</summary>
    static string Hash(byte[] file) => Convert.ToHexStringLower(SHA256.HashData(file), 0, 16);

    public void Dispose() => scratch.Dispose();

    [Fact]
    public async Task The_key_is_made_once_and_a_value_sealed_in_one_run_opens_in_the_next()
    {
        var value = Assert.IsType<SealResult.Sealed>(await new Sealing(new SystemKeeper(Folder)).SealAsync(Token, "p")).Value;
        Assert.Equal(Token, Assert.IsType<OpenResult.Opened>(await new Sealing(new SystemKeeper(Folder)).OpenAsync(value, "p")).Value);
        Assert.Equal(["key"], Directory.GetFiles(KeysFolder).Select(Path.GetFileName));   // the key alone: no temp left
    }

    /// <summary>Spoils the key file in the folder as the system would no longer open it: its blob's master key altered, at 29
    /// after the file's 5-byte head and DPAPI's own 24 (what another user's, another machine's or a reset password's blob is
    /// to this user); its last byte altered; its last byte cut; the blob cut away, the head alone left; its version made
    /// one no build wrote; or another file in its place.</summary>
    static byte[] Spoil(string folder, string how)
    {
        var file = Path.Combine(folder, "key");
        var bytes = File.ReadAllBytes(file);
        bytes = how switch
        {
            "another user's" => [.. bytes[..29], (byte)(bytes[29] ^ 0xFF), .. bytes[30..]],
            "damaged" => [.. bytes[..^1], (byte)(bytes[^1] ^ 0xFF)],
            "cut" => bytes[..^1],
            "the head alone" => bytes[..5],
            "version 0" => [.. bytes[..4], 0, .. bytes[5..]],
            _ => Encoding.UTF8.GetBytes("not a key"),
        };
        File.WriteAllBytes(file, bytes);
        return bytes;
    }

    [Theory]
    [InlineData("another user's", false)]
    [InlineData("damaged", true)]
    [InlineData("cut", true)]
    [InlineData("the head alone", true)]
    [InlineData("version 0", true)]
    [InlineData("another file", true)]
    public async Task A_key_the_system_will_not_open_is_refused_and_left_as_it_is(string how, bool damaged)
    {
        await Key(Ask(Folder));
        var lost = Spoil(KeysFolder, how);
        var refused = Assert.IsType<Kept.Refused>(await Ask(Folder));
        Assert.Equal((damaged, Hash(lost)), (refused.Damaged, refused.Found));
        Assert.IsType<Kept.Refused>(await Ask(Folder));
        Assert.Equal(lost, File.ReadAllBytes(KeyFile));
        Assert.Equal(["key"], Directory.GetFiles(KeysFolder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task A_replace_sets_the_refused_key_aside_whole_and_makes_a_new_one_named_until_the_aside_is_removed()
    {
        var old = await Key(Ask(Folder));
        var lost = Spoil(KeysFolder, "another user's");
        var found = Assert.IsType<Kept.Refused>(await Ask(Folder)).Found;
        var made = await Key(Replace(Folder, found));
        Assert.NotEqual(old.Value.Id, made.Value.Id);
        var aside = (Folder / $"key.{found}.aside").Text;
        Assert.Equal([aside], made.SetAside);
        Assert.Equal(lost, File.ReadAllBytes(aside));
        var later = await Key(Ask(Folder));   // another run: still told, until the owner removes it
        Assert.Equal((made.Value.Id, aside), (later.Value.Id, Assert.Single(later.SetAside)));
        File.Delete(aside);
        Assert.Empty((await Key(Ask(Folder))).SetAside);
    }

    [Fact]
    public async Task A_keeper_that_has_opened_its_key_follows_its_file_spoiled_and_then_replaced_elsewhere()
    {
        var keeper = new SystemKeeper(Folder);
        var first = await Key(keeper.KeyAsync().AsTask());
        Assert.Equal(first.Value.Id, (await Key(keeper.KeyAsync().AsTask())).Value.Id);
        Spoil(KeysFolder, "another user's");
        var found = Assert.IsType<Kept.Refused>(await keeper.KeyAsync()).Found;
        var made = await Key(Replace(Folder, found));   // another run replaces it
        Assert.Equal(made.Value.Id, (await Key(keeper.KeyAsync().AsTask())).Value.Id);
    }

    [Fact]
    public async Task A_replace_while_another_program_holds_the_key_file_moves_nothing_and_says_so()
    {
        await Key(Ask(Folder));
        Spoil(KeysFolder, "another user's");
        var found = Assert.IsType<Kept.Refused>(await Ask(Folder)).Found;
        using (new FileStream(KeyFile, FileMode.Open, FileAccess.Read, FileShare.Read))   // a scanner's hold, which shares no delete
            Assert.IsType<Kept.Unavailable>(await Replace(Folder, found));
        Assert.Equal(["key"], Directory.GetFiles(KeysFolder).Select(Path.GetFileName));
        Assert.IsType<Kept.Key>(await Replace(Folder, found));   // once it lets go the replace goes through
    }

    [Fact]
    public async Task A_replace_moves_nothing_but_the_key_refused_as_the_owner_was_shown_it()
    {
        var kept = await Key(Ask(Folder));
        Assert.Equal(kept.Value.Id, (await Key(Replace(Folder, Hash(File.ReadAllBytes(KeyFile))))).Value.Id);   // a key that opens stays
        Spoil(KeysFolder, "another user's");
        var found = Assert.IsType<Kept.Refused>(await Ask(Folder)).Found;
        Assert.Equal(found, Assert.IsType<Kept.Refused>(await Replace(Folder, new string('0', 32))).Found);   // not the key shown
        var made = await Key(Replace(Folder, found));
        Assert.Equal(made.Value.Id, (await Key(Replace(Folder, found))).Value.Id);   // asked again, once replaced: the new key stays
        Assert.Equal(2, Directory.GetFiles(KeysFolder).Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keepers_of_one_folder_asked_at_once_make_one_key_and_replacing_at_once_amid_asks_set_the_refused_one_aside_once(bool replace)
    {
        for (var round = 0; round < 10; round++)
        {
            var folder = FilePath.Parse(scratch.Sub($"keys{round}"));
            var found = "";
            if (replace)
            {
                await Key(Ask(folder));
                Spoil(folder.Text, "another user's");
                found = Assert.IsType<Kept.Refused>(await Ask(folder)).Found;
            }
            using var together = new Barrier(6);   // every keeper running before any asks; replacing, every other one asks
            var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Factory.StartNew(() =>
            {
                together.SignalAndWait();
                return (replace && i % 2 == 0 ? Replace(folder, found) : Ask(folder)).GetAwaiter().GetResult();
            }, TaskCreationOptions.LongRunning)));   // a thread each, so no keeper waits for the pool to grow
            Assert.All(answers.Where((_, i) => !replace || i % 2 == 0), a => Assert.IsType<Kept.Key>(a));
            Assert.All(answers.Where(a => a is not Kept.Key), a => Assert.IsType<Kept.Refused>(a));   // an ask before the replace
            var keys = answers.OfType<Kept.Key>().ToList();
            Assert.Single(keys.Select(k => k.Value.Id).Distinct());
            Assert.All(keys, k => Assert.Equal(replace ? 1 : 0, k.SetAside.Count));
            Assert.Equal(replace ? 2 : 1, Directory.GetFiles(folder.Text).Length);   // the key, and what was set aside
        }
    }

    [Fact]
    public async Task A_key_refused_again_while_its_set_aside_name_is_taken_is_set_aside_beside_it()
    {
        await Key(Ask(Folder));
        var lost = Spoil(KeysFolder, "another user's");
        var found = Assert.IsType<Kept.Refused>(await Ask(Folder)).Found;
        var aside = Assert.Single((await Key(Replace(Folder, found))).SetAside);
        File.Copy(aside, KeyFile, overwrite: true);   // the owner restores it by a copy, and it is refused again
        File.WriteAllText(aside, "the owner's own");   // and something of the owner's holds the name it was set aside under
        Assert.Equal(found, Assert.IsType<Kept.Refused>(await Ask(Folder)).Found);
        var again = await Key(Replace(Folder, found));
        var beside = (Folder / $"key.{found}.1.aside").Text;
        Assert.Equal(new[] { aside, beside }.Order(StringComparer.Ordinal), again.SetAside);
        Assert.Equal("the owner's own", File.ReadAllText(aside));
        Assert.Equal(lost, File.ReadAllBytes(beside));
    }

    [Fact]
    public async Task A_key_file_of_a_later_build_makes_nothing()
    {
        Directory.CreateDirectory(KeysFolder);
        File.WriteAllBytes(KeyFile, [0xDA, 0x05, 0x4B, 0x59, 2, 0, 1, 2]);   // the mark, then a version this build does not read
        Assert.IsType<Kept.Unavailable>(await Ask(Folder));
        Assert.IsType<Kept.Unavailable>(await Replace(Folder, Hash(File.ReadAllBytes(KeyFile))));
        Assert.Equal(["key"], Directory.GetFiles(KeysFolder).Select(Path.GetFileName));
        Assert.Equal([0xDA, 0x05, 0x4B, 0x59, 2, 0, 1, 2], File.ReadAllBytes(KeyFile));
    }
}
