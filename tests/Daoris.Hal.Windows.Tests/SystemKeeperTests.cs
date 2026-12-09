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

    static async Task<Kept.Key> Key(IKeeper keeper) => Assert.IsType<Kept.Key>(await keeper.KeyAsync());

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
    /// to this user); its last byte altered; its last byte cut; or the blob cut away, the head alone left.</summary>
    static byte[] Lose(string folder, string how)
    {
        var file = Path.Combine(folder, "key");
        var bytes = File.ReadAllBytes(file);
        bytes = how switch
        {
            "another user's" => [.. bytes[..29], (byte)(bytes[29] ^ 0xFF), .. bytes[30..]],
            "damaged" => [.. bytes[..^1], (byte)(bytes[^1] ^ 0xFF)],
            "cut" => bytes[..^1],
            _ => bytes[..5],
        };
        File.WriteAllBytes(file, bytes);
        return bytes;
    }

    [Theory]
    [InlineData("another user's")]
    [InlineData("damaged")]
    [InlineData("cut")]
    [InlineData("the head alone")]
    public async Task A_key_the_system_can_no_longer_open_is_set_aside_whole_and_named_until_it_is_removed(string how)
    {
        var old = await Key(new SystemKeeper(Folder));
        var lost = Lose(KeysFolder, how);
        var made = await Key(new SystemKeeper(Folder));
        Assert.NotEqual(old.Value.Id, made.Value.Id);
        var aside = Assert.Single(made.SetAside);
        Assert.Equal(lost, File.ReadAllBytes(aside));
        var later = await Key(new SystemKeeper(Folder));   // another run: still told, until the owner removes it
        Assert.Equal((made.Value.Id, aside), (later.Value.Id, Assert.Single(later.SetAside)));
        File.Delete(aside);
        Assert.Empty((await Key(new SystemKeeper(Folder))).SetAside);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keepers_of_one_folder_asked_at_once_make_one_key_and_set_a_lost_one_aside_once(bool lost)
    {
        for (var round = 0; round < 10; round++)
        {
            var folder = scratch.Sub($"keys{round}");
            if (lost) { await Key(new SystemKeeper(FilePath.Parse(folder))); Lose(folder, "another user's"); }
            using var together = new Barrier(6);   // every keeper running before any asks
            var keys = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
            {
                together.SignalAndWait();
                return await Key(new SystemKeeper(FilePath.Parse(folder)));
            })));
            Assert.Single(keys.Select(k => k.Value.Id).Distinct());
            Assert.All(keys, k => Assert.Equal(lost ? 1 : 0, k.SetAside.Count));
            Assert.Equal(lost ? 2 : 1, Directory.GetFiles(folder).Length);   // the key, and what was set aside
        }
    }

    [Fact]
    public async Task A_key_lost_again_while_its_copy_set_aside_holds_the_name_is_left_as_it_is()
    {
        await Key(new SystemKeeper(Folder));
        Lose(KeysFolder, "another user's");
        var aside = Assert.Single((await Key(new SystemKeeper(Folder))).SetAside);
        File.Copy(aside, KeyFile, overwrite: true);   // the owner restores it by a copy, and it is lost again
        var (key, kept) = (File.ReadAllBytes(KeyFile), File.ReadAllBytes(aside));
        Assert.IsType<Kept.Unavailable>(await new SystemKeeper(Folder).KeyAsync());
        Assert.Equal(key, File.ReadAllBytes(KeyFile));
        Assert.Equal(kept, File.ReadAllBytes(aside));
        Assert.Equal(2, Directory.GetFiles(KeysFolder).Length);
    }

    [Theory]
    [InlineData("6E6F742061206B6579")]   // "not a key": no mark
    [InlineData("DA054B5902000102")]     // the mark, then a version this build does not read: a later build's key
    public async Task A_key_file_this_build_does_not_read_makes_nothing(string held)
    {
        Directory.CreateDirectory(KeysFolder);
        File.WriteAllBytes(KeyFile, Convert.FromHexString(held));
        Assert.IsType<Kept.Unavailable>(await new SystemKeeper(Folder).KeyAsync());
        Assert.Equal(["key"], Directory.GetFiles(KeysFolder).Select(Path.GetFileName));
        Assert.Equal(held, Convert.ToHexString(File.ReadAllBytes(KeyFile)));
    }
}
