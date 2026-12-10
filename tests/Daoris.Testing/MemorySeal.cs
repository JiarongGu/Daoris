using System.Security.Cryptography;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The seal contract in memory, for the layers above to test on: what it seals it keeps, under an envelope of the
/// real one's shape (the format, the mechanism, then a random name for the value). One instance is one user on one machine,
/// so a test that restarts the layer above keeps the instance; a blob it never made, another instance's too, is damaged. While
/// <see cref="Here"/> is false every opening of its own is "not here", so a layer above can test asking the owner again.</summary>
public sealed class MemorySeal : ISeal
{
    const int Name = 16;
    readonly Dictionary<string, byte[]> kept = [];

    public bool Here { get; set; } = true;

    public byte[] Seal(ReadOnlySpan<byte> plain)
    {
        var name = RandomNumberGenerator.GetBytes(Name);
        var sealedValue = new byte[2 + Name];
        sealedValue[0] = sealedValue[1] = 1;
        name.CopyTo(sealedValue, 2);
        lock (kept) kept[Convert.ToHexString(name)] = plain.ToArray();
        return sealedValue;
    }

    public Opened Open(ReadOnlySpan<byte> sealedValue)
    {
        if (sealedValue.Length != 2 + Name || sealedValue[0] != 1 || sealedValue[1] != 1) return new Opened.Damaged("not a value this seal made");
        byte[]? plain;
        lock (kept) kept.TryGetValue(Convert.ToHexString(sealedValue[2..]), out plain);
        if (plain is null) return new Opened.Damaged("not a value this seal made");
        return Here ? new Opened.Value([.. plain]) : new Opened.NotHere("the stand-in is set away");
    }
}
