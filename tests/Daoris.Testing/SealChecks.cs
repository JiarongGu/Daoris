using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The seal contract, written once: the stand-in's tests and each system's derive it. What the vault above relies on:
/// a value sealed opens to itself, and what is not a value this seal made is told damaged.</summary>
public abstract class SealChecks
{
    protected abstract ISeal Open();

    static byte[] Plain(Opened opened) => Assert.IsType<Opened.Value>(opened).Plain;

    [Theory]
    [InlineData(new byte[] { 1, 2, 3, 250 })]
    [InlineData(new byte[0])]
    public void A_value_sealed_opens_to_itself_and_the_sealed_form_is_not_the_value(byte[] plain)
    {
        var seal = Open();
        var sealedValue = seal.Seal(plain);
        Assert.Equal(plain, Plain(seal.Open(sealedValue)));
        Assert.NotEqual(plain, sealedValue);
    }

    [Fact]
    public void An_altered_value_a_cut_one_and_another_format_are_damaged()
    {
        var seal = Open();
        var sealedValue = seal.Seal([9, 8, 7, 6, 5, 4, 3, 2, 1]);
        var flipped = (byte[])sealedValue.Clone();
        flipped[^1] ^= 0xFF;
        var anotherFormat = (byte[])sealedValue.Clone();
        anotherFormat[0] = 2;
        Assert.IsType<Opened.Damaged>(seal.Open(flipped));
        Assert.IsType<Opened.Damaged>(seal.Open(sealedValue[..^1]));
        Assert.IsType<Opened.Damaged>(seal.Open(sealedValue[..1]));
        Assert.IsType<Opened.Damaged>(seal.Open([]));
        Assert.IsType<Opened.Damaged>(seal.Open(anotherFormat));
    }
}
