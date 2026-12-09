using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>The files contract over .NET's own file calls, with the system's where .NET has none: a rename by handle with
/// POSIX semantics, so a reader holding the old file never blocks a whole write or a move, and the true name
/// (`GetFinalPathNameByHandleW`). Every path goes to the system in its verbatim form (`\\?\`), so what the path value says
/// is what the system reads: no trailing dot or space trimmed, no length limit. Every open shares reading, writing and
/// deleting, so no reader or writer of Daoris's blocks another.</summary>
public sealed class SystemFiles(TimeProvider time) : IFiles
{
    const FileShare Everything = FileShare.ReadWrite | FileShare.Delete;

    /// <summary>The waits of an act another program's hold refuses for a moment (a scanner or an indexer looking at what was
    /// just written holds a file without sharing its deletion): a whole write's rename, a delete. Ten, doubling from 1 ms
    /// to 512 ms, about a second in all, then the refusal is told.</summary>
    static readonly TimeSpan[] HeldWaits = [.. Enumerable.Range(0, 10).Select(i => TimeSpan.FromMilliseconds(1 << i))];

    public SystemFiles() : this(TimeProvider.System) { }

    static string Native(FilePath path) => WindowsPaths.Verbatim(path);

    public async ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Stream stream;
        try { stream = OpenRead(path); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
        await using (stream)
        {
            var content = new MemoryStream();
            await stream.CopyToAsync(content, ct);
            return content.ToArray();
        }
    }

    public Stream OpenRead(FilePath path)
    {
        var native = Native(path);
        try { return new FileStream(native, FileMode.Open, FileAccess.Read, Everything, 4096, FileOptions.Asynchronous); }
        catch (UnauthorizedAccessException) when (AttributesOf(native) is { } a && a.HasFlag(FileAttributes.Directory)) { throw new IOException($"'{path}' is a folder"); }
    }

    public async ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var target = Native(path);
        var folder = Native(path.Parent ?? throw new IOException($"'{path}' is a root"));
        if (AttributesOf(target) is { } there && there.HasFlag(FileAttributes.Directory)) throw new IOException($"'{path}' is a folder");
        // A temp of this file goes only if it opens exclusively: a live writer's handle, whatever it shares, refuses that.
        if (AttributesOf(folder) is { } f && f.HasFlag(FileAttributes.Directory))
            foreach (var stale in Directory.EnumerateFiles(folder, $".{path.Name}.*.tmp"))
                if (TempNames.IsTempOf(Path.GetFileName(stale), path.Name))
                    using (var dead = CreateFileW(stale, DeleteAccess, FileShare.None, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero))
                        if (!dead.IsInvalid) Discard(dead);

        // One handle writes the temp, flushes it to the disk and renames itself over the file. It shares reading, so a reader
        // may open the file the moment it lands, and deleting, so the next writer's rename may replace it before it closes.
        var temp = folder + @"\" + TempNames.For(path.Name);
        var handle = CreateFileW(temp, GenericWrite | DeleteAccess, FileShare.Read | FileShare.Delete, IntPtr.Zero, FileMode.CreateNew, 0, IntPtr.Zero);
        if (handle.IsInvalid) throw Failure(path, Marshal.GetLastPInvokeError());
        using (handle)
        {
            try
            {
                await RandomAccess.WriteAsync(handle, content, 0, ct);
                if (!FlushFileBuffers(handle)) throw Failure(path, Marshal.GetLastPInvokeError());
                ct.ThrowIfCancellationRequested();   // the last moment a cancel still changes nothing: the rename publishes
                var error = await Patiently(() => Rename(handle, target), refused => Passing(refused, target), ct);
                if (error != 0) throw Failure(path, error);
                return;
            }
            catch
            {
                if (!Discard(handle)) { handle.Dispose(); try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
                throw;
            }
        }
    }

    public ValueTask<Entry?> StatAsync(FilePath path)
    {
        var native = Native(path);
        Entry? entry = null;
        if (AttributesOf(native) is { } a)
            try { entry = a.HasFlag(FileAttributes.Directory) ? Of(path, new DirectoryInfo(native)) : Of(path, new FileInfo(native)); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }   // gone since: nothing is there
        return ValueTask.FromResult(entry);
    }

    public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => List(folder).ToAsyncEnumerable();

    IEnumerable<Entry> List(FilePath folder)
    {
        var native = Native(folder);
        if (AttributesOf(native) is not { } a || !a.HasFlag(FileAttributes.Directory)) throw new DirectoryNotFoundException($"'{folder}' is not a folder");
        foreach (var info in new DirectoryInfo(native).EnumerateFileSystemInfos()) yield return Of(folder / info.Name, info);
    }

    public ValueTask CreateFolderAsync(FilePath folder)
    {
        Directory.CreateDirectory(Native(folder));
        return ValueTask.CompletedTask;
    }

    public ValueTask MoveAsync(FilePath from, FilePath to)
    {
        var (source, target) = (Native(from), Native(to));
        var kind = AttributesOf(source) ?? throw new FileNotFoundException($"'{from}' is not there", from.Text);
        if (kind.HasFlag(FileAttributes.Directory))
        {
            Directory.Move(source, target);
            return ValueTask.CompletedTask;
        }
        if (AttributesOf(target) is { } there && there.HasFlag(FileAttributes.Directory)) throw new IOException($"'{to}' is a folder");
        int error;
        using (var handle = CreateFileW(source, DeleteAccess, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero))   // a link moves as itself
        {
            if (handle.IsInvalid) throw Failure(from, Marshal.GetLastPInvokeError());
            error = Rename(handle, target);
        }
        if (error != 0) throw Failure(to, error);   // another volume among them: a copy is no one step
        return ValueTask.CompletedTask;
    }

    /// <summary>Every entry goes by its own handle, opened as itself (<see cref="Unlink"/>); a file, or a folder, waits out
    /// another program's passing hold as a whole write does, and a read-only file is refused at once. A tree goes in
    /// whole passes while any of it remains (<see cref="Pass"/>), as Orca's tree delete repeats its passes; at the end of
    /// the patience the last refusal is told, the tree perhaps part gone. An entry that turns into another kind meanwhile
    /// ends it.</summary>
    public async ValueTask DeleteAsync(FilePath path, bool tree = false)
    {
        var native = Native(path);
        if (AttributesOf(native) is not { } first) return;
        var folder = first.HasFlag(FileAttributes.Directory);
        var error = await Patiently(() =>
        {
            if (AttributesOf(native) is not { } now) return 0;   // an earlier pass took the last of it
            if (now.HasFlag(FileAttributes.Directory) != folder) return Changed;
            return folder && tree ? Pass(native) : Unlink(native, ignoreReadOnly: false);
        }, code => code != Changed && (folder && tree
            ? AttributesOf(native) is not null
            : code is SharingViolation or AccessDenied && AttributesOf(native) is { } held && !held.HasFlag(FileAttributes.ReadOnly)), default);
        if (error == Changed) throw new IOException($"'{path}' turned into another kind of entry while it was deleted");
        if (error != 0) throw Failure(path, error);
    }

    /// <summary>One pass over a tree, as Rust's remove_dir_all deletes one: what a folder holds before the folder, each
    /// entry unlinked as itself with its read-only flag ignored, so no file's attributes change, not even one hard-linked
    /// from outside, and a link (a junction, a symbolic link) goes alone, what it points to never walked or touched; hidden
    /// and system entries are the tree's like any. Zero once the tree is gone, else the first refusal that tells why (a
    /// hold, a denial), before the folders it left not empty; an entry gone meanwhile is gone.</summary>
    static int Pass(string tree)
    {
        var cause = 0;
        Take(tree);
        return AttributesOf(tree) is null ? 0 : cause != 0 ? cause : DirNotEmpty;

        void Note(int error)
        {
            if (cause == 0 && error is not (0 or NotFound or PathNotFound or DirNotEmpty)) cause = error;
        }

        void Take(string entry)
        {
            if (AttributesOf(entry) is not { } a) return;
            if (a.HasFlag(FileAttributes.Directory) && !a.HasFlag(FileAttributes.ReparsePoint))
                try
                {
                    foreach (var inner in Directory.EnumerateFileSystemEntries(entry, "*", new EnumerationOptions { AttributesToSkip = 0 }).ToList()) Take(inner);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Note(e is UnauthorizedAccessException ? AccessDenied : e is DirectoryNotFoundException ? PathNotFound : e.HResult & 0xFFFF);
                }
            Note(Unlink(entry, ignoreReadOnly: true));
        }
    }

    /// <summary>Removes one entry by a handle opened on itself, a link as the link: with POSIX semantics, so its name goes at
    /// once though a reader sharing deletion holds it, and, asked, its read-only flag ignored rather than cleared. A volume
    /// without them (FAT, some redirectors) gets the plain delete, its read-only cleared first when asked: it has no hard
    /// links. Zero once it is gone, or the system's error.</summary>
    static int Unlink(string entry, bool ignoreReadOnly)
    {
        using var handle = CreateFileW(entry, DeleteAccess, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) return Marshal.GetLastPInvokeError() is var refused and not (NotFound or PathNotFound) ? refused : 0;
        var error = Disposition(handle, FileDispositionInfoEx, DispositionDelete | DispositionPosix | (ignoreReadOnly ? DispositionIgnoreReadOnly : 0));
        if (error is not (InvalidParameter or NotSupported or InvalidFunction)) return error;
        if (ignoreReadOnly && AttributesOf(entry) is { } a && a.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(entry, a & ~FileAttributes.ReadOnly);
        return Disposition(handle, FileDispositionInfo, DispositionDelete);
    }

    public ValueTask<FilePath> TrueNameAsync(FilePath path)
    {
        using var handle = CreateFileW(Native(path), 0, Everything, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) throw Failure(path, Marshal.GetLastPInvokeError());
        var name = new char[512];
        var length = GetFinalPathNameByHandleW(handle, name, name.Length, 0);
        if (length > name.Length)
        {
            name = new char[length];
            length = GetFinalPathNameByHandleW(handle, name, name.Length, 0);
        }
        if (length == 0) throw Failure(path, Marshal.GetLastPInvokeError());
        return ValueTask.FromResult(FilePath.Parse(new string(name, 0, (int)length)));
    }

    /// <summary>What is at the place, keeping every error but absence (`File.Exists` would read a denied lookup as absent).</summary>
    static FileAttributes? AttributesOf(string native)
    {
        try { return File.GetAttributes(native); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    static Entry Of(FilePath path, FileSystemInfo info) =>
        info is FileInfo file ? new(path, EntryKind.File, file.Length, file.LastWriteTimeUtc) : new(path, EntryKind.Folder, 0, info.LastWriteTimeUtc);

    /// <summary>Renames the handle's file over the target: with POSIX semantics where the volume has them (a reader holding
    /// the target keeps the old file), else a plain replace by the same handle. Zero, or the system's error.</summary>
    static int Rename(SafeFileHandle handle, string target)
    {
        var error = SetInfo(handle, FileRenameInfoEx, ReplaceIfExists | PosixSemantics, target);
        return error is InvalidParameter or NotSupported or InvalidFunction ? SetInfo(handle, FileRenameInfo, ReplaceIfExists, target) : error;
    }

    /// <summary>The act tried again after each of <see cref="HeldWaits"/> while what refuses it may be another program's
    /// passing hold; a cancel that comes as a wait ends still changes nothing. Zero, or the system's last error.</summary>
    async Task<int> Patiently(Func<int> attempt, Func<int, bool> passing, CancellationToken ct)
    {
        var error = attempt();
        foreach (var wait in HeldWaits)
        {
            if (error == 0 || !passing(error)) break;
            await Task.Delay(wait, time, ct);
            ct.ThrowIfCancellationRequested();
            error = attempt();
        }
        return error;
    }

    /// <summary>Whether a refused rename may be another program's passing hold: a sharing violation, or a denial of a file
    /// that is neither read-only nor a folder (a mapped image, a scanner's handle). The others are refused at once.</summary>
    static bool Passing(int error, string target) => error switch
    {
        SharingViolation => true,
        AccessDenied => AttributesOf(target) is not { } held || (held & (FileAttributes.ReadOnly | FileAttributes.Directory)) == 0,
        _ => false,
    };

    /// <summary>Marks the handle's file to go when the handle closes, and closes it; false where the system refused.</summary>
    static bool Discard(SafeFileHandle handle)
    {
        if (Disposition(handle, FileDispositionInfo, DispositionDelete) != 0) return false;
        handle.Dispose();
        return true;
    }

    /// <summary>Marks the handle's entry to go, by the disposition class and flags given; zero, or the system's error.</summary>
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

    // FILE_RENAME_INFO: the flags (a DWORD, or for FileRenameInfo the BOOLEAN ReplaceIfExists in its first byte), padded to
    // the handle's alignment; the root handle (none); the name's length in bytes; the name and its terminating zero.
    static int SetInfo(SafeFileHandle handle, int infoClass, int flags, string target)
    {
        var rootAt = IntPtr.Size;
        var lengthAt = rootAt + IntPtr.Size;
        var nameAt = lengthAt + sizeof(int);
        var bytes = target.Length * sizeof(char);
        var size = nameAt + bytes + sizeof(char);
        var info = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.WriteInt64(info, 0, 0);
            Marshal.WriteInt32(info, 0, flags);
            Marshal.WriteIntPtr(info, rootAt, IntPtr.Zero);
            Marshal.WriteInt32(info, lengthAt, bytes);
            Marshal.Copy(target.ToCharArray(), 0, info + nameAt, target.Length);
            Marshal.WriteInt16(info, nameAt + bytes, 0);
            return SetFileInformationByHandle(handle, infoClass, info, (uint)size) ? 0 : Marshal.GetLastPInvokeError();
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    static Exception Failure(FilePath path, int error) => error switch
    {
        NotFound => new FileNotFoundException($"'{path}' is not there", path.Text),
        PathNotFound => new DirectoryNotFoundException($"'{path.Parent}' is not a folder"),
        AccessDenied => new UnauthorizedAccessException($"'{path}' is refused to Daoris (read-only, or not open to it)", new Win32Exception(error)),
        NotSameDevice => new IOException($"'{path}' is on another volume: a move is one step on one volume", new Win32Exception(error)),
        _ => new IOException($"'{path}': {new Win32Exception(error).Message}", new Win32Exception(error)),
    };

    const int InvalidFunction = 1, NotFound = 2, PathNotFound = 3, AccessDenied = 5, NotSameDevice = 17, SharingViolation = 32, NotSupported = 50, InvalidParameter = 87, DirNotEmpty = 145;
    const int Changed = -1;   // a delete's entry turned into another kind: no hold to wait out
    const int FileRenameInfo = 3, FileDispositionInfo = 4, FileDispositionInfoEx = 21, FileRenameInfoEx = 22, ReplaceIfExists = 0x1, PosixSemantics = 0x2;
    const int DispositionDelete = 0x1, DispositionPosix = 0x2, DispositionIgnoreReadOnly = 0x10;
    const uint BackupSemantics = 0x02000000;   // opens a folder as well as a file
    const uint OpenReparsePoint = 0x00200000;   // opens a link itself, not what it points to
    const uint GenericWrite = 0x40000000, DeleteAccess = 0x00010000;   // DELETE lets a handle rename or remove its own file

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, char[] name, int size, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FlushFileBuffers(SafeFileHandle handle);
}
