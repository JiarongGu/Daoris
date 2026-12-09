using System.Security.Cryptography;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The keyring's own rules, the same on every system: the recovery code the owner keeps on paper, the file a
/// keeper writes, and the recovery slot that opens the key by the code.</summary>
public sealed class KeyringTests
{
    static readonly byte[] Secret = [.. Enumerable.Range(1, RecoveryCode.Size).Select(i => (byte)(i * 37))];

    [Fact]
    public void A_new_code_is_eight_groups_of_four_and_a_check_group_and_reads_back_to_its_secret()
    {
        var text = RecoveryCode.New(out var secret);
        Assert.Matches("^([0-9A-HJKMNP-TV-Z]{4}-){8}[0-9A-HJKMNP-TV-Z]{4}$", text);
        Assert.Equal(secret, RecoveryCode.Read(text));
    }

    /// <summary>The code on the owner's paper is permanent: the same secret is the same text in every build.</summary>
    [Fact]
    public void A_secret_is_always_the_same_code() => Assert.Equal("4N56-Z55S-VR1J-GKBJ-JYYE-21HB-A1TS-NFZ4-2FZV", RecoveryCode.Text(Secret));

    [Fact]
    public void A_code_is_read_as_the_owner_may_type_or_paste_it()
    {
        var text = RecoveryCode.Text(Secret);
        Assert.Equal(Secret, RecoveryCode.Read(text.ToLowerInvariant().Replace('-', ' ')));
        Assert.Equal(Secret, RecoveryCode.Read(text.Replace('1', 'I')));
        Assert.Equal(Secret, RecoveryCode.Read(text.Replace('1', 'l')));
        Assert.Equal(Secret, RecoveryCode.Read(text.Replace("-", "\t").Replace("JYYE", "JYYE\r\n").Replace("21HB", " 21HB")));
        Assert.Equal(Secret, RecoveryCode.Read(text.Replace('-', '–')));   // a dash a word processor makes
        var zeros = new byte[RecoveryCode.Size];
        Assert.Equal(zeros, RecoveryCode.Read(RecoveryCode.Text(zeros).Replace('0', 'O')));
    }

    [Theory]
    [InlineData(0)]    // a character in the first group
    [InlineData(20)]   // one in the middle
    [InlineData(-1)]   // one in the check group
    public void A_code_with_one_character_mistyped_reads_as_none(int at)
    {
        var text = RecoveryCode.Text(Secret).ToCharArray();
        var i = at < 0 ? text.Length + at : at;
        text[i] = text[i] == 'A' ? 'B' : 'A';
        Assert.Null(RecoveryCode.Read(new string(text)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a code")]
    [InlineData("UUUU-UUUU-UUUU-UUUU-UUUU-UUUU-UUUU-UUUU-UUUU")]   // U is no character of the alphabet
    public void What_is_no_code_reads_as_none(string text) => Assert.Null(RecoveryCode.Read(text));

    [Fact]
    public void A_code_with_a_group_left_out_reads_as_none() =>
        Assert.Null(RecoveryCode.Read(string.Join('-', RecoveryCode.Text(Secret).Split('-').Skip(1))));

    static byte[] NewKey() => RandomNumberGenerator.GetBytes(Sealing.KeySize);

    [Fact]
    public void A_keyring_reads_back_as_it_was_written()
    {
        var key = NewKey();
        var ring = new Keyring(new SealKey(key).Id, [new KeySlot(SlotKind.System, [1, 2, 3]), KeySlot.Recovery(key, Secret)]);
        Assert.Equal(KeyringShape.Whole, Keyring.Read(ring.ToBytes(), out var read));
        Assert.Equal(ring.KeyId, read!.KeyId);
        Assert.Equal(ring.Slots.Select(s => (s.Kind, Convert.ToHexString(s.Data))), read.Slots.Select(s => (s.Kind, Convert.ToHexString(s.Data))));
        Assert.Equal([1, 2, 3], read.Find(SlotKind.System)!.Data);
    }

    [Fact]
    public void A_slot_put_in_takes_the_place_of_the_slot_of_its_kind()
    {
        var ring = new Keyring(Guid.NewGuid(), [new KeySlot(SlotKind.System, [1]), new KeySlot(SlotKind.Recovery, [2])]);
        var again = ring.With(new KeySlot(SlotKind.System, [3]));
        Assert.Equal([(SlotKind.System, 3), (SlotKind.Recovery, 2)], again.Slots.Select(s => (s.Kind, (int)s.Data[0])));
    }

    [Fact]
    public void A_recovery_slot_opens_by_its_code_only_and_only_for_its_key()
    {
        var key = NewKey();
        var id = new SealKey(key).Id;
        var slot = KeySlot.Recovery(key, Secret);
        Assert.Equal(key, slot.OpenRecovery(id, Secret));
        Assert.Null(slot.OpenRecovery(id, [.. Secret.Select(b => (byte)(b ^ 1))]));   // another code
        Assert.Null(slot.OpenRecovery(Guid.NewGuid(), Secret));                       // the slot moved to another key's keyring
        byte[] altered = [.. slot.Data];
        altered[^1] ^= 1;
        Assert.Null(new KeySlot(SlotKind.Recovery, altered).OpenRecovery(id, Secret));
    }

    [Theory]
    [InlineData("", KeyringShape.NotWhole)]
    [InlineData("6E6F742061206B657972696E67", KeyringShape.NotWhole)]   // no mark: something else in its place
    [InlineData("DA054B52", KeyringShape.NotWhole)]                     // the mark alone
    [InlineData("DA054B5202", KeyringShape.Later)]                      // a version this build does not read
    public void A_file_that_is_not_a_whole_keyring_is_told_from_a_later_build_s(string hex, KeyringShape shape) =>
        Assert.Equal(shape, Keyring.Read(Convert.FromHexString(hex), out _));

    /// <summary>A later build that adds a kind of slot says so by its version; a kind this build does not know in its own
    /// version is damage, which the owner can meet, never a later build's keyring left waiting for ever.</summary>
    [Fact]
    public void A_keyring_cut_short_with_a_kind_unknown_or_twice_is_not_whole()
    {
        var key = NewKey();
        var recovery = KeySlot.Recovery(key, Secret);
        var bytes = new Keyring(new SealKey(key).Id, [recovery]).ToBytes();
        Assert.Equal(KeyringShape.NotWhole, Keyring.Read(bytes[..^1], out _));
        Assert.Equal(KeyringShape.NotWhole, Keyring.Read([.. bytes, 0], out _));
        Assert.Equal(KeyringShape.NotWhole, Keyring.Read(new Keyring(new SealKey(key).Id, [new KeySlot((SlotKind)9, [1])]).ToBytes(), out _));
        Assert.Equal(KeyringShape.NotWhole, Keyring.Read(new Keyring(new SealKey(key).Id, [new KeySlot(0, [1])]).ToBytes(), out _));
        Assert.Equal(KeyringShape.NotWhole, Keyring.Read(new Keyring(new SealKey(key).Id, [recovery, recovery]).ToBytes(), out _));
    }

    [Fact]
    public void A_slot_too_long_for_the_format_is_refused_as_written() =>
        Assert.Throws<ArgumentException>(() => new Keyring(Guid.NewGuid(), [new KeySlot(SlotKind.System, new byte[ushort.MaxValue + 1])]).ToBytes());

    /// <summary>The recovery slot is permanent too, read here as written down, apart from the code that writes it: a salt
    /// and a nonce, the key under HKDF-SHA256 of the secret with that salt and "daoris keyring recovery", its tag, and
    /// "daoris keyring slot", the kind and the key id bound in.</summary>
    [Fact]
    public void A_recovery_slot_is_the_salt_the_nonce_and_the_key_under_the_code_with_its_kind_and_key_id_bound_in()
    {
        var key = NewKey();
        var id = new SealKey(key).Id;
        var data = KeySlot.Recovery(key, Secret).Data;
        var wrapping = new byte[32];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, Secret, wrapping, data.AsSpan(0, 16), "daoris keyring recovery"u8);
        var opened = new byte[32];
        using var aes = new AesGcm(wrapping, 16);
        byte[] bound = [.. "daoris keyring slot"u8, 2, .. id.ToByteArray()];
        aes.Decrypt(data.AsSpan(16, 12), data.AsSpan(28, 32), data.AsSpan(60, 16), opened, bound);
        Assert.Equal(key, opened);
    }

    [Fact]
    public void A_key_s_answer_never_prints_its_recovery_code()
    {
        var code = RecoveryCode.New(out _);
        var answer = new Kept.Key(new SealKey(NewKey()), []) { NewRecoveryCode = code };
        Assert.DoesNotContain(code, answer.ToString());
    }
}
