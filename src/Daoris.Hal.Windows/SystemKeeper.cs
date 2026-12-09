using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Daoris.Hal.Windows;

/// <summary>The sealing key on Windows: 32 random bytes the system's data protection seals for this user (DPAPI), in one
/// file, `key`, in the folder the layer above gives, which must be this machine's and never roam: a mark, a version, the
/// key's id, then the system's blob. It is made by a whole write that lands only where nothing is, so of keepers racing the
/// first makes it and the rest read it. A key the system will not open for this user is lost (another user's or machine's,
/// or a reset password's: NTE_BAD_KEY_STATE; damaged or cut: ERROR_INVALID_DATA, ERROR_INVALID_PARAMETER; design 56's
/// spike-7): it is moved aside to `key.{its id}.lost`, a name its own, so keepers that found it lost together leave one
/// file aside, and the old password opens it again. A file this build does not read, or any other refusal, makes nothing.
/// DPAPI is called directly, as .NET's shared framework has no call for it (`ProtectedData` is a package of its own), with
/// no entropy, which would sit beside the blob and protect nothing.</summary>
public sealed class SystemKeeper(FilePath folder) : IKeeper
{
    const byte Version = 1;
    const int Mark = 4, IdAt = Mark + 1, BlobAt = IdAt + 16;
    static ReadOnlySpan<byte> Marked => [0xDA, 0x05, 0x4B, 0x59];

    readonly SystemFiles files = new();

    FilePath File => folder / "key";

    public async ValueTask<Kept> KeyAsync(CancellationToken ct = default)
    {
        string? setAside = null;
        try
        {
            for (var tries = 0; tries < 3; tries++)
            {
                if (await files.ReadAsync(File, ct) is not { } held)
                {
                    var (id, key) = (Guid.NewGuid(), RandomNumberGenerator.GetBytes(Sealing.KeySize));
                    if (Crypt(key, protect: true, out var refused) is not { } blob) return Unavailable("would not seal a key", refused);
                    byte[] record = [.. Marked, Version, .. id.ToByteArray(), .. blob];
                    await files.CreateFolderAsync(folder);
                    if (await files.CreateWholeAsync(File, record, ct)) return new Kept.Key(new SealKey(key), setAside is null ? [] : [setAside]);
                    continue;   // another keeper made it first: its key is read
                }
                if (held.Length <= BlobAt || !held.AsSpan(0, Mark).SequenceEqual(Marked) || held[Mark] != Version)
                    return new Kept.Unavailable($"'{File}' is not a key this build reads, and is left as it is");
                var heldId = new Guid(held.AsSpan(IdAt, 16));
                if (Crypt(held[BlobAt..], protect: false, out var error) is { } opened)
                    return opened.Length == Sealing.KeySize ? new Kept.Key(new SealKey(opened), setAside is null ? [] : [setAside]) : new Kept.Unavailable($"'{File}' holds a key of {opened.Length} bytes");
                if (error is not (BadKeyState or InvalidData or InvalidParameter)) return Unavailable("would not open the key", error);
                var aside = folder / $"key.{heldId:N}.lost";
                files.MoveFree(File, aside);
                setAside = aside.Text;
            }
            return new Kept.Unavailable($"'{File}' changed under each of three asks, or '{setAside}' already holds a key set aside");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Kept.Unavailable($"'{File}': {e.Message}"); }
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
            finally { LocalFree(output.Data); }
        }
        finally { Marshal.FreeHGlobal(input.Data); }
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
