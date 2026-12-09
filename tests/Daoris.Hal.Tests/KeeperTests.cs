using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The keeper over the files and the system slot in memory, the stand-in the layers above test on, held to the
/// keeper's checks; and what only a slot in memory can do: a logon whose protection seals nothing now.</summary>
public sealed class KeeperTests : KeeperChecks
{
    readonly MemorySlot slot = new();

    protected override (IFiles Files, FilePath Root, Func<FilePath, IKeeper> Keeper) Open()
    {
        var root = FilePath.Parse("C:/memory/root");
        var files = new MemoryFiles();
        files.CreateFolderAsync(root).AsTask().GetAwaiter().GetResult();
        return (files, root, folder => new Keeper(files, folder, slot));
    }

    protected override int UserAt => 0;   // the slot in memory names its user first

    [Fact]
    public async Task Where_the_system_seals_nothing_no_keyring_is_made()
    {
        slot.Seals = false;
        var room = New();
        Assert.IsType<Kept.Unavailable>(await room.Ask());
        Assert.Null(await room.Files.StatAsync(room.Ring));
    }

    [Fact]
    public async Task A_recovery_whose_system_way_cannot_be_made_again_opens_for_that_keeper_s_life_and_a_new_code_waits()
    {
        var room = New();
        var made = await Key(room.Ask());
        var spoiled = await room.Spoil("another user's");
        slot.Seals = false;
        var keeper = room.Keeper;
        Assert.Equal(made.Value.Id, (await Key(keeper.RecoverAsync(made.NewRecoveryCode!).AsTask())).Value.Id);
        Assert.Equal(made.Value.Id, (await Key(keeper.KeyAsync().AsTask())).Value.Id);   // for this keeper's life
        Assert.IsType<Kept.Refused>(await room.Ask());   // another run: the system still refuses
        Assert.IsType<Kept.Unavailable>(await keeper.NewRecoveryCodeAsync());   // the code in hand stays the way
        Assert.Equal(spoiled, await room.Held());
    }

    [Fact]
    public async Task A_new_code_waits_while_the_system_slot_opens_only_to_another_key()
    {
        var (room, other) = (New(), New("other"));
        var made = await Key(room.Ask());
        await Key(other.Ask());
        var (held, elsewhere) = (await room.Held(), await other.Held());
        await room.Put(Ring(held, [Slots(elsewhere).Single(s => s.Kind == SystemSlot), Slots(held).Single(s => s.Kind == RecoverySlot)]));
        Assert.True(Assert.IsType<Kept.Refused>(await room.Ask()).Damaged);
        slot.Seals = false;
        var keeper = room.Keeper;
        await Key(keeper.RecoverAsync(made.NewRecoveryCode!).AsTask());   // opened by the code, the system's way not made again
        slot.Seals = true;
        var before = await room.Held();
        Assert.IsType<Kept.Unavailable>(await keeper.NewRecoveryCodeAsync());   // the system's way opens, but to another key
        Assert.Equal(before, await room.Held());
    }
}
