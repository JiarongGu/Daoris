using System.Security.Cryptography;
using System.Text;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The keyring on Windows, against the system's own data protection and files: the key kept by DPAPI and by a
/// recovery code, either of which opens it.</summary>
public sealed class SystemKeeperTests : IDisposable
{
    static readonly byte[] Token = Encoding.UTF8.GetBytes("a token the owner pasted");
    readonly Scratch scratch = new();

    string KeysFolder => scratch.Sub("keys");   // not there yet: the keeper makes it
    string RingFile => Path.Combine(KeysFolder, "keyring");
    FilePath Folder => FilePath.Parse(KeysFolder);

    static async Task<Kept.Key> Key(Task<Kept> asked) => Assert.IsType<Kept.Key>(await asked);
    static Task<Kept> Ask(FilePath folder) => new SystemKeeper(folder).KeyAsync().AsTask();
    static Task<Kept> Recover(FilePath folder, string code) => new SystemKeeper(folder).RecoverAsync(code).AsTask();
    static Task<Kept> Replace(FilePath folder, string found) => new SystemKeeper(folder).ReplaceAsync(found).AsTask();

    /// <summary>The folder's files but the lock, which goes with its holder (a scanner may hold it a moment after).</summary>
    static IEnumerable<string?> Files(string folder) => Directory.GetFiles(folder).Select(Path.GetFileName).Where(n => n != "keyring.lock");

    /// <summary>What the owner is shown of a keyring file: the first 16 bytes of its SHA-256.</summary>
    static string Hash(byte[] file) => Convert.ToHexStringLower(SHA256.HashData(file), 0, 16);

    public void Dispose() => scratch.Dispose();

    /// <summary>The id of the code the keyring on disk holds, worked out apart from the keeper: its recovery slot's hash.</summary>
    string CodeIdOnDisk()
    {
        Assert.Equal(KeyringShape.Whole, Keyring.Read(File.ReadAllBytes(RingFile), out var ring));
        return Hash(ring!.Find(SlotKind.Recovery)!.Data);
    }

    [Fact]
    public async Task The_keyring_is_made_once_with_its_recovery_code_given_once_and_a_value_sealed_in_one_run_opens_in_the_next()
    {
        var made = await Key(Ask(Folder));
        Assert.NotNull(RecoveryCode.Read(made.NewRecoveryCode!));
        var later = await Key(Ask(Folder));
        Assert.Equal((made.Value.Id, null), (later.Value.Id, later.NewRecoveryCode));
        var value = Assert.IsType<SealResult.Sealed>(await new Sealing(new SystemKeeper(Folder)).SealAsync(Token, "p")).Value;
        Assert.Equal(Token, Assert.IsType<OpenResult.Opened>(await new Sealing(new SystemKeeper(Folder)).OpenAsync(value, "p")).Value);
        Assert.Equal(["keyring"], Files(KeysFolder));   // no temp left
        Assert.Equal(KeyringShape.Whole, Keyring.Read(File.ReadAllBytes(RingFile), out var ring));
        Assert.Equal([SlotKind.System, SlotKind.Recovery], ring!.Slots.Select(s => s.Kind));   // never the system's way alone
    }

    /// <summary>Spoils the keyring in the folder as the system would no longer open it: its system slot's master key altered,
    /// at 24 of DPAPI's blob (what another user's, another machine's or a reset password's blob is to this user); its system
    /// slot's last byte altered; or the file cut short, or another file in its place.</summary>
    static byte[] Spoil(string folder, string how)
    {
        var file = Path.Combine(folder, "keyring");
        var bytes = File.ReadAllBytes(file);
        if (how is "another user's" or "damaged")
        {
            Assert.Equal(KeyringShape.Whole, Keyring.Read(bytes, out var ring));
            byte[] blob = [.. ring!.Find(SlotKind.System)!.Data];
            blob[how == "another user's" ? 24 : blob.Length - 1] ^= 0xFF;
            bytes = ring.With(new KeySlot(SlotKind.System, blob)).ToBytes();
        }
        else bytes = how == "cut" ? bytes[..^1] : Encoding.UTF8.GetBytes("not a keyring");
        File.WriteAllBytes(file, bytes);
        return bytes;
    }

    [Theory]
    [InlineData("another user's", false)]
    [InlineData("damaged", true)]
    [InlineData("cut", true)]
    [InlineData("another file", true)]
    public async Task A_keyring_the_system_will_not_open_is_refused_and_left_as_it_is(string how, bool damaged)
    {
        await Key(Ask(Folder));
        var spoiled = Spoil(KeysFolder, how);
        var refused = Assert.IsType<Kept.Refused>(await Ask(Folder));
        Assert.Equal((damaged, Hash(spoiled)), (refused.Damaged, refused.Found));
        Assert.Equal(spoiled, File.ReadAllBytes(RingFile));
        Assert.Equal(["keyring"], Files(KeysFolder));
    }

    [Theory]
    [InlineData("another user's")]
    [InlineData("damaged")]
    public async Task The_recovery_code_opens_a_key_the_system_refuses_and_makes_its_way_again(string how)
    {
        var made = await Key(Ask(Folder));
        var value = Assert.IsType<SealResult.Sealed>(await new Sealing(new SystemKeeper(Folder)).SealAsync(Token, "p")).Value;
        var spoiled = Spoil(KeysFolder, how);
        Assert.IsType<Kept.Refused>(await Recover(Folder, RecoveryCode.New(out _)));   // another code: nothing changes
        Assert.Equal(spoiled, File.ReadAllBytes(RingFile));
        Assert.Equal(made.Value.Id, (await Key(Recover(Folder, made.NewRecoveryCode!))).Value.Id);
        Assert.Equal(made.Value.Id, (await Key(Ask(Folder))).Value.Id);   // the system opens it again by itself
        Assert.Equal(Token, Assert.IsType<OpenResult.Opened>(await new Sealing(new SystemKeeper(Folder)).OpenAsync(value, "p")).Value);
    }

    [Fact]
    public async Task A_new_recovery_code_takes_the_old_one_s_place()
    {
        var made = await Key(Ask(Folder));
        Assert.Equal(CodeIdOnDisk(), made.RecoveryCodeId);
        var renewed = await Key(new SystemKeeper(Folder).NewRecoveryCodeAsync().AsTask());
        Assert.Equal(made.Value.Id, renewed.Value.Id);
        Assert.NotEqual(made.NewRecoveryCode, renewed.NewRecoveryCode);
        Assert.Equal(CodeIdOnDisk(), renewed.RecoveryCodeId);   // which code the owner confirmed is told by its id
        Assert.NotEqual(made.RecoveryCodeId, renewed.RecoveryCodeId);
        Assert.Equal(renewed.RecoveryCodeId, (await Key(Ask(Folder))).RecoveryCodeId);
        Spoil(KeysFolder, "another user's");
        Assert.IsType<Kept.Refused>(await Recover(Folder, made.NewRecoveryCode!));
        Assert.Equal(made.Value.Id, (await Key(Recover(Folder, renewed.NewRecoveryCode!))).Value.Id);
    }

    [Fact]
    public async Task A_keeper_that_has_opened_its_key_follows_its_file_spoiled_and_then_replaced_elsewhere()
    {
        var keeper = new SystemKeeper(Folder);
        var first = await Key(keeper.KeyAsync().AsTask());
        Assert.Equal(first.Value.Id, (await Key(keeper.KeyAsync().AsTask())).Value.Id);
        Spoil(KeysFolder, "another user's");
        var found = Assert.IsType<Kept.Refused>(await keeper.KeyAsync()).Found;
        var made = await Key(Replace(Folder, found));   // another run starts over
        Assert.Equal(made.Value.Id, (await Key(keeper.KeyAsync().AsTask())).Value.Id);
    }

    [Fact]
    public async Task Starting_over_sets_the_refused_keyring_aside_whole_and_makes_a_new_one_with_its_code_named_until_the_aside_is_removed()
    {
        var old = await Key(Ask(Folder));
        var spoiled = Spoil(KeysFolder, "another user's");
        var found = Assert.IsType<Kept.Refused>(await Ask(Folder)).Found;
        Assert.Equal(found, Assert.IsType<Kept.Refused>(await Replace(Folder, new string('0', 32))).Found);   // not the one shown
        var made = await Key(Replace(Folder, found));
        Assert.NotEqual(old.Value.Id, made.Value.Id);
        var aside = (Folder / $"keyring.{found}.aside").Text;
        Assert.Equal([aside], made.SetAside);
        Assert.Equal(spoiled, File.ReadAllBytes(aside));
        Assert.Equal(made.Value.Id, (await Key(Replace(Folder, found))).Value.Id);   // asked again once replaced: it stays
        var later = await Key(Ask(Folder));
        Assert.Equal((made.Value.Id, aside), (later.Value.Id, Assert.Single(later.SetAside)));
        File.Delete(aside);
        Assert.Empty((await Key(Ask(Folder))).SetAside);
        Spoil(KeysFolder, "another user's");   // the code given with the new keyring opens it
        Assert.Equal(made.Value.Id, (await Key(Recover(Folder, made.NewRecoveryCode!))).Value.Id);
    }

    [Fact]
    public async Task A_replace_moves_nothing_while_the_keyring_opens()
    {
        var kept = await Key(Ask(Folder));
        Assert.Equal(kept.Value.Id, (await Key(Replace(Folder, Hash(File.ReadAllBytes(RingFile))))).Value.Id);
        Assert.Equal(["keyring"], Files(KeysFolder));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keepers_of_one_folder_asked_at_once_make_one_keyring_and_recovering_at_once_amid_asks_leaves_one_key(bool recover)
    {
        for (var round = 0; round < 10; round++)
        {
            var folder = FilePath.Parse(scratch.Sub($"keys{round}"));
            var code = "";
            if (recover)
            {
                code = (await Key(Ask(folder))).NewRecoveryCode!;
                Spoil(folder.Text, "another user's");
            }
            using var together = new Barrier(6);   // every keeper running before any asks; recovering, every other one asks
            var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Factory.StartNew(() =>
            {
                together.SignalAndWait();
                return (recover && i % 2 == 0 ? Recover(folder, code) : Ask(folder)).GetAwaiter().GetResult();
            }, TaskCreationOptions.LongRunning)));   // a thread each, so no keeper waits for the pool to grow
            Assert.All(answers.Where((_, i) => !recover || i % 2 == 0), a => Assert.IsType<Kept.Key>(a));
            Assert.All(answers.Where(a => a is not Kept.Key), a => Assert.IsType<Kept.Refused>(a));   // an ask before the recovery
            var keys = answers.OfType<Kept.Key>().ToList();
            Assert.Single(keys.Select(k => k.Value.Id).Distinct());
            Assert.Equal(recover ? 0 : 1, keys.Count(k => k.NewRecoveryCode is not null));   // the one that made it
            Assert.Equal(["keyring"], Files(folder.Text));   // no temp, no lock left
        }
    }

    [Fact]
    public async Task A_change_while_another_program_holds_the_keyring_moves_nothing_and_says_so()
    {
        var made = await Key(Ask(Folder));
        Spoil(KeysFolder, "another user's");
        var found = Assert.IsType<Kept.Refused>(await Ask(Folder)).Found;
        using (new FileStream(RingFile, FileMode.Open, FileAccess.Read, FileShare.Read))   // a scanner's hold, which shares no delete
        {
            Assert.IsType<Kept.Unavailable>(await Replace(Folder, found));
            Assert.IsType<Kept.Unavailable>(await Recover(Folder, made.NewRecoveryCode!));
        }
        Assert.Equal(["keyring"], Files(KeysFolder));
        Assert.IsType<Kept.Key>(await Recover(Folder, made.NewRecoveryCode!));   // once it lets go
    }

    [Fact]
    public async Task A_code_mistyped_or_another_opens_nothing_and_is_never_told_back()
    {
        var made = await Key(Ask(Folder));
        var spoiled = Spoil(KeysFolder, "another user's");
        var mistyped = made.NewRecoveryCode![..^1] + (made.NewRecoveryCode[^1] == 'A' ? 'B' : 'A');
        foreach (var code in new[] { mistyped, RecoveryCode.New(out _) })
        {
            var refused = Assert.IsType<Kept.Refused>(await Recover(Folder, code));
            Assert.DoesNotContain(code, refused.Why);
            Assert.DoesNotContain(code.Replace("-", ""), refused.Why);
        }
        Assert.Equal(spoiled, File.ReadAllBytes(RingFile));
    }

    [Fact]
    public async Task A_recovery_where_no_keyring_is_makes_none_and_a_new_code_there_makes_the_keyring()
    {
        Assert.Contains("no key to recover", Assert.IsType<Kept.Unavailable>(await Recover(Folder, RecoveryCode.New(out _))).Why);
        Assert.False(File.Exists(RingFile));
        var made = await Key(new SystemKeeper(Folder).NewRecoveryCodeAsync().AsTask());   // made in the turn it already holds
        Assert.NotNull(RecoveryCode.Read(made.NewRecoveryCode!));
    }

    [Fact]
    public async Task The_first_keyring_waits_its_turn_and_while_another_holds_it_none_is_made()
    {
        Directory.CreateDirectory(KeysFolder);
        using (new FileStream(Path.Combine(KeysFolder, "keyring.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            Assert.IsType<Kept.Unavailable>(await Ask(Folder));
        Assert.False(File.Exists(RingFile));
        Assert.NotNull((await Key(Ask(Folder))).NewRecoveryCode);
    }

    [Fact]
    public async Task A_keyring_that_lost_its_recovery_slot_says_so_and_a_new_code_puts_one_back()
    {
        await Key(Ask(Folder));
        Assert.Equal(KeyringShape.Whole, Keyring.Read(File.ReadAllBytes(RingFile), out var ring));
        File.WriteAllBytes(RingFile, (ring! with { Slots = [ring.Find(SlotKind.System)!] }).ToBytes());   // cut after its system slot
        Assert.Null((await Key(Ask(Folder))).RecoveryCodeId);
        var renewed = await Key(new SystemKeeper(Folder).NewRecoveryCodeAsync().AsTask());
        Assert.NotNull(renewed.RecoveryCodeId);
        Spoil(KeysFolder, "another user's");
        Assert.Equal(renewed.Value.Id, (await Key(Recover(Folder, renewed.NewRecoveryCode!))).Value.Id);
    }

    [Fact]
    public async Task A_change_waits_its_turn_and_while_another_holds_the_turn_moves_nothing()
    {
        var made = await Key(Ask(Folder));
        var spoiled = Spoil(KeysFolder, "another user's");
        using (new FileStream(Path.Combine(KeysFolder, "keyring.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))   // another Daoris mid-change
            Assert.IsType<Kept.Unavailable>(await Recover(Folder, made.NewRecoveryCode!));
        Assert.Equal(spoiled, File.ReadAllBytes(RingFile));
        Assert.IsType<Kept.Key>(await Recover(Folder, made.NewRecoveryCode!));
    }

    [Fact]
    public async Task A_keyring_of_a_later_build_makes_nothing()
    {
        Directory.CreateDirectory(KeysFolder);
        byte[] later = [0xDA, 0x05, 0x4B, 0x52, 2, 0, 1, 2];   // the mark, then a version this build does not read
        File.WriteAllBytes(RingFile, later);
        Assert.IsType<Kept.Unavailable>(await Ask(Folder));
        Assert.IsType<Kept.Unavailable>(await Replace(Folder, Hash(later)));
        Assert.IsType<Kept.Unavailable>(await Recover(Folder, RecoveryCode.New(out _)));
        Assert.Equal(later, File.ReadAllBytes(RingFile));
    }
}
