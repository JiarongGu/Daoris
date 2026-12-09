using System.Text;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>Daoris's envelope over a keeper in memory: each outcome of a sealing and an opening. The envelope is the mark
/// (0), the version (4), the key's id (5), the nonce (21), the value (33) and the tag (the last 16).</summary>
public sealed class SealingTests
{
    static readonly byte[] Token = Encoding.UTF8.GetBytes("a token the owner pasted");
    const string Purpose = "accounts/one/token";

    static async Task<byte[]> Sealed(Sealing sealing, byte[] plain) => Assert.IsType<SealResult.Sealed>(await sealing.SealAsync(plain, Purpose)).Value;

    [Theory]
    [InlineData("")]
    [InlineData("a token the owner pasted")]
    public async Task A_value_opens_to_itself_for_the_purpose_it_was_sealed_for(string plain)
    {
        var sealing = new Sealing(new MemoryKeeper());
        var value = await Sealed(sealing, Encoding.UTF8.GetBytes(plain));
        Assert.Equal(plain, Encoding.UTF8.GetString(Assert.IsType<OpenResult.Opened>(await sealing.OpenAsync(value, Purpose)).Value));
    }

    [Fact]
    public async Task A_value_sealed_twice_is_two_values_each_its_own_nonce()
    {
        var sealing = new Sealing(new MemoryKeeper());
        var (first, second) = (await Sealed(sealing, Token), await Sealed(sealing, Token));
        Assert.NotEqual(first, second);
        Assert.IsType<OpenResult.Opened>(await sealing.OpenAsync(first, Purpose));
        Assert.IsType<OpenResult.Opened>(await sealing.OpenAsync(second, Purpose));
    }

    [Fact]
    public async Task A_value_opened_for_another_purpose_is_damaged()
    {
        var sealing = new Sealing(new MemoryKeeper());
        Assert.IsType<OpenResult.Damaged>(await sealing.OpenAsync(await Sealed(sealing, Token), "accounts/two/token"));
    }

    [Theory]
    [InlineData(0, typeof(OpenResult.NotOurs))]    // the mark: not Daoris's envelope
    [InlineData(4, typeof(OpenResult.NotOurs))]    // the version: one this build does not read
    [InlineData(21, typeof(OpenResult.Damaged))]   // the nonce
    [InlineData(33, typeof(OpenResult.Damaged))]   // the value
    [InlineData(-1, typeof(OpenResult.Damaged))]   // the tag
    public async Task A_value_altered_is_damaged_unless_its_mark_or_version_says_it_is_not_ours(int at, Type expected)
    {
        var sealing = new Sealing(new MemoryKeeper());
        var value = await Sealed(sealing, Token);
        value[at < 0 ? value.Length + at : at] ^= 0x01;
        Assert.IsType(expected, await sealing.OpenAsync(value, Purpose));
    }

    [Theory]
    [InlineData(0, typeof(OpenResult.NotOurs))]    // nothing
    [InlineData(3, typeof(OpenResult.NotOurs))]    // not even the whole mark
    [InlineData(4, typeof(OpenResult.Damaged))]    // the mark, then nothing
    [InlineData(30, typeof(OpenResult.Damaged))]   // cut in the nonce
    [InlineData(-1, typeof(OpenResult.Damaged))]   // the tag's last byte gone
    public async Task A_value_cut_short_is_damaged_once_it_carries_the_mark(int length, Type expected)
    {
        var sealing = new Sealing(new MemoryKeeper());
        var value = await Sealed(sealing, Token);
        Assert.IsType(expected, await sealing.OpenAsync(value[..(length < 0 ? value.Length + length : length)], Purpose));
    }

    [Fact]
    public async Task A_value_Daoris_never_sealed_is_not_ours() =>
        Assert.IsType<OpenResult.NotOurs>(await new Sealing(new MemoryKeeper()).OpenAsync(Encoding.UTF8.GetBytes("a token kept as plain text, long enough to pass for an envelope"), Purpose));

    [Fact]
    public async Task A_key_set_aside_is_named_by_the_state_and_its_values_are_not_ours()
    {
        var keeper = new MemoryKeeper();
        var old = await Sealed(new Sealing(keeper), Token);
        var made = new Kept.Key(new SealKey(Guid.NewGuid(), new byte[Sealing.KeySize]), "keys/key.lost");
        keeper.Answer = made;
        var sealing = new Sealing(keeper);
        Assert.Equal(made, await sealing.StateAsync());
        Assert.IsType<OpenResult.NotOurs>(await sealing.OpenAsync(old, Purpose));
    }

    [Fact]
    public async Task Nothing_is_sealed_or_opened_while_the_key_is_unavailable_and_a_key_once_given_is_held()
    {
        var keeper = new MemoryKeeper();
        var value = await Sealed(new Sealing(keeper), Token);   // sealed in an earlier run
        var sealing = new Sealing(keeper);
        keeper.Answer = new Kept.Unavailable("locked");
        Assert.Equal("locked", Assert.IsType<SealResult.Unavailable>(await sealing.SealAsync(Token, Purpose)).Why);
        Assert.IsType<OpenResult.Unavailable>(await sealing.OpenAsync(value, Purpose));
        Assert.Equal(keeper.Answer, await sealing.StateAsync());
        keeper.Answer = null;
        Assert.IsType<OpenResult.Opened>(await sealing.OpenAsync(value, Purpose));
        keeper.Answer = new Kept.Unavailable("locked again");
        Assert.IsType<SealResult.Sealed>(await sealing.SealAsync(Token, Purpose));
    }

    [Fact]
    public async Task Where_no_key_is_kept_nothing_is_sealed_and_nothing_is_ours()
    {
        var keeper = new MemoryKeeper();
        var value = await Sealed(new Sealing(keeper), Token);
        keeper.Answer = new Kept.NotProtected("no keyring");
        var sealing = new Sealing(keeper);
        Assert.IsType<SealResult.NotProtected>(await sealing.SealAsync(Token, Purpose));
        Assert.IsType<OpenResult.NotOurs>(await sealing.OpenAsync(value, Purpose));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public void A_key_is_32_bytes(int length) => Assert.Throws<ArgumentException>(() => new SealKey(Guid.NewGuid(), new byte[length]));
}
