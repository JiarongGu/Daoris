using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The keeper on Windows, held to the keeper's checks against the system's own data protection and files: the key
/// kept by DPAPI and by a recovery code, either of which opens it.</summary>
public sealed class DpapiTests : KeeperChecks, IDisposable
{
    static readonly IPaths Paths = new WindowsPaths();
    readonly Scratch scratch = new();

    protected override (IFiles Files, FilePath Root, Func<FilePath, IKeeper> Keeper) Open()
    {
        var files = new SystemFiles();
        return (files, Paths.FromSystem(scratch.Path), folder => new Keeper(files, folder, new Dpapi()));
    }

    protected override int UserAt => 24;   // DPAPI's blob names the master key that sealed it there

    public void Dispose() => scratch.Dispose();

    [Fact]
    public async Task A_change_while_another_program_holds_the_keyring_leaves_it_and_a_replace_has_made_its_copy_first()
    {
        var room = New();
        var made = await Key(room.Ask());
        var spoiled = await room.Spoil("another user's");
        using (new FileStream(room.Ring.Text, FileMode.Open, FileAccess.Read, FileShare.Read))   // a scanner's hold, which shares no delete
        {
            Assert.IsType<Kept.Unavailable>(await room.Replace(Hash(spoiled)));
            Assert.IsType<Kept.Unavailable>(await room.Recover(made.NewRecoveryCode!));
        }
        Assert.Equal(spoiled, await room.Held());
        Assert.Equal(spoiled, await room.Files.ReadAsync(room.Folder / $"keyring.{Hash(spoiled)}.aside"));   // copied before the keyring's write
        Assert.Equal(2, (await Key(room.Replace(Hash(spoiled)))).SetAside.Count);   // the next replace makes its own
    }
}
