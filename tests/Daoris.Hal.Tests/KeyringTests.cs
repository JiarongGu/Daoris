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

    [Fact]
    public void A_code_is_read_as_the_owner_may_type_it_in_any_case_with_spaces_and_I_L_O_for_1_1_0()
    {
        var text = RecoveryCode.Text(Secret);
        Assert.Equal(Secret, RecoveryCode.Read(text.ToLowerInvariant().Replace('-', ' ')));
        Assert.Equal(Secret, RecoveryCode.Read(text.Replace('1', 'I').Replace('0', 'O')));
        Assert.Equal(Secret, RecoveryCode.Read(text.Replace('1', 'l')));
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

    [Fact]
    public void A_keyring_cut_short_is_not_whole_and_one_with_a_kind_this_build_does_not_know_is_a_later_build_s()
    {
        var key = NewKey();
        var bytes = new Keyring(new SealKey(key).Id, [KeySlot.Recovery(key, Secret)]).ToBytes();
        Assert.Equal(KeyringShape.NotWhole, Keyring.Read(bytes[..^1], out _));
        Assert.Equal(KeyringShape.NotWhole, Keyring.Read([.. bytes, 0], out _));
        Assert.Equal(KeyringShape.Later, Keyring.Read(new Keyring(new SealKey(key).Id, [new KeySlot((SlotKind)9, [1])]).ToBytes(), out _));
    }
}
