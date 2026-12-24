using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

static class Native
{
    public const FileShare Everything = FileShare.ReadWrite | FileShare.Delete;

    public const int InvalidFunction = 1, NotFound = 2, PathNotFound = 3, AccessDenied = 5, SharingViolation = 32,
        NotSupported = 50, InvalidParameter = 87;

    /// <summary>STATUS_DELETE_PENDING: a deleted entry whose name waits for another handle to close; its DOS error is a denial.</summary>
    public const int DeletePending = unchecked((int)0xC0000056);

    public const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, DeleteAccess = 0x00010000;   // DELETE lets a handle rename or remove its own file
    public const uint BackupSemantics = 0x02000000;   // opens a folder as well as a file
    public const uint OpenReparsePoint = 0x00200000;   // opens a link itself, not what it points to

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

    /// <summary>The HResult's low word is the system's error.</summary>
    public static FileFault Fault(FilePath path, Exception e) => Failure(path, e.HResult & 0xFFFF, e);

    public static bool Refusal(Exception e) => e is (IOException or UnauthorizedAccessException) and not FileFault;

    /// <summary>Keeps every error but absence (`File.Exists` would read a denied lookup as absent).</summary>
    public static FileAttributes? AttributesOf(string native)
    {
        try { return File.GetAttributes(native); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool MoveFileExW(string from, string to, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    public const int FileBasicInfo = 0, FileStandardInfo = 1;

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    [StructLayout(LayoutKind.Sequential)]
    internal struct ByHandleFileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleFileInformation info);
}
