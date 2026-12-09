using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>The keyring's system slot on Windows (<see cref="ISystemSlot"/>): the bytes in a blob the system's data
/// protection seals for this user (DPAPI), its prompt forbidden. ERROR_INVALID_DATA and ERROR_INVALID_PARAMETER, what a
/// damaged or cut blob gave (design 56's spike-7), say waiting will not help; every other refusal (another user's blob,
/// another machine's, a reset password's: NTE_BAD_KEY_STATE) may open yet. It is called directly, as .NET's shared
/// framework has no call for it (`ProtectedData` is a package of its own), with no entropy, which would sit beside the
/// blob and protect nothing.</summary>
public sealed class Dpapi : ISystemSlot
{
    const int InvalidData = 13, InvalidParameter = 87, UiForbidden = 0x1;

    public byte[]? Seal(byte[] plain, out string why) => Crypt(plain, protect: true, out why, out _);

    public byte[]? Open(byte[] blob, out bool damaged, out string why)
    {
        var opened = Crypt(blob, protect: false, out why, out var error);
        damaged = error is InvalidData or InvalidParameter;
        return opened;
    }

    /// <summary>The data sealed or opened for this user, or none with the system's error.</summary>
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

    /// <summary>The buffer's memory, its bytes zeroed first: one side of each call holds the plain key.</summary>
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
