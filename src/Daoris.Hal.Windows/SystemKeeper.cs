using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Daoris.Hal.Windows;

/// <summary>The keyring on Windows (<see cref="Keyring"/>), in one file, `keyring`, in the folder the layer above gives,
/// which must be this machine's and never roam: the key's system slot is the key in a blob the system's data protection
/// seals for this user (DPAPI), opened unattended; its recovery slot opens by the owner's code. The first keyring is made
/// with both, its system blob opened again before it is kept (so a logon whose data protection cannot work makes nothing),
/// by a whole write that lands only where nothing is, so of keepers racing the first makes it and the rest read it. A
/// keyring the system will not open, or one not whole, is refused and left as it is: a refusal is no proof of loss (a
/// domain user off the network opens it again once the domain is in reach; design 56's `fable-seal-2.md`), and
/// ERROR_INVALID_DATA and ERROR_INVALID_PARAMETER, what a damaged or cut blob gave (design 56's spike-7), only say that
/// waiting will not help. A change of the keyring (the system slot made again after a recovery, a new code, starting
/// over) holds `keyring.lock` for its length, a file opened sharing nothing and gone when let go, so changes take turns;
/// reading takes no turn, as a whole write shows a reader the old file or the new. Starting over moves exactly the bytes
/// refused, by the handle that read them, to `keyring.{their hash}.aside` (a suffix where that name is taken), never a
/// keyring that opened at its last look, and every answer names what was set aside until the owner removes it. The key
/// last opened is trusted while the file holds the bytes it came from, so an ask is one small read and a listing of the
/// folder, with no DPAPI call. DPAPI is called directly, as .NET's shared framework has no call for it (`ProtectedData`
/// is a package of its own), with no entropy, which would sit beside the blob and protect nothing.</summary>
public sealed class SystemKeeper(FilePath folder) : IKeeper
{
    const int Hashed = 16;
    static readonly Regex SetAsideName = new(@"^keyring\.[0-9a-f]{32}(\.[1-9][0-9]*)?\.aside$", RegexOptions.CultureInvariant);

    readonly SystemFiles files = new();
    Known? known;

    /// <summary>The key last opened, the keyring's bytes it came from, and the key's own bytes for a slot made again.</summary>
    sealed record Known(byte[] Held, byte[] Raw, SealKey Key);

    /// <summary>A keyring read: what it answers, and where it opened, the keyring and its key's bytes.</summary>
    sealed record Opened(Kept Answer, Keyring? Ring, byte[]? Raw);

    /// <summary>A new key, its keyring of both ways, and the recovery code given once.</summary>
    sealed record Made(byte[] Key, Keyring Ring, string Code);

    FilePath Ring => folder / "keyring";

    public async ValueTask<Kept> KeyAsync(CancellationToken ct = default)
    {
        try
        {
            for (var tries = 0; ; tries++)
            {
                if (await files.ReadAsync(Ring, ct) is { } held) return (await Open(held)).Answer;
                if (tries == 2) return new Kept.Unavailable($"'{Ring}' changed under each of three asks");
                if (Make(out var why) is not { } made) return why!;
                try
                {
                    if (await Land(made, ct) is { } kept) return kept;   // else another keeper's landed first: it is read
                }
                finally { CryptographicOperations.ZeroMemory(made.Key); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Kept.Unavailable($"'{Ring}': {e.Message}"); }
    }

    public async ValueTask<Kept> RecoverAsync(string code, CancellationToken ct = default) => await Changing(async () =>
    {
        if (await files.ReadAsync(Ring, ct) is not { } held) return await KeyAsync(ct);
        var now = await Open(held);
        if (now.Answer is not Kept.Refused refused) return now.Answer;   // it opens, or is a later build's: nothing to recover
        if (RecoveryCode.Read(code) is not { } secret) return refused with { Why = $"'{code}' is no recovery code: a character is mistyped or left out" };
        Keyring.Read(held, out var ring);
        var key = ring?.Find(SlotKind.Recovery)?.OpenRecovery(ring.KeyId, secret);
        CryptographicOperations.ZeroMemory(secret);
        if (key is null) return refused with { Why = $"'{Ring}': the recovery code given does not open it" };
        try
        {
            if (Protected(key, out var why) is not { } blob) return why!;
            return await Write(ring!.With(new KeySlot(SlotKind.System, blob)), key, null, ct);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }, ct);

    public async ValueTask<Kept> NewRecoveryCodeAsync(CancellationToken ct = default) => await Changing(async () =>
    {
        if (await files.ReadAsync(Ring, ct) is not { } held) return await KeyAsync(ct);
        var now = await Open(held);
        if (now.Raw is not { } raw) return now.Answer;
        var code = RecoveryCode.New(out var secret);
        var slot = KeySlot.Recovery(raw, secret);
        CryptographicOperations.ZeroMemory(secret);
        return await Write(now.Ring!.With(slot), raw, code, ct);
    }, ct);

    public async ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default) => await Changing(async () =>
    {
        if (await files.ReadAsync(Ring, ct) is not { } held || Hash(held) != found) return await KeyAsync(ct);   // not the one shown
        var now = await Open(held);
        if (now.Answer is not Kept.Refused) return now.Answer;   // it opens again, or is a later build's: nothing moves
        if (Make(out var why) is not { } made) return why!;   // a new key that opens in this logon, before anything moves
        try
        {
            var names = Enumerable.Range(0, int.MaxValue).Select(n => folder / (n == 0 ? $"keyring.{found}.aside" : $"keyring.{found}.{n}.aside"));
            ct.ThrowIfCancellationRequested();   // the last moment a cancel still changes nothing: the move decides
            if (await files.MoveIfHoldingAsync(Ring, names, held, ct) is null) return await KeyAsync(ct);   // it changed meanwhile
            // The refused keyring is aside: starting over is done, and its new keyring is put in place whatever the caller does now.
            return await Land(made, CancellationToken.None) ?? await KeyAsync(CancellationToken.None);
        }
        finally { CryptographicOperations.ZeroMemory(made.Key); }
    }, ct);

    /// <summary>A change of the keyring, holding its lock for the change's length.</summary>
    async ValueTask<Kept> Changing(Func<Task<Kept>> change, CancellationToken ct)
    {
        try
        {
            await files.CreateFolderAsync(folder);
            using (await files.HoldAsync(folder / "keyring.lock", ct)) return await change();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Kept.Unavailable($"'{Ring}': {e.Message}"); }
    }

    /// <summary>What a keyring file answers: the key, by its system slot; a later build's keyring, unavailable; or refused,
    /// damaged where waiting will not help.</summary>
    async ValueTask<Opened> Open(byte[] held)
    {
        if (known is { } k && k.Held.AsSpan().SequenceEqual(held)) return new(new Kept.Key(k.Key, await SetAside()), Read(held), k.Raw);
        var shape = Keyring.Read(held, out var ring);
        if (shape == KeyringShape.Later) return new(new Kept.Unavailable($"'{Ring}' is a keyring of a later build, and is left as it is"), null, null);
        var (damaged, why) = (true, "it is not a whole keyring");
        if (ring?.Find(SlotKind.System) is { } system)
        {
            if (Crypt(system.Data, protect: false, out var error) is { } opened)
            {
                if (opened.Length == Sealing.KeySize && new SealKey(opened).Id == ring.KeyId)
                {
                    known = new(held, opened, new SealKey(opened));
                    return new(new Kept.Key(known.Key, await SetAside()), ring, opened);
                }
                CryptographicOperations.ZeroMemory(opened);
                why = "its system slot opens to another key";
            }
            else (damaged, why) = (error is InvalidData or InvalidParameter, $"the system's data protection will not open it: {new Win32Exception(error).Message}");
        }
        else if (ring is not null) why = "it holds no way this system opens";
        return new(new Kept.Refused(damaged, Hash(held), $"'{Ring}': {why}", await SetAside()), ring, null);
    }

    static Keyring? Read(byte[] held) => Keyring.Read(held, out var ring) == KeyringShape.Whole ? ring : null;

    /// <summary>The keyring changed, written whole in the old one's place, its key known from then on.</summary>
    async Task<Kept> Write(Keyring ring, byte[] raw, string? code, CancellationToken ct)
    {
        var bytes = ring.ToBytes();
        await files.WriteWholeAsync(Ring, bytes, ct);
        var key = new SealKey(raw);
        known = new(bytes, [.. raw], key);
        return new Kept.Key(key, await SetAside()) { NewRecoveryCode = code };
    }

    /// <summary>The new keyring put in place where none is; none where another keeper's landed first.</summary>
    async ValueTask<Kept?> Land(Made made, CancellationToken ct)
    {
        var bytes = made.Ring.ToBytes();
        await files.CreateFolderAsync(folder);
        if (!await files.CreateWholeAsync(Ring, bytes, ct)) return null;
        var key = new SealKey(made.Key);
        known = new(bytes, [.. made.Key], key);
        return new Kept.Key(key, await SetAside()) { NewRecoveryCode = made.Code };
    }

    /// <summary>A new key, its keyring of a system slot (its blob opened again to the same key) and a recovery slot, and the
    /// code; or why there is none.</summary>
    static Made? Make(out Kept.Unavailable? why)
    {
        var key = RandomNumberGenerator.GetBytes(Sealing.KeySize);
        if (Protected(key, out why) is not { } blob)
        {
            CryptographicOperations.ZeroMemory(key);
            return null;
        }
        var code = RecoveryCode.New(out var secret);
        var ring = new Keyring(new SealKey(key).Id, [new KeySlot(SlotKind.System, blob), KeySlot.Recovery(key, secret)]);
        CryptographicOperations.ZeroMemory(secret);
        return new(key, ring, code);
    }

    /// <summary>The key in a blob the system's data protection seals for this user, opened again to the same key; or why not.</summary>
    static byte[]? Protected(byte[] key, out Kept.Unavailable? why)
    {
        var blob = Crypt(key, protect: true, out var error);
        var again = blob is null ? null : Crypt(blob, protect: false, out error);
        var same = again is not null && again.AsSpan().SequenceEqual(key);
        if (again is not null) CryptographicOperations.ZeroMemory(again);
        why = same ? null : new($"the system's data protection {(blob is null ? "would not seal a key" : "would not open a key it had just sealed")}: {new Win32Exception(error).Message}");
        return same ? blob : null;
    }

    /// <summary>What the owner is shown of a keyring file, and what starting over takes: the first 16 bytes of its SHA-256.</summary>
    static string Hash(byte[] held) => Convert.ToHexStringLower(SHA256.HashData(held), 0, Hashed);

    /// <summary>The keyrings set aside in the folder, by name; none where it may not be listed, which hides nothing of the key.</summary>
    async ValueTask<IReadOnlyList<string>> SetAside()
    {
        var aside = new List<string>();
        try
        {
            await foreach (var entry in files.ListAsync(folder))
                if (entry.Kind == EntryKind.File && SetAsideName.IsMatch(entry.Path.Name)) aside.Add(entry.Path.Text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        aside.Sort(StringComparer.Ordinal);
        return aside;
    }

    const int InvalidData = 13, InvalidParameter = 87;

    /// <summary>The data sealed or opened for this user, or none with the system's error. The system's prompt is forbidden.</summary>
    static byte[]? Crypt(byte[] data, bool protect, out int error)
    {
        error = 0;
        var input = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(Math.Max(data.Length, 1)) };
        try
        {
            Marshal.Copy(data, 0, input.Data, data.Length);
            if (!(protect ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output)))
            {
                error = Marshal.GetLastPInvokeError();
                return null;
            }
            try
            {
                var bytes = new byte[output.Size];
                Marshal.Copy(output.Data, bytes, 0, output.Size);
                return bytes;
            }
            finally { LocalFree(Cleared(output)); }
        }
        finally { Marshal.FreeHGlobal(Cleared(input)); }
    }

    /// <summary>The buffer's memory, its bytes zeroed first: one side of each call holds the plain key.</summary>
    static IntPtr Cleared(Blob blob)
    {
        Marshal.Copy(new byte[blob.Size], 0, blob.Data, blob.Size);
        return blob.Data;
    }

    const int UiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref Blob dataIn, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(ref Blob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
}
