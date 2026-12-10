using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>The system's calls, codes and flags more than one part of the Windows implementation takes, declared once, and
/// the one way a refusal of the system's becomes what the files contract throws. A call one part alone takes stays beside
/// that part.</summary>
static class Native
{
    /// <summary>What every handle of Daoris's own shares with others unless it says otherwise: reading, writing, deleting.</summary>
    public const FileShare Everything = FileShare.ReadWrite | FileShare.Delete;

    public const int InvalidFunction = 1, NotFound = 2, PathNotFound = 3, AccessDenied = 5, NotSameDevice = 17, NoMoreFiles = 18,
        SharingViolation = 32, NotSupported = 50, InvalidParameter = 87, DirNotEmpty = 145, AlreadyExists = 183;

    /// <summary>STATUS_DELETE_PENDING: an entry deleted whose name waits for another handle to close, told as a denial.</summary>
    public const int DeletePending = unchecked((int)0xC0000056);

    public const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, DeleteAccess = 0x00010000;   // DELETE lets a handle rename or remove its own file
    public const uint BackupSemantics = 0x02000000;   // opens a folder as well as a file
    public const uint OpenReparsePoint = 0x00200000;   // opens a link itself, not what it points to

    /// <summary>What the files contract throws for the system's refusal of the place.</summary>
    public static Exception Failure(FilePath path, int error) => error switch
    {
        NotFound => new FileNotFoundException($"'{path}' is not there", path.Text),
        PathNotFound => new DirectoryNotFoundException($"'{path.Parent}' is not a folder"),
        AccessDenied => new UnauthorizedAccessException($"'{path}' is refused to Daoris (read-only, or not open to it)", new Win32Exception(error)),
        NotSameDevice => new IOException($"'{path}' is on another volume: a move is one step on one volume", new Win32Exception(error)),
        _ => new IOException($"'{path}': {new Win32Exception(error).Message}", new Win32Exception(error)),
    };

    /// <summary>What is at the place, keeping every error but absence (`File.Exists` would read a denied lookup as absent).</summary>
    public static FileAttributes? AttributesOf(string native)
    {
        try { return File.GetAttributes(native); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, IntPtr info, uint size);
}
