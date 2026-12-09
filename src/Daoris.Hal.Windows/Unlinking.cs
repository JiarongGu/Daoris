using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>Removing entries as Rust's remove_dir_all does on Windows, rewritten for CVE-2022-21658: each folder is opened
/// once, its entries are listed by its handle and opened relative to it (`NtCreateFile`), never by a path looked up again,
/// so a folder swapped for a link meanwhile leads nowhere outside the tree. What a handle opened is judged on that handle:
/// a link (a name surrogate: a junction, a symbolic link) goes alone, never walked into; a reparse folder of another kind
/// (a cloud placeholder) is walked as a folder. Each entry goes by its own handle with POSIX semantics, so its name goes at
/// once though a reader sharing deletion holds it, and a tree's read-only entries go by ignoring the flag rather than
/// clearing it, so no file's attributes change, not even one hard-linked from outside.</summary>
static class Unlinking
{
    /// <summary>One pass over a tree, what a folder holds before the folder. Zero once the tree is gone, else the first
    /// refusal that tells why (a hold, a denial), before the folders it left not empty; an entry gone meanwhile is gone.</summary>
    public static int Pass(string tree)
    {
        var cause = 0;
        using (var root = CreateFileW(tree, Walking, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint | BackupSemantics, IntPtr.Zero))
            if (root.IsInvalid) Note(Marshal.GetLastPInvokeError());
            else Take(root, listable: true);
        return Remains(tree) ? cause != 0 ? cause : DirNotEmpty : 0;

        void Note(int error)
        {
            if (cause == 0 && error is not (0 or NotFound or PathNotFound or DirNotEmpty)) cause = error;
        }

        void Take(SafeFileHandle entry, bool listable)
        {
            if (listable && Walkable(entry))
                foreach (var (name, attributes) in Names(entry, Note))
                {
                    var folder = attributes.HasFlag(FileAttributes.Directory);
                    using var inner = Relative(entry, name, folder ? Walking : Leaf, out var error);
                    if (error != 0) Note(error);
                    else Take(inner, folder);   // one listed as a file is never walked, whatever it has become
                }
            Note(Unlink(entry, ignoreReadOnly: true));
        }
    }

    /// <summary>Whether anything is at the path, a link that points nowhere included.</summary>
    static bool Remains(string path)
    {
        try
        {
            File.GetAttributes(path);
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    /// <summary>One entry, by a handle opened on itself (a link as the link); its read-only flag ignored only when asked.</summary>
    public static int Entry(string entry, bool ignoreReadOnly)
    {
        using var handle = CreateFileW(entry, Leaf, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) return Marshal.GetLastPInvokeError() is var refused and not (NotFound or PathNotFound) ? refused : 0;
        return Unlink(handle, ignoreReadOnly);
    }

    /// <summary>Marks the handle's entry to go, by the disposition class and flags given; zero, or the system's error.</summary>
    public static int Disposition(SafeFileHandle handle, int infoClass, int flags)
    {
        var info = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(info, flags);
            return SetFileInformationByHandle(handle, infoClass, info, sizeof(int)) ? 0 : Marshal.GetLastPInvokeError();
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    /// <summary>With POSIX semantics, and the read-only flag ignored when asked. A volume without them (FAT, some
    /// redirectors) gets the plain delete, the entry's read-only cleared first by its handle when asked.</summary>
    static int Unlink(SafeFileHandle handle, bool ignoreReadOnly)
    {
        var error = Disposition(handle, FileDispositionInfoEx, DispositionDelete | DispositionPosix | (ignoreReadOnly ? DispositionIgnoreReadOnly : 0));
        if (error is not (InvalidParameter or NotSupported or InvalidFunction)) return error;
        if (ignoreReadOnly) Writable(handle);
        return Disposition(handle, FileDispositionInfo, DispositionDelete);
    }

    /// <summary>Whether what the handle opened is a folder to walk: a folder, unless it is a link (a name surrogate).</summary>
    static bool Walkable(SafeFileHandle handle)
    {
        var info = Marshal.AllocHGlobal(2 * sizeof(uint));
        try
        {
            if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfo, info, 2 * sizeof(uint))) return false;
            var attributes = (FileAttributes)Marshal.ReadInt32(info);
            var tag = (uint)Marshal.ReadInt32(info, sizeof(uint));
            return attributes.HasFlag(FileAttributes.Directory) && !(attributes.HasFlag(FileAttributes.ReparsePoint) && (tag & NameSurrogate) != 0);
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    /// <summary>The folder's entries as its handle lists them, `.` and `..` aside, with the attributes the listing gives.</summary>
    static List<(string Name, FileAttributes Attributes)> Names(SafeFileHandle folder, Action<int> note)
    {
        const int size = 64 * 1024;
        var names = new List<(string, FileAttributes)>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            for (var infoClass = FullDirectoryRestartInfo; ; infoClass = FullDirectoryInfo)
            {
                if (!GetFileInformationByHandleEx(folder, infoClass, buffer, size))
                {
                    if (Marshal.GetLastPInvokeError() is var error and not NoMoreFiles) note(error);
                    return names;
                }
                // FILE_FULL_DIR_INFO: the next entry's offset at 0, the attributes at 56, the name's length in bytes at 60, the name at 68.
                for (var at = 0; ; )
                {
                    var name = Marshal.PtrToStringUni(buffer + at + 68, Marshal.ReadInt32(buffer, at + 60) / sizeof(char));
                    if (name is not ("." or "..")) names.Add((name, (FileAttributes)Marshal.ReadInt32(buffer, at + 56)));
                    var next = Marshal.ReadInt32(buffer, at);
                    if (next == 0) break;
                    at += next;
                }
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>The folder's entry of that name, opened relative to the folder's handle and as itself, with no reparse on
    /// the way (a system without OBJ_DONT_REPARSE is asked again without it: the entry is still opened as itself).</summary>
    static SafeFileHandle Relative(SafeFileHandle folder, string name, uint access, out int error)
    {
        var text = Marshal.StringToHGlobalUni(name);
        var named = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
        var holding = false;
        try
        {
            folder.DangerousAddRef(ref holding);
            Marshal.StructureToPtr(new UnicodeString { Length = (ushort)(name.Length * sizeof(char)), MaximumLength = (ushort)(name.Length * sizeof(char)), Buffer = text }, named, false);
            var attributes = new ObjectAttributes { Length = Marshal.SizeOf<ObjectAttributes>(), RootDirectory = folder.DangerousGetHandle(), ObjectName = named, Attributes = DontReparse };
            var status = NtCreateFile(out var handle, access, ref attributes, out _, IntPtr.Zero, 0, Everything, OpenExisting, OpenAsItself, IntPtr.Zero, 0);
            if (status == InvalidParameterStatus)
            {
                handle.Dispose();
                attributes.Attributes = 0;
                status = NtCreateFile(out handle, access, ref attributes, out _, IntPtr.Zero, 0, Everything, OpenExisting, OpenAsItself, IntPtr.Zero, 0);
            }
            error = status == 0 ? 0 : (int)RtlNtStatusToDosError(status);
            return handle;
        }
        finally
        {
            if (holding) folder.DangerousRelease();
            Marshal.FreeHGlobal(named);
            Marshal.FreeHGlobal(text);
        }
    }

    /// <summary>The entry's read-only flag cleared by its handle (FILE_BASIC_INFO: four times left as they are, then the attributes).</summary>
    static void Writable(SafeFileHandle handle)
    {
        const int size = 40;
        var info = Marshal.AllocHGlobal(size);
        try
        {
            if (!GetFileInformationByHandleEx(handle, FileBasicInfo, info, size)) return;
            var attributes = (FileAttributes)Marshal.ReadInt32(info, 32);
            if (!attributes.HasFlag(FileAttributes.ReadOnly)) return;
            for (var time = 0; time < 32; time += sizeof(long)) Marshal.WriteInt64(info, time, 0);
            var writable = attributes & ~FileAttributes.ReadOnly;
            Marshal.WriteInt32(info, 32, (int)(writable == 0 ? FileAttributes.Normal : writable));
            SetFileInformationByHandle(handle, FileBasicInfo, info, size);
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    const FileShare Everything = FileShare.ReadWrite | FileShare.Delete;
    const uint Leaf = 0x00010000 | 0x00100000 | 0x80 | 0x100;   // DELETE, SYNCHRONIZE, FILE_READ_ATTRIBUTES, FILE_WRITE_ATTRIBUTES
    const uint Walking = Leaf | 0x1;   // and FILE_LIST_DIRECTORY
    const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    const uint OpenExisting = 1, OpenAsItself = 0x00200000 | 0x00000020 | 0x00004000;   // FILE_OPEN; FILE_OPEN_REPARSE_POINT, FILE_SYNCHRONOUS_IO_NONALERT, FILE_OPEN_FOR_BACKUP_INTENT
    const uint DontReparse = 0x1000, NameSurrogate = 0x20000000;
    const int InvalidParameterStatus = unchecked((int)0xC000000D);
    const int FileBasicInfo = 0, FileDispositionInfo = 4, FileAttributeTagInfo = 9, FullDirectoryInfo = 14, FullDirectoryRestartInfo = 15, FileDispositionInfoEx = 21;
    const int DispositionDelete = 0x1, DispositionPosix = 0x2, DispositionIgnoreReadOnly = 0x10;
    const int InvalidFunction = 1, NotFound = 2, PathNotFound = 3, NoMoreFiles = 18, NotSupported = 50, InvalidParameter = 87, DirNotEmpty = 145;

    [StructLayout(LayoutKind.Sequential)]
    struct UnicodeString
    {
        public ushort Length, MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ObjectAttributes
    {
        public int Length;
        public IntPtr RootDirectory, ObjectName;
        public uint Attributes;
        public IntPtr SecurityDescriptor, SecurityQualityOfService;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IoStatus
    {
        public IntPtr Status, Information;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    [DllImport("ntdll.dll")]
    static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes, out IoStatus status, IntPtr allocationSize,
        uint fileAttributes, FileShare share, uint disposition, uint options, IntPtr extendedAttributes, uint extendedLength);

    [DllImport("ntdll.dll")]
    static extern uint RtlNtStatusToDosError(int status);
}
