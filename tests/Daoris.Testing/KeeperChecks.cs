using System.Security.Cryptography;
using System.Text;
using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The keeper's checks, written once (<see cref="Keeper"/>): the stand-in's tests derive them over the files and the
/// system slot in memory, each system's over its own, so the keyring the layers above test on is the one each system keeps.
/// The keyring's format is read here as written down, apart from the code that writes it: a mark, a version and the key's
/// id (21 bytes), then each slot as its kind (1 the system's, 2 the recovery code's), its length in two bytes, high first,
/// and its bytes; its changes take turns at `keyring.lock` beside it.</summary>
public abstract class KeeperChecks
{
    static readonly byte[] Token = Encoding.UTF8.GetBytes("a token the owner pasted");
    const string Code = "^([0-9A-HJKMNP-TV-Z]{4}-){8}[0-9A-HJKMNP-TV-Z]{4}$";
    const int Head = 4 + 1 + 16;
    protected const byte SystemSlot = 1, RecoverySlot = 2;
    (IFiles Files, FilePath Root, Func<FilePath, IKeeper> Keeper)? opened;

    /// <summary>The implementation under test: its files, an empty folder of this test's own there, and a keeper of a folder,
    /// a new one each call, as another run of this user's would be.</summary>
    protected abstract (IFiles Files, FilePath Root, Func<FilePath, IKeeper> Keeper) Open();

    /// <summary>Where the system slot's bytes name whose they are (DPAPI's master key, at 24): altered there, they are another
    /// user's, another machine's or a reset password's to this user, which waiting may yet open.</summary>
    protected abstract int UserAt { get; }

    /// <summary>A keyring's folder in the implementation under test, not made yet: the keeper makes it.</summary>
    protected Room New(string name = "keys")
    {
        var (files, root, keeper) = opened ??= Open();
        return new(files, root / name, keeper, UserAt);
    }

    protected static async Task<Kept.Key> Key(Task<Kept> asked) => Assert.IsType<Kept.Key>(await asked);

    /// <summary>What the owner is shown of a keyring file: the first 16 bytes of its SHA-256, as lowercase hex.</summary>
    protected static string Hash(byte[] file) => Convert.ToHexStringLower(SHA256.HashData(file), 0, 16);

    protected static List<(byte Kind, byte[] Data)> Slots(byte[] ring)
    {
        var slots = new List<(byte, byte[])>();
        for (var at = Head; at < ring.Length;)
        {
            var length = ring[at + 1] << 8 | ring[at + 2];
            slots.Add((ring[at], ring[(at + 3)..(at + 3 + length)]));
            at += 3 + length;
        }
        return slots;
    }

    /// <summary>The keyring's head with these slots.</summary>
    protected static byte[] Ring(byte[] ring, IEnumerable<(byte Kind, byte[] Data)> slots) =>
        [.. ring[..Head], .. slots.SelectMany(s => new[] { s.Kind, (byte)(s.Data.Length >> 8), (byte)s.Data.Length }.Concat(s.Data))];

    protected sealed class Room(IFiles files, FilePath folder, Func<FilePath, IKeeper> of, int userAt)
    {
        public IFiles Files => files;
        public FilePath Folder => folder;
        public FilePath Ring => folder / "keyring";
        public IKeeper Keeper => of(folder);
        public Sealing Sealing => new(Keeper);

        public Task<Kept> Ask() => Keeper.KeyAsync().AsTask();
        public Task<Kept> Recover(string code) => Keeper.RecoverAsync(code).AsTask();
        public Task<Kept> Renew() => Keeper.NewRecoveryCodeAsync().AsTask();
        public Task<Kept> Replace(string found) => Keeper.ReplaceAsync(found).AsTask();

        public async Task<byte[]> Held() => (await files.ReadAsync(Ring))!;
        public async Task Put(byte[] bytes) => await files.WriteWholeAsync(Ring, bytes);

        /// <summary>The id of the code the keyring holds, worked out apart from the keeper: its recovery slot's hash.</summary>
        public async Task<string> CodeId() => Hash(Slots(await Held()).Single(s => s.Kind == RecoverySlot).Data);

        /// <summary>The folder's names but the lock, which goes with its holder (a scanner may hold it a moment after).</summary>
        public async Task<string[]> Names()
        {
            var names = new List<string>();
            await foreach (var entry in files.ListAsync(folder))
                if (entry.Path.Name != "keyring.lock") names.Add(entry.Path.Name);
            return [.. names.Order(StringComparer.Ordinal)];
        }

        /// <summary>Spoils the keyring as the system would no longer open it: its system slot another user's, or damaged (its
        /// last byte altered); or the file cut short, or another file in its place.</summary>
        public async Task<byte[]> Spoil(string how)
        {
            var bytes = await Held();
            if (how is "another user's" or "damaged")
            {
                var slots = Slots(bytes);
                var system = slots.Single(s => s.Kind == SystemSlot).Data;
                system[how == "another user's" ? userAt : system.Length - 1] ^= 0xFF;
                bytes = KeeperChecks.Ring(bytes, slots);
            }
            else bytes = how == "cut" ? bytes[..^1] : Encoding.UTF8.GetBytes("not a keyring");
            await Put(bytes);
            return bytes;
        }
    }

    /// <summary>The code of another keyring, as the paper of another machine would give it.</summary>
    async Task<string> AnotherCode() => (await Key(New("elsewhere").Ask())).NewRecoveryCode!;

    [Fact]
    public async Task The_keyring_is_made_once_with_its_recovery_code_given_once_and_a_value_sealed_in_one_run_opens_in_the_next()
    {
        var room = New();
        var made = await Key(room.Ask());
        Assert.Matches(Code, made.NewRecoveryCode!);
        var later = await Key(room.Ask());
        Assert.Equal((made.Value.Id, null), (later.Value.Id, later.NewRecoveryCode));
        var value = Assert.IsType<SealResult.Sealed>(await room.Sealing.SealAsync(Token, "p")).Value;
        Assert.Equal(Token, Assert.IsType<OpenResult.Opened>(await room.Sealing.OpenAsync(value, "p")).Value);
        Assert.Equal(["keyring"], await room.Names());   // no temp left
        var held = await room.Held();
        Assert.Equal([0xDA, 0x05, 0x4B, 0x52, 1, .. made.Value.Id.ToByteArray()], held[..Head]);
        Assert.Equal([SystemSlot, RecoverySlot], Slots(held).Select(s => s.Kind));   // never the system's way alone
        Assert.Equal(await room.CodeId(), made.RecoveryCodeId);
    }

    [Theory]
    [InlineData("another user's", false)]
    [InlineData("damaged", true)]
    [InlineData("cut", true)]
    [InlineData("another file", true)]
    public async Task A_keyring_the_system_will_not_open_is_refused_and_left_as_it_is(string how, bool damaged)
    {
        var room = New();
        await Key(room.Ask());
        var spoiled = await room.Spoil(how);
        var refused = Assert.IsType<Kept.Refused>(await room.Ask());
        Assert.Equal((damaged, Hash(spoiled)), (refused.Damaged, refused.Found));
        Assert.Equal(spoiled, await room.Held());
        Assert.Equal(["keyring"], await room.Names());
    }

    [Theory]
    [InlineData("another user's")]
    [InlineData("damaged")]
    public async Task The_recovery_code_opens_a_key_the_system_refuses_and_makes_its_way_again(string how)
    {
        var room = New();
        var other = await AnotherCode();
        var made = await Key(room.Ask());
        var value = Assert.IsType<SealResult.Sealed>(await room.Sealing.SealAsync(Token, "p")).Value;
        var spoiled = await room.Spoil(how);
        Assert.IsType<Kept.Refused>(await room.Recover(other));   // another keyring's code: nothing changes
        Assert.Equal(spoiled, await room.Held());
        Assert.Equal(made.Value.Id, (await Key(room.Sealing.RecoverAsync(made.NewRecoveryCode!).AsTask())).Value.Id);
        Assert.Equal(made.Value.Id, (await Key(room.Ask())).Value.Id);   // the system opens it again by itself
        Assert.Equal(Token, Assert.IsType<OpenResult.Opened>(await room.Sealing.OpenAsync(value, "p")).Value);
    }

    [Fact]
    public async Task A_new_recovery_code_takes_the_old_one_s_place_and_is_told_by_its_id()
    {
        var room = New();
        var made = await Key(room.Ask());
        var renewed = await Key(room.Sealing.NewRecoveryCodeAsync().AsTask());
        Assert.Equal(made.Value.Id, renewed.Value.Id);
        Assert.Matches(Code, renewed.NewRecoveryCode!);
        Assert.NotEqual(made.NewRecoveryCode, renewed.NewRecoveryCode);
        Assert.Equal(await room.CodeId(), renewed.RecoveryCodeId);   // which code the owner confirmed is told by its id
        Assert.NotEqual(made.RecoveryCodeId, renewed.RecoveryCodeId);
        Assert.Equal(renewed.RecoveryCodeId, (await Key(room.Ask())).RecoveryCodeId);
        await room.Spoil("another user's");
        Assert.IsType<Kept.Refused>(await room.Recover(made.NewRecoveryCode!));
        Assert.Equal(made.Value.Id, (await Key(room.Recover(renewed.NewRecoveryCode!))).Value.Id);
    }

    [Fact]
    public async Task A_keeper_that_has_opened_its_key_follows_its_file_spoiled_and_then_replaced_elsewhere()
    {
        var room = New();
        var keeper = room.Keeper;
        var first = await Key(keeper.KeyAsync().AsTask());
        Assert.Equal(first.Value.Id, (await Key(keeper.KeyAsync().AsTask())).Value.Id);
        await room.Spoil("another user's");
        var found = Assert.IsType<Kept.Refused>(await keeper.KeyAsync()).Found;
        var made = await Key(room.Replace(found));   // another run starts over
        Assert.Equal(made.Value.Id, (await Key(keeper.KeyAsync().AsTask())).Value.Id);
    }

    [Fact]
    public async Task Starting_over_sets_a_copy_of_the_refused_keyring_aside_and_makes_a_new_one_named_until_the_copy_is_removed()
    {
        var room = New();
        var old = await Key(room.Ask());
        var value = Assert.IsType<SealResult.Sealed>(await room.Sealing.SealAsync(Token, "p")).Value;
        var spoiled = await room.Spoil("another user's");
        var found = Assert.IsType<Kept.Refused>(await room.Ask()).Found;
        Assert.Equal(found, Assert.IsType<Kept.Refused>(await room.Replace(new string('0', 32))).Found);   // not the one shown
        Assert.Equal(["keyring"], await room.Names());
        var made = await Key(room.Sealing.ReplaceAsync(found).AsTask());
        Assert.NotEqual(old.Value.Id, made.Value.Id);
        Assert.Matches(Code, made.NewRecoveryCode!);
        var aside = room.Folder / $"keyring.{found}.aside";
        Assert.Equal([aside.Text], made.SetAside);
        Assert.Equal(spoiled, await room.Files.ReadAsync(aside));
        Assert.Equal(made.Value.Id, (await Key(room.Replace(found))).Value.Id);   // asked again once replaced: it stays
        Assert.IsType<OpenResult.NotOurs>(await room.Sealing.OpenAsync(value, "p"));   // a value of the old key is entered again
        var later = await Key(room.Ask());
        Assert.Equal((made.Value.Id, aside.Text), (later.Value.Id, Assert.Single(later.SetAside)));
        await room.Files.DeleteAsync(aside);
        Assert.Empty((await Key(room.Ask())).SetAside);
        await room.Spoil("another user's");   // the code given with the new keyring opens it
        Assert.Equal(made.Value.Id, (await Key(room.Recover(made.NewRecoveryCode!))).Value.Id);
    }

    [Fact]
    public async Task A_replace_cut_short_after_its_copy_goes_on_from_that_copy_and_a_name_taken_by_other_bytes_is_left_as_it_is()
    {
        var room = New();
        await Key(room.Ask());
        var spoiled = await room.Spoil("another user's");
        var copy = room.Folder / $"keyring.{Hash(spoiled)}.aside";
        await room.Files.WriteWholeAsync(copy, spoiled);   // a replace that stopped once its copy was made
        Assert.Equal([copy.Text], (await Key(room.Replace(Hash(spoiled)))).SetAside);
        var again = await room.Spoil("damaged");
        var taken = room.Folder / $"keyring.{Hash(again)}.aside";
        await room.Files.WriteWholeAsync(taken, Encoding.UTF8.GetBytes("the owner's own file"));
        var made = await Key(room.Replace(Hash(again)));
        Assert.Equal(Encoding.UTF8.GetBytes("the owner's own file"), await room.Files.ReadAsync(taken));
        Assert.Equal(again, await room.Files.ReadAsync(room.Folder / $"keyring.{Hash(again)}.1.aside"));
        Assert.Equal(3, made.SetAside.Count);
    }

    [Fact]
    public async Task A_replace_changes_nothing_while_the_keyring_opens()
    {
        var room = New();
        var kept = await Key(room.Ask());
        Assert.Equal(kept.Value.Id, (await Key(room.Replace(Hash(await room.Held())))).Value.Id);
        Assert.Equal(["keyring"], await room.Names());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keepers_of_one_folder_asked_at_once_make_one_keyring_and_recovering_at_once_amid_asks_leaves_one_key(bool recover)
    {
        for (var round = 0; round < 10; round++)
        {
            var room = New($"keys{round}");
            var code = "";
            if (recover)
            {
                code = (await Key(room.Ask())).NewRecoveryCode!;
                await room.Spoil("another user's");
            }
            using var together = new Barrier(6);   // every keeper running before any asks; recovering, every other one asks
            var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Factory.StartNew(() =>
            {
                together.SignalAndWait();
                return (recover && i % 2 == 0 ? room.Recover(code) : room.Ask()).GetAwaiter().GetResult();
            }, TaskCreationOptions.LongRunning)));   // a thread each, so no keeper waits for the pool to grow
            Assert.All(answers.Where((_, i) => !recover || i % 2 == 0), a => Assert.IsType<Kept.Key>(a));
            Assert.All(answers.Where(a => a is not Kept.Key), a => Assert.IsType<Kept.Refused>(a));   // an ask before the recovery
            var keys = answers.OfType<Kept.Key>().ToList();
            Assert.Single(keys.Select(k => k.Value.Id).Distinct());
            Assert.Equal(recover ? 0 : 1, keys.Count(k => k.NewRecoveryCode is not null));   // the one that made it
            Assert.Equal(["keyring"], await room.Names());   // no temp left
        }
    }

    [Fact]
    public async Task A_code_mistyped_or_another_opens_nothing_and_is_never_told_back()
    {
        var room = New();
        var other = await AnotherCode();
        var made = await Key(room.Ask());
        var spoiled = await room.Spoil("another user's");
        var mistyped = made.NewRecoveryCode![..^1] + (made.NewRecoveryCode[^1] == 'A' ? 'B' : 'A');
        foreach (var code in new[] { mistyped, other })
        {
            var refused = Assert.IsType<Kept.Refused>(await room.Recover(code));
            Assert.DoesNotContain(code, refused.Why);
            Assert.DoesNotContain(code.Replace("-", ""), refused.Why);
        }
        Assert.Equal(spoiled, await room.Held());
    }

    [Fact]
    public async Task A_recovery_where_no_keyring_is_makes_none_and_a_new_code_there_makes_the_keyring()
    {
        var room = New();
        Assert.IsType<Kept.Unavailable>(await room.Recover(await AnotherCode()));
        Assert.Null(await room.Files.StatAsync(room.Ring));
        Assert.Matches(Code, (await Key(room.Renew())).NewRecoveryCode!);   // made in the turn it already holds
    }

    [Fact]
    public async Task The_first_keyring_waits_its_turn_and_while_another_holds_it_none_is_made()
    {
        var room = New();
        await room.Files.CreateFolderAsync(room.Folder);
        using (await room.Files.HoldAsync(room.Folder / "keyring.lock"))   // another Daoris mid-change
            Assert.IsType<Kept.Unavailable>(await room.Ask());
        Assert.Null(await room.Files.StatAsync(room.Ring));
        Assert.NotNull((await Key(room.Ask())).NewRecoveryCode);
    }

    [Fact]
    public async Task A_change_waits_its_turn_and_while_another_holds_the_turn_changes_nothing()
    {
        var room = New();
        var made = await Key(room.Ask());
        var spoiled = await room.Spoil("another user's");
        using (await room.Files.HoldAsync(room.Folder / "keyring.lock"))
            Assert.IsType<Kept.Unavailable>(await room.Recover(made.NewRecoveryCode!));
        Assert.Equal(spoiled, await room.Held());
        Assert.IsType<Kept.Key>(await room.Recover(made.NewRecoveryCode!));
    }

    [Fact]
    public async Task A_keyring_that_lost_its_recovery_slot_says_so_and_a_new_code_puts_one_back()
    {
        var room = New();
        await Key(room.Ask());
        var held = await room.Held();
        await room.Put(Ring(held, Slots(held).Where(s => s.Kind == SystemSlot)));
        Assert.Null((await Key(room.Ask())).RecoveryCodeId);
        var renewed = await Key(room.Renew());
        Assert.Equal(await room.CodeId(), renewed.RecoveryCodeId);
        await room.Spoil("another user's");
        Assert.Equal(renewed.Value.Id, (await Key(room.Recover(renewed.NewRecoveryCode!))).Value.Id);
    }

    [Fact]
    public async Task A_keyring_of_a_later_build_changes_nothing()
    {
        var room = New();
        var other = await AnotherCode();
        await room.Files.CreateFolderAsync(room.Folder);
        byte[] later = [0xDA, 0x05, 0x4B, 0x52, 2, 0, 1, 2];   // the mark, then a version this build does not read
        await room.Put(later);
        Assert.IsType<Kept.Unavailable>(await room.Ask());
        Assert.IsType<Kept.Unavailable>(await room.Replace(Hash(later)));
        Assert.IsType<Kept.Unavailable>(await room.Recover(other));
        Assert.IsType<Kept.Unavailable>(await room.Renew());
        Assert.Equal(later, await room.Held());
    }

    [Fact]
    public async Task A_cancelled_ask_makes_nothing()
    {
        var room = New();
        var keeper = room.Keeper;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => keeper.KeyAsync(new CancellationToken(true)).AsTask());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => keeper.NewRecoveryCodeAsync(new CancellationToken(true)).AsTask());
        Assert.Null(await room.Files.StatAsync(room.Folder));
    }
}
