using System.Security.Cryptography;

namespace Daoris.Hal;

public interface ISeal
{
    /// <summary>Refuses with a <see cref="CryptographicException"/> bearing the system's message; the plain bytes are never returned.</summary>
    byte[] Seal(ReadOnlySpan<byte> plain);

    /// <summary>A value this build cannot read (too short, another format, a mechanism this system lacks) is damaged.</summary>
    Opened Open(ReadOnlySpan<byte> sealedValue);
}

public abstract record Opened
{
    Opened() { }

    public sealed record Value(byte[] Plain) : Opened;

    /// <summary>The system will not open it now and may later (another user's or machine's, a reset password's).</summary>
    public sealed record NotHere(string Why) : Opened;

    public sealed record Damaged(string Why) : Opened;
}
