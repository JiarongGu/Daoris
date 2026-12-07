using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Daoris.Kernel;

/// <summary>Daoris's own store of confidential values (a key the owner pasted): one `<name>.sealed` file a value, in a folder of Daoris's that no agent is handed, its bytes
/// sealed to the current user by Windows's data protection (DPAPI, `CryptProtectData`), so no file holds a value in clear. Read only by the code that authenticates, and by
/// the seal, which searches what an agent says for every value held here. The system layer's secrets facet (design 44) takes it over when it is born. Elsewhere than Windows
/// it keeps nothing and says so: a key waits for that system's keychain.</summary>
public sealed class SecretStore(string folder)
{
    readonly object gate = new();
    Dictionary<string, string>? held;   // under `gate`: every value, read once from the folder

    public void Put(string name, string value)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Daoris keeps a confidential value only under Windows's data protection on this build; this system's keychain is not wired yet");
        lock (gate)
        {
            Directory.CreateDirectory(folder);
            var temp = Path.Combine(folder, $"{name}.{Guid.NewGuid():N}.tmp");
            File.WriteAllBytes(temp, Crypt(Encoding.UTF8.GetBytes(value), protect: true));
            File.Move(temp, PathOf(name), overwrite: true);
            Held()[name] = value;
        }
    }

    public string? Get(string name)
    {
        lock (gate) return Held().GetValueOrDefault(name);
    }

    public void Remove(string name)
    {
        lock (gate)
        {
            if (File.Exists(PathOf(name))) File.Delete(PathOf(name));
            Held().Remove(name);
        }
    }

    /// <summary>Every value held, for the seal's search.</summary>
    public IReadOnlyList<string> Values()
    {
        lock (gate) return [.. Held().Values];
    }

    string PathOf(string name) => Path.Combine(folder, $"{name}.sealed");

    Dictionary<string, string> Held()
    {
        if (held is not null) return held;
        held = [];
        if (OperatingSystem.IsWindows() && Directory.Exists(folder))
            foreach (var file in Directory.GetFiles(folder, "*.sealed"))
            {
                try { held[Path.GetFileNameWithoutExtension(file)] = Encoding.UTF8.GetString(Crypt(File.ReadAllBytes(file), protect: false)); }
                catch (Win32Exception) { }   // sealed for another user or machine: not this user's to read
            }
        return held;
    }

    static byte[] Crypt(byte[] data, bool protect)
    {
        var input = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(data.Length) };
        try
        {
            Marshal.Copy(data, 0, input.Data, data.Length);
            if (!(protect ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output)))
                throw new Win32Exception(Marshal.GetLastWin32Error());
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
