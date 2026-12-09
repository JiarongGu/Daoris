using System.Security.Cryptography;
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

    /// <summary>The format is permanent, so it is read here as written down, apart from the code that writes it: the key's id
    /// is the first 16 bytes of the key's SHA-256, and the version, the id and the purpose are bound in.</summary>
    [Fact]
    public async Task The_envelope_is_the_mark_the_version_the_key_s_id_the_nonce_and_the_value_with_its_tag()
    {
        var bytes = RandomNumberGenerator.GetBytes(Sealing.KeySize);
        var sealing = new Sealing(new MemoryKeeper { Answer = new Kept.Key(new SealKey(bytes), []) });
        var value = await Sealed(sealing, Token);
        Assert.Equal([0xDA, 0x05, 0x5E, 0xA1, 1], value[..5]);
        Assert.Equal(SHA256.HashData(bytes)[..16], value[5..21]);
        var plain = new byte[value.Length - 49];
        using var aes = new AesGcm(bytes, 16);
        byte[] bound = [.. value[4..21], .. Encoding.UTF8.GetBytes(Purpose)];
        aes.Decrypt(value[21..33], value[33..^16], value[^16..], plain, bound);
        Assert.Equal(Token, plain);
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

    /// <summary>A purpose is bound in as UTF-8, which has no form for half a surrogate pair: such a purpose would be bound in
    /// as the replacement character's bytes, the same as another purpose's.</summary>
    [Fact]
    public async Task A_purpose_that_is_not_whole_text_is_refused()
    {
        var sealing = new Sealing(new MemoryKeeper());
        var value = await Sealed(sealing, Token);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => sealing.SealAsync(Token, "\uD800").AsTask());
        await Assert.ThrowsAnyAsync<ArgumentException>(() => sealing.OpenAsync(value, "\uD800").AsTask());
    }

    [Theory]
    [InlineData(0, typeof(OpenResult.NotOurs))]    // the mark: not Daoris's envelope
    [InlineData(4, typeof(OpenResult.NotOurs))]    // the version: one this build does not read
    [InlineData(5, typeof(OpenResult.NotOurs))]    // the key's id: a key this machine does not hold
    [InlineData(21, typeof(OpenResult.Damaged))]   // the nonce
    [InlineData(33, typeof(OpenResult.Damaged))]   // the value
    [InlineData(-1, typeof(OpenResult.Damaged))]   // the tag
    public async Task A_value_altered_is_damaged_unless_its_mark_version_or_key_id_says_it_is_not_ours(int at, Type expected)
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
    public async Task The_state_is_the_keeper_s_answer_on_each_ask()
    {
        var keeper = new MemoryKeeper();
        var sealing = new Sealing(keeper);
        Assert.IsType<Kept.Key>(await sealing.StateAsync());
        keeper.Answer = new Kept.Unavailable("locked");
        Assert.Equal(keeper.Answer, await sealing.StateAsync());
    }

    public static TheoryData<Kept> NoKey => [new Kept.Unavailable("locked"), new Kept.Refused(false, "f00d", "will not open", [])];

    [Theory]
    [MemberData(nameof(NoKey))]
    public async Task Nothing_is_sealed_or_opened_while_the_key_is_unavailable_or_refused(Kept answer)
    {
        var keeper = new MemoryKeeper();
        var sealing = new Sealing(keeper);
        var value = await Sealed(sealing, Token);   // a sealing that has had a key holds none
        keeper.Answer = answer;
        Assert.IsType<SealResult.Unavailable>(await sealing.SealAsync(Token, Purpose));
        Assert.IsType<OpenResult.Unavailable>(await sealing.OpenAsync(value, Purpose));
        Assert.IsType<OpenResult.NotOurs>(await sealing.OpenAsync(Token, Purpose));   // what is not Daoris's needs no key to say so
        keeper.Answer = null;
        Assert.IsType<OpenResult.Opened>(await sealing.OpenAsync(value, Purpose));
    }

    [Fact]
    public async Task A_key_the_owner_replaces_seals_from_then_on_and_the_values_sealed_before_are_not_ours()
    {
        var keeper = new MemoryKeeper();
        var sealing = new Sealing(keeper);
        var old = await Sealed(sealing, Token);
        keeper.Answer = new Kept.Refused(false, "f00d", "will not open", []);
        var elsewhere = new Sealing(keeper);   // the owner replaces it through another sealing, as in another run
        Assert.Single(Assert.IsType<Kept.Key>(await elsewhere.ReplaceAsync("f00d")).SetAside);
        var value = await Sealed(sealing, Token);
        Assert.IsType<OpenResult.Opened>(await sealing.OpenAsync(value, Purpose));
        Assert.IsType<OpenResult.NotOurs>(await sealing.OpenAsync(old, Purpose));
    }

    [Fact]
    public async Task A_key_refused_opens_again_by_its_recovery_code_and_every_value_sealed_before_with_it()
    {
        var keeper = new MemoryKeeper();
        var sealing = new Sealing(keeper);
        var value = await Sealed(sealing, Token);
        var code = Assert.IsType<Kept.Key>(await sealing.NewRecoveryCodeAsync()).NewRecoveryCode!;
        keeper.Answer = new Kept.Refused(false, "f00d", "will not open", []);
        Assert.IsType<Kept.Refused>(await sealing.RecoverAsync(RecoveryCode.New(out _)));   // another code opens nothing
        Assert.IsType<Kept.Key>(await sealing.RecoverAsync(code));
        Assert.Equal(Token, Assert.IsType<OpenResult.Opened>(await sealing.OpenAsync(value, Purpose)).Value);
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
    public void A_key_is_32_bytes(int length) => Assert.Throws<ArgumentException>(() => new SealKey(new byte[length]));
}
