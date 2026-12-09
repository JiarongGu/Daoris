using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Daoris.Hal.Windows;

/// <summary>The sealing key on Windows: 32 random bytes the system's data protection seals for this user (DPAPI), in one
/// file, `key`, in the folder the layer above gives, which must be this machine's and never roam: a mark, a version, then
/// the system's blob (the key's id is its own hash, so nothing beside it can disagree). A new key is opened again before
/// it is kept, so a logon whose data protection cannot work (one without the user's credentials, a profile not loaded)
/// moves nothing and makes nothing; it is made by a whole write that lands only where nothing is, so of keepers racing the
/// first makes it and the rest read it. A key the system will not open for this user is lost (another user's or machine's,
/// or a reset password's: NTE_BAD_KEY_STATE; damaged or cut: ERROR_INVALID_DATA, ERROR_INVALID_PARAMETER; design 56's
/// spike-7): it is moved aside to `key.{its hash}.lost`, a name its own, by the handle that read it, so keepers that found
/// it lost together leave one file aside and never move the key made after it; the old password opens it again, and every
/// answer names it until the owner removes it. A file this build does not read, or any other refusal, makes nothing.
/// DPAPI is called directly, as .NET's shared framework has no call for it (`ProtectedData` is a package of its own), with
/// no entropy, which would sit beside the blob and protect nothing.</summary>
public sealed class SystemKeeper(FilePath folder) : IKeeper
{
    const byte Version = 1;
    const int Mark = 4, BlobAt = Mark + 1, Hashed = 16;
    static ReadOnlySpan<byte> Marked => [0xDA, 0x05, 0x4B, 0x59];

    readonly SystemFiles files = new();

    FilePath File => folder / "key";

    public async ValueTask<Kept> KeyAsync(CancellationToken ct = default)
    {
        try
        {
            FilePath? blocked = null;
            for (var tries = 0; tries < 3; tries++)
            {
                var held = await files.ReadAsync(File, ct);
                if (held is not null)
                {
                    if (!held.AsSpan().StartsWith(Marked) || held.Length > Mark && held[Mark] != Version)
                        return new Kept.Unavailable($"'{File}' is not a key this build reads, and is left as it is");
                    var opened = Crypt(held[Math.Min(held.Length, BlobAt)..], protect: false, out var error);
                    if (opened is { Length: Sealing.KeySize }) return await Found(opened);
                    if (opened is not null) return new Kept.Unavailable($"'{File}' holds {opened.Length} bytes, not a key this build made");
                    if (error is not (BadKeyState or InvalidData or InvalidParameter)) return Unavailable("would not open the key", error);
                }
                if (Made(out var why) is not { } made) return why!;
                var (key, blob) = made;
                blocked = held is not null && !files.MoveIfHolding(File, Aside(held), held) ? Aside(held) : null;
                byte[] record = [.. Marked, Version, .. blob];
                await files.CreateFolderAsync(folder);
                if (await files.CreateWholeAsync(File, record, ct)) return await Found(key);
                CryptographicOperations.ZeroMemory(key);   // another keeper's landed first, or the lost one stayed: read again
            }
            return new Kept.Unavailable(blocked is null ? $"'{File}' changed under each of three asks"
                : $"'{File}' can no longer be opened, and '{blocked}' already holds a key set aside: both are left as they are");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Kept.Unavailable($"'{File}': {e.Message}"); }
    }

    public ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default) => throw new NotImplementedException(found);

    /// <summary>A new key and its blob, the blob opened again to the same key; or why there is none.</summary>
    static (byte[] Key, byte[] Blob)? Made(out Kept.Unavailable? why)
    {
        var key = RandomNumberGenerator.GetBytes(Sealing.KeySize);
        var blob = Crypt(key, protect: true, out var error);
        var again = blob is null ? null : Crypt(blob, protect: false, out error);
        var same = again is not null && again.AsSpan().SequenceEqual(key);
        if (again is not null) CryptographicOperations.ZeroMemory(again);
        why = same ? null : Unavailable(blob is null ? "would not seal a key" : "would not open a key it had just sealed", error);
        if (same) return (key, blob!);
        CryptographicOperations.ZeroMemory(key);
        return null;
    }

    FilePath Aside(byte[] lost) => folder / $"key.{Convert.ToHexStringLower(SHA256.HashData(lost), 0, Hashed)}.lost";

    async ValueTask<Kept> Found(byte[] key)
    {
        var setAside = new List<string>();
        await foreach (var entry in files.ListAsync(folder))
            if (entry.Path.Name is { Length: 4 + 2 * Hashed + 5 } name && name.StartsWith("key.", StringComparison.Ordinal) && name.EndsWith(".lost", StringComparison.Ordinal))
                setAside.Add(entry.Path.Text);
        setAside.Sort(StringComparer.Ordinal);
        return new Kept.Key(new SealKey(key), setAside);
    }

    static Kept.Unavailable Unavailable(string what, int error) => new($"the system's data protection {what}: {new Win32Exception(error).Message}");

    const int InvalidData = 13, InvalidParameter = 87, BadKeyState = unchecked((int)0x8009000B);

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
