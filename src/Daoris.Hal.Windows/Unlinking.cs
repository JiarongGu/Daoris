using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Hal.Windows;

static class Unlinking
{
    /// <summary>Zero once the tree is gone, else the first refusal that tells why; a root that is no folder now is <see cref="Changed"/> and stays.</summary>
    public static int Pass(string tree, CancellationToken ct = default, Action<string>? listedFolder = null, string? identity = null)
    {
        ct.ThrowIfCancellationRequested();   // before the root, which a link as itself would lose at once
        var cause = 0;
        var walking = new Stack<(SafeFileHandle Folder, Queue<(string Name, FileAttributes Attributes)> Left)>();
        var root = CreateFileW(tree, Listing, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        using (root)
        {
            if (root.IsInvalid) Note(Marshal.GetLastPInvokeError());
            else if (identity is not null && SystemFiles.EntryId(root) != identity) return Changed;
            else if (Kind(root, out _) is { } kind && !kind.Attributes.HasFlag(FileAttributes.Directory)) return Changed;
            else Visit(root);
            try
            {
                while (walking.TryPeek(out var level))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!level.Left.TryDequeue(out var next))
                    {
                        walking.Pop();
                        Finish(level.Folder);
                        continue;
                    }
                    var listed = next.Attributes.HasFlag(FileAttributes.Directory);
                    var entry = Relative(level.Folder, next.Name, listed ? Listing : Leaf, out var error);
                    if (error == AccessDenied && listed && next.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        // A link can refuse to be listed, as this system's own and Daoris's do. It goes as itself, which asks for no listing.
                        entry.Dispose();
                        entry = Relative(level.Folder, next.Name, Leaf, out error);
                    }
                    if (error != 0)
                    {
                        entry.Dispose();
                        Note(error);
                    }
                    else if (listed) Visit(entry, next.Name);
                    else   // one listed as a file is never walked, whatever it has become
                        using (entry) Note(Unlink(entry, ignoreReadOnly: true));
                }
            }
            finally
            {
                foreach (var (folder, _) in walking) folder.Dispose();
            }
        }
        // a link that points nowhere is still there
        try { return AttributesOf(tree) is not null ? cause != 0 ? cause : DirNotEmpty : 0; }
        catch (Exception e) when (Refusal(e)) { return e.HResult & 0xFFFF; }

        void Note(int error)
        {
            if (cause == 0 && error is not (0 or NotFound or PathNotFound or DirNotEmpty)) cause = error;
        }

        void Visit(SafeFileHandle folder, string? name = null)
        {
            if (!Walkable(folder, Note)) { Finish(folder); return; }
            walking.Push((folder, new Queue<(string, FileAttributes)>(Names(folder, Note))));
            if (name is not null) listedFolder?.Invoke(name);
        }

        void Finish(SafeFileHandle folder)
        {
            using (var deleting = Again(folder, Leaf, out var error)) Note(error != 0 ? error : Unlink(deleting, ignoreReadOnly: true));
            if (folder != root) folder.Dispose();
        }
    }

    public const int Changed = -1;

    public static int Entry(string entry, bool ignoreReadOnly, bool folder)
    {
        using var handle = CreateFileW(entry, Leaf, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) return Marshal.GetLastPInvokeError() is var refused and not (NotFound or PathNotFound) ? refused : 0;
        if (Kind(handle, out _) is { } kind && kind.Attributes.HasFlag(FileAttributes.Directory) != folder) return Changed;
        return Unlink(handle, ignoreReadOnly);
    }

    /// <summary>The plain delete: the name waits for every other handle to close.</summary>
    public static int Delete(SafeFileHandle handle) => Disposition(handle, FileDispositionInfo, DispositionDelete);

    static int Disposition(SafeFileHandle handle, int infoClass, int flags)
    {
        var info = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(info, flags);
            return SetFileInformationByHandle(handle, infoClass, info, sizeof(int)) ? 0 : Marshal.GetLastPInvokeError();
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    /// <summary>A volume without POSIX deletes gets the plain delete, a read-only flag cleared first only where no other name may share the file.</summary>
    static int Unlink(SafeFileHandle handle, bool ignoreReadOnly)
    {
        var error = Disposition(handle, FileDispositionInfoEx, DispositionDelete | DispositionPosix | (ignoreReadOnly ? DispositionIgnoreReadOnly : 0));
        if (error is not (InvalidParameter or NotSupported or InvalidFunction)) return error;
        if (ignoreReadOnly && Writable(handle) is var refused and not 0) return refused;
        return Disposition(handle, FileDispositionInfo, DispositionDelete);
    }

    /// <summary>ReOpenFile cannot reopen a folder: an empty name relative to the handle does.</summary>
    static SafeFileHandle Again(SafeFileHandle handle, uint access, out int error) => Relative(handle, "", access, out error);

    static bool Walkable(SafeFileHandle handle, Action<int> note)
    {
        if (Kind(handle, out var error) is not var (attributes, tag))
        {
            note(error);
            return false;
        }
        return attributes.HasFlag(FileAttributes.Directory) && !(attributes.HasFlag(FileAttributes.ReparsePoint) && (tag & NameSurrogate) != 0);
    }

    static (FileAttributes Attributes, uint Tag)? Kind(SafeFileHandle handle, out int error)
    {
        var info = Marshal.AllocHGlobal(2 * sizeof(uint));
        try
        {
            error = GetFileInformationByHandleEx(handle, FileAttributeTagInfo, info, 2 * sizeof(uint)) ? 0 : Marshal.GetLastPInvokeError();
            return error == 0 ? ((FileAttributes)Marshal.ReadInt32(info), (uint)Marshal.ReadInt32(info, sizeof(uint))) : null;
        }
        finally { Marshal.FreeHGlobal(info); }
    }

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
                // FILE_FULL_DIR_INFO: next offset at 0, attributes at 56, name length in bytes at 60, name at 68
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

    /// <summary>Asked again without OBJ_DONT_REPARSE where a system refuses it (invalid parameter); the entry is still opened as itself.</summary>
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
            error = status switch
            {
                0 => 0,
                DeletePending => SharingViolation,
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

    /// <summary>Refused where the file has another name, which may be outside the tree.</summary>
    static int Writable(SafeFileHandle handle)
    {
        const int size = 40, NumberOfLinks = 16, BasicAttributes = 32;
        var info = Marshal.AllocHGlobal(size);
        try
        {
            if (!GetFileInformationByHandleEx(handle, FileBasicInfo, info, size)) return Marshal.GetLastPInvokeError();
            var attributes = (FileAttributes)Marshal.ReadInt32(info, BasicAttributes);
            if (!attributes.HasFlag(FileAttributes.ReadOnly)) return 0;
            if (!GetFileInformationByHandleEx(handle, FileStandardInfo, info, 24)) return Marshal.GetLastPInvokeError();
            if (Marshal.ReadInt32(info, NumberOfLinks) > 1) return AccessDenied;
            using var writing = Again(handle, WriteAttributes, out var refused);
            if (refused != 0) return refused;
            if (!GetFileInformationByHandleEx(writing, FileBasicInfo, info, size)) return Marshal.GetLastPInvokeError();
            // a zero time is left as it is
            for (var time = 0; time < BasicAttributes; time += sizeof(long)) Marshal.WriteInt64(info, time, 0);
            var writable = attributes & ~FileAttributes.ReadOnly;
            Marshal.WriteInt32(info, BasicAttributes, (int)(writable == 0 ? FileAttributes.Normal : writable));
            return SetFileInformationByHandle(writing, FileBasicInfo, info, size) ? 0 : Marshal.GetLastPInvokeError();
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    const uint Leaf = 0x00010000 | 0x00100000 | 0x80;   // DELETE, SYNCHRONIZE, FILE_READ_ATTRIBUTES: what a delete needs
    const uint Listing = 0x00100000 | 0x80 | 0x1;   // SYNCHRONIZE, FILE_READ_ATTRIBUTES, FILE_LIST_DIRECTORY: shared by a program working in it
    const uint WriteAttributes = 0x00100000 | 0x80 | 0x100;   // and FILE_WRITE_ATTRIBUTES, for the fallback alone
    const uint OpenExisting = 1, OpenAsItself = 0x00200000 | 0x00000020 | 0x00004000;   // FILE_OPEN; FILE_OPEN_REPARSE_POINT, FILE_SYNCHRONOUS_IO_NONALERT, FILE_OPEN_FOR_BACKUP_INTENT
    const uint DontReparse = 0x1000, NameSurrogate = 0x20000000;
    const int InvalidParameterStatus = unchecked((int)0xC000000D), NoMoreFiles = 18, DirNotEmpty = 145;
    const int FileDispositionInfo = 4, FileAttributeTagInfo = 9, FullDirectoryInfo = 14, FullDirectoryRestartInfo = 15, FileDispositionInfoEx = 21;
    const int DispositionDelete = 0x1, DispositionPosix = 0x2, DispositionIgnoreReadOnly = 0x10;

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

    [DllImport("ntdll.dll")]
    static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes, out IoStatus status, IntPtr allocationSize,
        uint fileAttributes, FileShare share, uint disposition, uint options, IntPtr extendedAttributes, uint extendedLength);

    [DllImport("ntdll.dll")]
    static extern uint RtlNtStatusToDosError(int status);
}
