using System.Security.Cryptography;
using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The keyring's system slot in memory, for the stand-in keeper (<see cref="Keeper"/>): a key of its own stands for
/// this user's, and each blob names whose it is in its first 16 bytes, so a blob of another slot (another user, another
/// machine, a reset password) is refused as one that may open yet, and one altered or cut as damaged, as DPAPI refuses
/// them. <see cref="Seals"/> off is a logon whose protection seals nothing now.</summary>
public sealed class MemorySlot : ISystemSlot
{
    const int User = 16, Nonce = 12, Tag = 16;
    readonly byte[] key = RandomNumberGenerator.GetBytes(32);
    readonly byte[] user = Guid.NewGuid().ToByteArray();

    public bool Seals { get; set; } = true;

    public byte[]? Seal(byte[] plain, out string why)
    {
        why = Seals ? "" : "this logon's protection seals nothing now";
        if (!Seals) return null;
        var blob = new byte[User + Nonce + plain.Length + Tag];
        user.CopyTo(blob, 0);
        RandomNumberGenerator.Fill(blob.AsSpan(User, Nonce));
        using var aes = new AesGcm(key, Tag);
        aes.Encrypt(blob.AsSpan(User, Nonce), plain, blob.AsSpan(User + Nonce, plain.Length), blob.AsSpan(^Tag), user);
        return blob;
    }

    public byte[]? Open(byte[] blob, out bool damaged, out string why)
    {
        (damaged, why) = (true, "cut short");
        if (blob.Length < User + Nonce + Tag) return null;
        (damaged, why) = (false, "sealed for another user");
        if (!blob.AsSpan(0, User).SequenceEqual(user)) return null;
        var plain = new byte[blob.Length - User - Nonce - Tag];
        using var aes = new AesGcm(key, Tag);
        try { aes.Decrypt(blob.AsSpan(User, Nonce), blob.AsSpan(User + Nonce, plain.Length), blob.AsSpan(^Tag), plain, user); }
        catch (AuthenticationTagMismatchException)
        {
            (damaged, why) = (true, "altered");
            return null;
        }
        (damaged, why) = (false, "");
        return plain;
    }
}
