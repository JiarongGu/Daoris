using System.Security.Cryptography;

namespace Daoris.Hal;

/// <summary>Sealing a value with the system's own protection, per value: how the vault above keeps a key. Each sealed value
/// is an envelope, byte 0 the format (1), byte 1 the mechanism (1 = this user's DPAPI), then the system's blob. Recovery, and
/// any key of Daoris's own, are the vault's.</summary>
public interface ISeal
{
    /// <summary>The value sealed. Where the system refuses, a <see cref="CryptographicException"/> with the system's message;
    /// the plain bytes are never returned.</summary>
    byte[] Seal(ReadOnlySpan<byte> plain);

    /// <summary>The value, or why it is not to be had: a value this build cannot read (too short, another format, a mechanism
    /// this system does not have) is damaged.</summary>
    Opened Open(ReadOnlySpan<byte> sealedValue);
}

/// <summary>What opening a sealed value gave.</summary>
public abstract record Opened
{
    Opened() { }

    /// <summary>The value.</summary>
    public sealed record Value(byte[] Plain) : Opened;

    /// <summary>The system will not open it now (another user's or machine's, a reset password's) and may later: the vault
    /// asks the owner for the value again.</summary>
    public sealed record NotHere(string Why) : Opened;

    /// <summary>It will never open: cut, altered, or not of this build's making.</summary>
    public sealed record Damaged(string Why) : Opened;
}
