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

    public const int InvalidFunction = 1, NotFound = 2, PathNotFound = 3, AccessDenied = 5, SharingViolation = 32,
        NotSupported = 50, InvalidParameter = 87, NotAFolder = 267;

    /// <summary>STATUS_DELETE_PENDING: an entry deleted whose name waits for another handle to close, told as a denial.</summary>
    public const int DeletePending = unchecked((int)0xC0000056);

    public const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, DeleteAccess = 0x00010000;   // DELETE lets a handle rename or remove its own file
    public const uint BackupSemantics = 0x02000000;   // opens a folder as well as a file
    public const uint OpenReparsePoint = 0x00200000;   // opens a link itself, not what it points to

    /// <summary>The files contract's fault for the system's refusal of the place: the error's kind, the system's error (or the
    /// .NET exception that told it) inside.</summary>
    public static FileFault Failure(FilePath path, int error, Exception? inner = null)
    {
        inner ??= new Win32Exception(error);
        var (kind, what) = error switch
        {
            NotFound or PathNotFound => (FileFaultKind.NotFound, "is not there, or a folder on the way is not"),
            AccessDenied => (FileFaultKind.Denied, "is refused to Daoris (read-only, or not open to it)"),
            SharingViolation or 33 => (FileFaultKind.Busy, "is held by another program"),
            39 or 112 => (FileFaultKind.NoSpace, "has no room: the volume is full"),
            123 or 161 or 206 => (FileFaultKind.BadName, "is a name the system cannot hold"),
            80 or 145 or 183 => (FileFaultKind.Taken, "holds what this act cannot take"),
            _ => (FileFaultKind.Other, inner.Message),
        };
        return new FileFault(kind, path, $"'{path}' {what}", inner);
    }

    /// <summary>The fault of a refusal .NET told as an exception: its HResult's low word is the system's error.</summary>
    public static FileFault Fault(FilePath path, Exception e) => Failure(path, e.HResult & 0xFFFF, e);

    /// <summary>Whether .NET told a file refusal that is not yet a fault.</summary>
    public static bool Refusal(Exception e) => e is (IOException or UnauthorizedAccessException) and not FileFault;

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
