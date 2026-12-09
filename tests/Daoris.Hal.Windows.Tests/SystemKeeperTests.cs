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

    /// <summary>Flips a byte of the key file: at 45 the blob's master key, after the file's 21-byte head and DPAPI's own 24
    /// (what another user's, another machine's or a reset password's blob is to this user), or the blob's last byte (damage).</summary>
    byte[] Lose(int at)
    {
        var bytes = File.ReadAllBytes(KeyFile);
        bytes[at < 0 ? bytes.Length + at : at] ^= 0xFF;
        File.WriteAllBytes(KeyFile, bytes);
        return bytes;
    }

    [Theory]
    [InlineData(45)]
    [InlineData(-1)]
    public async Task A_key_the_system_can_no_longer_open_is_set_aside_whole_and_a_new_one_made(int at)
    {
        var old = await Key(new SystemKeeper(Folder));
        var lost = Lose(at);
        var made = await Key(new SystemKeeper(Folder));
        Assert.NotEqual(old.Value.Id, made.Value.Id);
        Assert.Equal(lost, File.ReadAllBytes(made.SetAside!));
        var later = await Key(new SystemKeeper(Folder));
        Assert.Equal((made.Value.Id, null), (later.Value.Id, later.SetAside));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keepers_of_one_folder_asked_at_once_make_one_key_and_set_a_lost_one_aside_once(bool lost)
    {
        for (var round = 0; round < 10; round++)
        {
            if (lost) { await Key(new SystemKeeper(Folder)); Lose(45); }
            using var go = new ManualResetEventSlim();
            var asks = Enumerable.Range(0, 6).Select(_ => Task.Run(async () => { go.Wait(); return await Key(new SystemKeeper(Folder)); })).ToList();
            go.Set();
            var keys = await Task.WhenAll(asks);
            Assert.Single(keys.Select(k => k.Value.Id).Distinct());
            Assert.Equal(lost ? 1 : 0, keys.Select(k => k.SetAside).OfType<string>().Distinct().Count());
            Assert.Equal(lost ? 2 : 1, Directory.GetFiles(KeysFolder).Length);   // the key, and what was set aside
            Directory.Delete(KeysFolder, true);
        }
    }

    [Fact]
    public async Task A_key_file_this_build_does_not_read_makes_nothing()
    {
        Directory.CreateDirectory(KeysFolder);
        File.WriteAllText(KeyFile, "not a key");
        Assert.IsType<Kept.Unavailable>(await new SystemKeeper(Folder).KeyAsync());
        Assert.Equal(["key"], Directory.GetFiles(KeysFolder).Select(Path.GetFileName));
        Assert.Equal("not a key", File.ReadAllText(KeyFile));
    }
}
