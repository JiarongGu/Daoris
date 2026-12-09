using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Daoris.Hal;

/// <summary>The recovery code the owner keeps on paper: 20 random bytes written as eight groups of four Crockford base32
/// characters and a ninth that checks them, as BitLocker's recovery password and 1Password's Emergency Kit are kept. It
/// reads as the owner may type or paste it: any case, any spaces, line breaks or dashes between, I and L for 1, O for 0;
/// one character mistyped is caught by the check before any key is tried, but for about one in a million, which the key's
/// own tag then refuses.</summary>
internal static class RecoveryCode
{
    public const int Size = 20;
    const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    const int Characters = Size * 8 / 5, Check = 4, Group = 4;

    /// <summary>A new code, its secret given beside it.</summary>
    public static string New(out byte[] secret) => Text(secret = RandomNumberGenerator.GetBytes(Size));

    /// <summary>The code of a secret: its groups, then the check group (the first 20 bits of the secret's SHA-256).</summary>
    public static string Text(ReadOnlySpan<byte> secret)
    {
        if (secret.Length != Size) throw new ArgumentException($"a recovery secret is {Size} bytes", nameof(secret));
        var all = Base32(secret) + Base32(SHA256.HashData(secret).AsSpan(0, 5))[..Check];
        return string.Join('-', Enumerable.Range(0, all.Length / Group).Select(g => all.Substring(g * Group, Group)));
    }

    /// <summary>The secret of a code as typed; none where it is no code or its check fails.</summary>
    public static byte[]? Read(string text)
    {
        var all = new StringBuilder();
        foreach (var c in text.ToUpperInvariant())
            switch (c)
            {
                case var between when char.IsWhiteSpace(between) || char.GetUnicodeCategory(between) == System.Globalization.UnicodeCategory.DashPunctuation: continue;
                case 'I' or 'L': all.Append('1'); break;
                case 'O': all.Append('0'); break;
                default:
                    if (!Alphabet.Contains(c)) return null;
                    all.Append(c);
                    break;
            }
        if (all.Length != Characters + Check) return null;
        var secret = new byte[Size];
        ulong bits = 0;
        int count = 0, at = 0;
        foreach (var c in all.ToString(0, Characters))
        {
            bits = bits << 5 | (uint)Alphabet.IndexOf(c);
            if ((count += 5) >= 8) secret[at++] = (byte)(bits >> (count -= 8));
        }
        return Text(secret).Replace("-", "") == all.ToString() ? secret : null;
    }

    static string Base32(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder();
        ulong bits = 0;
        var count = 0;
        foreach (var b in bytes)
        {
            bits = bits << 8 | b;
            for (count += 8; count >= 5; count -= 5) text.Append(Alphabet[(int)(bits >> (count - 5)) & 31]);
        }
        return text.ToString();
    }
}

internal enum SlotKind : byte { System = 1, Recovery = 2 }

/// <summary>One way to the key: the key wrapped by one protector. A system slot's bytes are that system's (on Windows a DPAPI
/// blob of the key); a recovery slot's are the key in AES-256-GCM under a key drawn from the recovery code (HKDF-SHA256 with
/// a salt of its own), the keyring's key id and the slot's kind bound in, so it opens no other keyring's key.</summary>
internal sealed record KeySlot(SlotKind Kind, byte[] Data)
{
    const int Salt = 16, Nonce = 12, Tag = 16;

    public static KeySlot Recovery(byte[] key, ReadOnlySpan<byte> secret)
    {
        var data = new byte[Salt + Nonce + key.Length + Tag];
        RandomNumberGenerator.Fill(data.AsSpan(0, Salt + Nonce));
        using var aes = Wrap(secret, data.AsSpan(0, Salt));
        aes.Encrypt(data.AsSpan(Salt, Nonce), key, data.AsSpan(Salt + Nonce, key.Length), data.AsSpan(^Tag), Bound(new SealKey(key).Id));
        return new(SlotKind.Recovery, data);
    }

    /// <summary>The key this recovery slot holds, opened by the code's secret; none where the code is another, the slot is
    /// another keyring's, or it was altered.</summary>
    public byte[]? OpenRecovery(Guid keyId, ReadOnlySpan<byte> secret)
    {
        if (Kind != SlotKind.Recovery || Data.Length != Salt + Nonce + Sealing.KeySize + Tag) return null;
        var key = new byte[Sealing.KeySize];
        using var aes = Wrap(secret, Data.AsSpan(0, Salt));
        try { aes.Decrypt(Data.AsSpan(Salt, Nonce), Data.AsSpan(Salt + Nonce, key.Length), Data.AsSpan(^Tag), key, Bound(keyId)); }
        catch (AuthenticationTagMismatchException) { return null; }
        if (new SealKey(key).Id == keyId) return key;
        CryptographicOperations.ZeroMemory(key);
        return null;
    }

    /// <summary>AES-GCM under the key drawn from the code's secret and the salt, the drawn key cleared once it is taken.</summary>
    static AesGcm Wrap(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> salt)
    {
        Span<byte> wrapping = stackalloc byte[Sealing.KeySize];
        try
        {
            HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, wrapping, salt, "daoris keyring recovery"u8);
            return new AesGcm(wrapping, Tag);
        }
        finally { CryptographicOperations.ZeroMemory(wrapping); }
    }

    static byte[] Bound(Guid keyId) => [.. "daoris keyring slot"u8, (byte)SlotKind.Recovery, .. keyId.ToByteArray()];
}

internal enum KeyringShape { Whole, NotWhole, Later }

/// <summary>The keyring file a keeper writes: a mark, a version, the key's id, then each slot as its kind, its length and its
/// bytes, each kind once. Any one slot opens the key; a slot made again takes its kind's place, so the key never changes
/// and no value is sealed again. A later version is a later build's keyring (a build that adds a kind of slot says so by
/// its version); a kind this version does not know is damage.</summary>
internal sealed record Keyring(Guid KeyId, IReadOnlyList<KeySlot> Slots)
{
    const byte Version = 1;
    const int Mark = 4, Head = Mark + 1 + 16;
    static ReadOnlySpan<byte> Marked => [0xDA, 0x05, 0x4B, 0x52];

    public KeySlot? Find(SlotKind kind) => Slots.FirstOrDefault(s => s.Kind == kind);

    public Keyring With(KeySlot slot) =>
        this with { Slots = Find(slot.Kind) is null ? [.. Slots, slot] : [.. Slots.Select(s => s.Kind == slot.Kind ? slot : s)] };

    public byte[] ToBytes()
    {
        var bytes = new List<byte>(Head + Slots.Sum(s => 3 + s.Data.Length));
        bytes.AddRange(Marked);
        bytes.Add(Version);
        bytes.AddRange(KeyId.ToByteArray());
        foreach (var slot in Slots)
        {
            if (slot.Data.Length > ushort.MaxValue) throw new ArgumentException($"a slot holds at most {ushort.MaxValue} bytes, not {slot.Data.Length}");
            bytes.Add((byte)slot.Kind);
            bytes.Add((byte)(slot.Data.Length >> 8));
            bytes.Add((byte)slot.Data.Length);
            bytes.AddRange(slot.Data);
        }
        return [.. bytes];
    }

    public static KeyringShape Read(ReadOnlySpan<byte> bytes, out Keyring? keyring)
    {
        keyring = null;
        if (bytes.Length <= Mark || !bytes.StartsWith(Marked)) return KeyringShape.NotWhole;
        if (bytes[Mark] != Version) return bytes[Mark] > Version ? KeyringShape.Later : KeyringShape.NotWhole;
        if (bytes.Length < Head) return KeyringShape.NotWhole;
        var slots = new List<KeySlot>();
        for (var at = Head; at < bytes.Length;)
        {
            if (bytes.Length - at < 3) return KeyringShape.NotWhole;
            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 1)..]);
            if (bytes.Length - at - 3 < length) return KeyringShape.NotWhole;
            var kind = (SlotKind)bytes[at];
            if (!Enum.IsDefined(kind) || slots.Any(s => s.Kind == kind)) return KeyringShape.NotWhole;
            slots.Add(new(kind, bytes.Slice(at + 3, length).ToArray()));
            at += 3 + length;
        }
        keyring = new(new Guid(bytes[(Mark + 1)..Head]), slots);
        return KeyringShape.Whole;
    }
}
