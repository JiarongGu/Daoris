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
    /// <summary>One pass over a tree, what a folder holds before the folder, walked with a stack of its own (each folder
    /// open with the names still to take, as Rust's remove_dir_all_iterative), so a tree of any depth costs no frame a
    /// level. A folder is opened to list it and delete it at once; one a program works in shares no delete, so it is opened
    /// to list alone, emptied, and opened again by its name in its own folder's handle to be deleted at the end. Zero once
    /// the tree is gone, else the first refusal that tells why (a hold, a denial), before the folders it left not empty; an
    /// entry gone meanwhile is gone.</summary>
    public static int Pass(string tree)
    {
        var cause = 0;
        var walking = new Stack<Level>();
        var root = Open(() => ByPath(tree, Listing | Delete), () => ByPath(tree, Listing), out var rootDeletes, out var rootError);
        using (root)
        {
            if (rootError != 0) Note(rootError);
            else Visit(new Level(root, rootDeletes, null, tree, []));
            while (walking.TryPeek(out var level))
            {
                if (!level.Left.TryDequeue(out var next))
                {
                    walking.Pop();
                    Finish(level);
                    continue;
                }
                var listed = next.Attributes.HasFlag(FileAttributes.Directory);
                var entry = listed
                    ? Open(() => Within(level.Folder, next.Name, Listing | Delete), () => Within(level.Folder, next.Name, Listing), out var deletes, out var error)
                    : Open(() => Within(level.Folder, next.Name, Leaf), null, out deletes, out error);
                if (error != 0)
                {
                    entry.Dispose();
                    Note(error);
                }
                else if (listed) Visit(new Level(entry, deletes, level.Folder, next.Name, []));
                else   // one listed as a file is never walked, whatever it has become
                    using (entry) Note(Unlink(entry, ignoreReadOnly: true));
            }
        }
        return Remains(tree) ? cause != 0 ? cause : DirNotEmpty : 0;

        void Note(int error)
        {
            if (cause == 0 && error is not (0 or NotFound or PathNotFound or DirNotEmpty)) cause = error;
        }

        // A folder to walk goes on the stack with its names; anything else (a link) is unlinked as itself at once.
        void Visit(Level level)
        {
            if (Walkable(level.Folder, Note)) walking.Push(level with { Left = new Queue<(string, FileAttributes)>(Names(level.Folder, Note)) });
            else Finish(level);
        }

        // The folder, emptied or a link, unlinked: by its own handle, or opened again by its name to take the delete right
        // a program working in it held back (by path for the tree's own folder, which the caller named).
        void Finish(Level level)
        {
            if (level.Deletes) Note(Unlink(level.Folder, ignoreReadOnly: true));
            else
            {
                var (deleting, error) = level.Parent is { } parent ? Within(parent, level.Name, Leaf) : ByPath(level.Name, Leaf);
                using (deleting) Note(error != 0 ? error : Unlink(deleting, ignoreReadOnly: true));
            }
            if (level.Parent is not null) level.Folder.Dispose();   // the tree's own folder is the pass's to close
        }
    }

    /// <summary>A folder being emptied: its handle, whether it took the delete right, the folder holding it (none for the
    /// tree's own) and its name there, and the names still to take.</summary>
    sealed record Level(SafeFileHandle Folder, bool Deletes, SafeFileHandle? Parent, string Name, Queue<(string Name, FileAttributes Attributes)> Left);

    /// <summary>An entry opened with the delete right, or, when a holder shares none (a program working in a folder), without
    /// it as the fallback asks; whether it took the right, and the system's error.</summary>
    static SafeFileHandle Open(Func<(SafeFileHandle, int)> withDelete, Func<(SafeFileHandle, int)>? without, out bool deletes, out int error)
    {
        var (handle, refused) = withDelete();
        (deletes, error) = (true, refused);
        if (error is not (SharingViolation or AccessDenied) || without is null) return handle;
        handle.Dispose();
        (handle, error) = without();
        deletes = false;
        return handle;
    }

    /// <summary>The tree's own folder, by the path the caller named, as itself.</summary>
    static (SafeFileHandle, int) ByPath(string path, uint access)
    {
        var handle = CreateFileW(path, access, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        return (handle, handle.IsInvalid ? Marshal.GetLastPInvokeError() : 0);
    }

    static (SafeFileHandle, int) Within(SafeFileHandle folder, string name, uint access) => (Relative(folder, name, access, out var error), error);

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

    /// <summary>By a handle holding the delete right, with POSIX semantics, and the read-only flag ignored when asked. A
    /// volume without them (FAT, some redirectors) gets the plain delete, the entry's read-only cleared first by its handle
    /// when asked, unless another name outside may share the file: then it is refused, its flag left as it was.</summary>
    static int Unlink(SafeFileHandle handle, bool ignoreReadOnly)
    {
        var error = Disposition(handle, FileDispositionInfoEx, DispositionDelete | DispositionPosix | (ignoreReadOnly ? DispositionIgnoreReadOnly : 0));
        if (error is not (InvalidParameter or NotSupported or InvalidFunction)) return error;
        if (ignoreReadOnly && Writable(handle) is var refused and not 0) return refused;
        return Disposition(handle, FileDispositionInfo, DispositionDelete);
    }

    /// <summary>The same file opened again with other rights, as itself: no path is looked up (a folder cannot be).</summary>
    static SafeFileHandle Again(SafeFileHandle handle, uint access) => ReOpenFile(handle, access, Everything, OpenReparsePoint | BackupSemantics);

    /// <summary>Whether what the handle opened is a folder to walk: a folder, unless it is a link (a name surrogate). A
    /// handle the system will not tell about is left unwalked, its refusal noted.</summary>
    static bool Walkable(SafeFileHandle handle, Action<int> note)
    {
        var info = Marshal.AllocHGlobal(2 * sizeof(uint));
        try
        {
            if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfo, info, 2 * sizeof(uint)))
            {
                note(Marshal.GetLastPInvokeError());
                return false;
            }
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
            error = status switch   // a failed open leaves an invalid handle, its error in the status
            {
                0 => 0,
                DeletePendingStatus => SharingViolation,   // another's delete waits on a holder: a hold, as it is
                _ => (int)RtlNtStatusToDosError(status),
            };
            return handle;
        }
        finally
        {
            if (holding) folder.DangerousRelease();
            Marshal.FreeHGlobal(named);
            Marshal.FreeHGlobal(text);
        }
    }

    /// <summary>The entry's read-only flag cleared by its handle, which takes the right to write attributes only now
    /// (FILE_BASIC_INFO: four times left as they are, then the attributes); refused when the file has another name
    /// (FILE_STANDARD_INFO's link count), which may be outside the tree. Zero, or the refusal.</summary>
    static int Writable(SafeFileHandle handle)
    {
        const int size = 40;
        var info = Marshal.AllocHGlobal(size);
        try
        {
            if (!GetFileInformationByHandleEx(handle, FileBasicInfo, info, size)) return Marshal.GetLastPInvokeError();
            var attributes = (FileAttributes)Marshal.ReadInt32(info, 32);
            if (!attributes.HasFlag(FileAttributes.ReadOnly)) return 0;
            if (!GetFileInformationByHandleEx(handle, FileStandardInfo, info, 24)) return Marshal.GetLastPInvokeError();
            if (Marshal.ReadInt32(info, 16) > 1) return AccessDenied;   // FILE_STANDARD_INFO's NumberOfLinks
            using var writing = Again(handle, WriteAttributes);
            if (writing.IsInvalid) return Marshal.GetLastPInvokeError();
            if (!GetFileInformationByHandleEx(writing, FileBasicInfo, info, size)) return Marshal.GetLastPInvokeError();
            for (var time = 0; time < 32; time += sizeof(long)) Marshal.WriteInt64(info, time, 0);
            var writable = attributes & ~FileAttributes.ReadOnly;
            Marshal.WriteInt32(info, 32, (int)(writable == 0 ? FileAttributes.Normal : writable));
            return SetFileInformationByHandle(writing, FileBasicInfo, info, size) ? 0 : Marshal.GetLastPInvokeError();
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    const FileShare Everything = FileShare.ReadWrite | FileShare.Delete;
    const uint Delete = 0x00010000;
    const uint Leaf = Delete | 0x00100000 | 0x80;   // DELETE, SYNCHRONIZE, FILE_READ_ATTRIBUTES: what a delete needs
    const uint Listing = 0x00100000 | 0x80 | 0x1;   // SYNCHRONIZE, FILE_READ_ATTRIBUTES, FILE_LIST_DIRECTORY: shared by a program working in it
    const uint WriteAttributes = 0x00100000 | 0x80 | 0x100;   // and FILE_WRITE_ATTRIBUTES, for the fallback alone
    const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    const uint OpenExisting = 1, OpenAsItself = 0x00200000 | 0x00000020 | 0x00004000;   // FILE_OPEN; FILE_OPEN_REPARSE_POINT, FILE_SYNCHRONOUS_IO_NONALERT, FILE_OPEN_FOR_BACKUP_INTENT
    const uint DontReparse = 0x1000, NameSurrogate = 0x20000000;
    const int InvalidParameterStatus = unchecked((int)0xC000000D), DeletePendingStatus = unchecked((int)0xC0000056);
    const int FileBasicInfo = 0, FileStandardInfo = 1, FileDispositionInfo = 4, FileAttributeTagInfo = 9, FullDirectoryInfo = 14, FullDirectoryRestartInfo = 15, FileDispositionInfoEx = 21;
    const int DispositionDelete = 0x1, DispositionPosix = 0x2, DispositionIgnoreReadOnly = 0x10;
    const int InvalidFunction = 1, NotFound = 2, PathNotFound = 3, AccessDenied = 5, NoMoreFiles = 18, SharingViolation = 32, NotSupported = 50, InvalidParameter = 87, DirNotEmpty = 145;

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
    static extern SafeFileHandle ReOpenFile(SafeFileHandle original, uint access, FileShare share, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    [DllImport("ntdll.dll")]
    static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes, out IoStatus status, IntPtr allocationSize,
        uint fileAttributes, FileShare share, uint disposition, uint options, IntPtr extendedAttributes, uint extendedLength);

    [DllImport("ntdll.dll")]
    static extern uint RtlNtStatusToDosError(int status);
}
