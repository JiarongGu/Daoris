using System.ComponentModel;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>Called directly, as .NET's shared framework has no call for DPAPI (`ProtectedData` is a package); no entropy, which would sit beside the blob and protect nothing.</summary>
public sealed class SystemSeal : ISeal
{
    const int InvalidData = 13, UiForbidden = 0x1;
    const byte Format = 1, Dpapi = 1;

    public byte[] Seal(ReadOnlySpan<byte> plain)
    {
        var data = plain.ToArray();
        try
        {
            var blob = Crypt(data, protect: true, out var why, out _) ?? throw new CryptographicException(why);
            return [Format, Dpapi, .. blob];
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    public Opened Open(ReadOnlySpan<byte> sealedValue)
    {
        if (sealedValue.Length < 2 || sealedValue[0] != Format || sealedValue[1] != Dpapi) return new Opened.Damaged("not a value this system sealed");
        var plain = Crypt(sealedValue[2..].ToArray(), protect: false, out var why, out var error);
        if (plain is not null) return new Opened.Value(plain);
        return error is InvalidData or Native.InvalidParameter ? new Opened.Damaged(why) : new Opened.NotHere(why);
    }

    static byte[]? Crypt(byte[] data, bool protect, out string why, out int error)
    {
        (why, error) = ("", 0);
        var input = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(Math.Max(data.Length, 1)) };
        try
        {
            Marshal.Copy(data, 0, input.Data, data.Length);
            if (!(protect ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output)))
            {
                error = Marshal.GetLastPInvokeError();
                why = $"DPAPI: {new Win32Exception(error).Message}";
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

    /// <summary>Zeroed first: one side of each call holds the plain key.</summary>
    static IntPtr Cleared(Blob blob)
    {
        Marshal.Copy(new byte[blob.Size], 0, blob.Data, blob.Size);
        return blob.Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref Blob dataIn, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(ref Blob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
}
