using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Daoris.Hal.Windows;

/// <summary>The sealing key on Windows: 32 random bytes the system's data protection seals for this user (DPAPI), in one
/// file, `key`, in the folder the layer above gives, which must be this machine's and never roam: a mark, a version, then
/// the system's blob (the key's id is its own hash, so nothing beside it can disagree). A new key is opened again before
/// it is kept, so a logon whose data protection cannot work makes nothing; it is made by a whole write that lands only
/// where nothing is, so of keepers racing the first makes it and the rest read it. A key file the system will not open,
/// or one damaged, is refused and left as it is: a refusal is no proof of loss (a domain user off the network opens it
/// again once the domain is in reach; design 56's `fable-seal-2.md`), and ERROR_INVALID_DATA and ERROR_INVALID_PARAMETER,
/// what a damaged or cut blob gave (design 56's spike-7), only say that waiting will not help. The owner's replace moves
/// exactly the bytes refused, by the handle that read them, to `key.{their hash}.aside` (a suffix where that name is
/// taken), never a key that opened at its last look, and every answer names what was set aside until the owner removes
/// it. The key last opened is trusted while the file holds the bytes it came from, so an ask is one small read and a
/// listing of the folder, with no DPAPI call. DPAPI is
/// called directly, as .NET's shared framework has no call for it (`ProtectedData` is a package of its own), with no
/// entropy, which would sit beside the blob and protect nothing.</summary>
public sealed class SystemKeeper(FilePath folder) : IKeeper
{
    const byte Version = 1;
    const int Mark = 4, BlobAt = Mark + 1, Hashed = 16;
    static ReadOnlySpan<byte> Marked => [0xDA, 0x05, 0x4B, 0x59];
    static readonly Regex SetAsideName = new(@"^key\.[0-9a-f]{32}(\.[1-9][0-9]*)?\.aside$", RegexOptions.CultureInvariant);

    readonly SystemFiles files = new();
    Known? known;

    sealed record Known(byte[] Held, SealKey Key);

    FilePath File => folder / "key";

    public async ValueTask<Kept> KeyAsync(CancellationToken ct = default)
    {
        try
        {
            for (var tries = 0; ; tries++)
            {
                if (await files.ReadAsync(File, ct) is { } held) return await Judge(held);
                if (tries == 2) return new Kept.Unavailable($"'{File}' changed under each of three asks");
                if (Made(out var why) is not { } made) return why!;
                try
                {
                    if (await Land(made, ct) is { } kept) return kept;   // else another keeper's landed first: it is read
                }
                finally { CryptographicOperations.ZeroMemory(made.Key); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Kept.Unavailable($"'{File}': {e.Message}"); }
    }

    public async ValueTask<Kept> ReplaceAsync(string found, CancellationToken ct = default)
    {
        try
        {
            if (await files.ReadAsync(File, ct) is not { } held || Hash(held) != found) return await KeyAsync(ct);   // not the key shown
            var now = await Judge(held);
            if (now is not Kept.Refused) return now;   // it opens again, or is a later build's: nothing moves
            if (Made(out var why) is not { } made) return why!;   // a new key that opens in this logon, before anything moves
            try
            {
                var names = Enumerable.Range(0, int.MaxValue).Select(n => folder / (n == 0 ? $"key.{found}.aside" : $"key.{found}.{n}.aside"));
                ct.ThrowIfCancellationRequested();   // the last moment a cancel still changes nothing: the move decides
                if (await files.MoveIfHoldingAsync(File, names, held, ct) is null) return await KeyAsync(ct);   // it changed meanwhile
                // The refused key is aside: the replace is done, and its new key is put in place whatever the caller does now.
                return await Land(made, CancellationToken.None) ?? await KeyAsync(CancellationToken.None);
            }
            finally { CryptographicOperations.ZeroMemory(made.Key); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Kept.Unavailable($"'{File}': {e.Message}"); }
    }

    /// <summary>What the key file holds: the key; a later build's key, unavailable; or refused, damaged where waiting will
    /// not help.</summary>
    async ValueTask<Kept> Judge(byte[] held)
    {
        if (known is { } k && k.Held.AsSpan().SequenceEqual(held)) return new Kept.Key(k.Key, await SetAside());
        if (held.Length > Mark && held.AsSpan().StartsWith(Marked) && held[Mark] > Version)
            return new Kept.Unavailable($"'{File}' is a key of a later build, and is left as it is");
        var (damaged, why) = (true, "it is not whole: a key of Daoris's begins with its mark and version");
        if (held.Length > Mark && held.AsSpan().StartsWith(Marked) && held[Mark] == Version)
        {
            if (Crypt(held[BlobAt..], protect: false, out var error) is { } opened)
            {
                if (opened.Length == Sealing.KeySize)
                {
                    var key = new SealKey(opened);
                    CryptographicOperations.ZeroMemory(opened);
                    known = new(held, key);
                    return new Kept.Key(key, await SetAside());
                }
                CryptographicOperations.ZeroMemory(opened);
                why = $"it opens to {opened.Length} bytes, not to a key";
            }
            else (damaged, why) = (error is InvalidData or InvalidParameter, $"the system's data protection will not open it: {new Win32Exception(error).Message}");
        }
        return new Kept.Refused(damaged, Hash(held), $"'{File}': {why}", await SetAside());
    }

    /// <summary>The new key's file put in place where none is; none where another keeper's landed first.</summary>
    async ValueTask<Kept?> Land((byte[] Key, byte[] Blob) made, CancellationToken ct)
    {
        byte[] record = [.. Marked, Version, .. made.Blob];
        await files.CreateFolderAsync(folder);
        if (!await files.CreateWholeAsync(File, record, ct)) return null;
        var key = new SealKey(made.Key);
        known = new(record, key);
        return new Kept.Key(key, await SetAside());
    }

    /// <summary>A new key and its blob, the blob opened again to the same key; or why there is none.</summary>
    static (byte[] Key, byte[] Blob)? Made(out Kept.Unavailable? why)
    {
        var key = RandomNumberGenerator.GetBytes(Sealing.KeySize);
        var blob = Crypt(key, protect: true, out var error);
        var again = blob is null ? null : Crypt(blob, protect: false, out error);
        var same = again is not null && again.AsSpan().SequenceEqual(key);
        if (again is not null) CryptographicOperations.ZeroMemory(again);
        why = same ? null : new($"the system's data protection {(blob is null ? "would not seal a key" : "would not open a key it had just sealed")}: {new Win32Exception(error).Message}");
        if (same) return (key, blob!);
        CryptographicOperations.ZeroMemory(key);
        return null;
    }

    /// <summary>What the owner is shown of a key file, and what a replace takes: the first 16 bytes of its SHA-256.</summary>
    static string Hash(byte[] held) => Convert.ToHexStringLower(SHA256.HashData(held), 0, Hashed);

    /// <summary>The keys set aside in the folder, by name; none where it may not be listed, which hides nothing of the key.</summary>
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
