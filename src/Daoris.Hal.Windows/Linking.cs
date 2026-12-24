using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Hal.Windows;

/// <summary>A junction, which no .NET call makes. Unlike a symbolic link it asks for no right, and WSL reads it as a link to where it mounts the drive.</summary>
static class Linking
{
    /// <summary>The folder is named by where it really is, on a drive of this machine: no junction leads to a share.</summary>
    public static void Make(FilePath path, FilePath folder)
    {
        var native = SystemFiles.Native(path);
        if (!CreateDirectoryW(native, IntPtr.Zero)) throw Failure(path, Marshal.GetLastPInvokeError());
        try
        {
            Close(native);
            Lead(path, native, SystemFiles.Native(folder)[4..]);
        }
        catch (Exception e)
        {
            Unlinking.Entry(native, ignoreReadOnly: false, folder: true);
            if (e is FileFault) throw;
            throw Refusal(e) ? Fault(path, e) : new FileFault(FileFaultKind.Other, path, $"'{path}' cannot be a link: {e.Message}", e);
        }
    }

    /// <summary>As Windows closes its own old names (`C:\Documents and Settings`): nobody lists the junction, and a path through it goes on. A program that
    /// takes it for a plain folder, as robocopy does, would otherwise copy what is behind it, or empty that. Done while it still is a plain folder, since
    /// this call names it by its path.</summary>
    static void Close(string native)
    {
        Debug.Assert(OperatingSystem.IsWindows());   // what the analyzer asks of these calls
        var link = new DirectoryInfo(native);
        var rules = link.GetAccessControl(AccessControlSections.Access);
        rules.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.ListDirectory, AccessControlType.Deny));
        link.SetAccessControl(rules);
    }

    // REPARSE_DATA_BUFFER of a mount point: the tag, the length of what follows the first eight bytes, then where in the text the name the system
    // follows and the name it shows lie, in bytes, and both, each with its ending zero.
    static void Lead(FilePath path, string native, string folder)
    {
        var (follows, shows) = (Encoding.Unicode.GetBytes(@"\??\" + folder), Encoding.Unicode.GetBytes(folder));
        const int head = 8, names = 8, zero = sizeof(char);
        var data = new byte[head + names + follows.Length + zero + shows.Length + zero];
        BitConverter.TryWriteBytes(data, MountPoint);
        ushort[] lengths = [(ushort)(data.Length - head), 0, 0, (ushort)follows.Length, (ushort)(follows.Length + zero), (ushort)shows.Length];
        Buffer.BlockCopy(lengths, 0, data, sizeof(uint), lengths.Length * sizeof(ushort));
        follows.CopyTo(data, head + names);
        shows.CopyTo(data, head + names + follows.Length + zero);
        using var link = CreateFileW(native, GenericWrite, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        if (link.IsInvalid || !DeviceIoControl(link, SetReparsePoint, data, data.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
            throw Failure(path, Marshal.GetLastPInvokeError());
    }

    const uint MountPoint = 0xA0000003, SetReparsePoint = 0x000900A4;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateDirectoryW(string name, IntPtr security);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle file, uint code, byte[] given, int size, IntPtr answer, int room, out int written, IntPtr overlapped);
}
