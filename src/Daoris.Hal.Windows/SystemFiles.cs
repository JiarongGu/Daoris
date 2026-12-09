using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>The files contract over .NET's own file calls, with the system's where .NET has none: a rename by handle with
/// POSIX semantics, so a reader holding the old file never blocks a whole write or a move, and the true name
/// (`GetFinalPathNameByHandleW`). Every path goes to the system in its verbatim form (`\\?\`), so what the path value says
/// is what the system reads: no trailing dot or space trimmed, no length limit. Every open shares reading, writing and
/// deleting, so no reader or writer of Daoris's blocks another. A watch is .NET's `FileSystemWatcher` (the system's
/// `ReadDirectoryChangesW`, as design 56's spike-6 measured it), two to a watch: the folder's tree, its buffer the most the
/// system takes (64 KiB, the network's limit); and the names of folders beside it, since a watch of the folder tells
/// nothing of its own rename and follows it by handle (<see cref="Watch"/>).</summary>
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

    public async ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => await Whole(path, content, replace: true, ct);

    /// <summary>A whole write that lands only where nothing is, in one step: false, its temp gone, where a file is in the place
    /// (a folder there is refused, as a whole write refuses it). Of writers racing to one place exactly one lands (design 56's
    /// spike-7). The sealing key is made so.</summary>
    internal ValueTask<bool> CreateWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => Whole(path, content, replace: false, ct);

    async ValueTask<bool> Whole(FilePath path, ReadOnlyMemory<byte> content, bool replace, CancellationToken ct)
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

        // One handle writes the temp, flushes it to the disk and renames itself over the file (or, not replacing, to it). It shares reading, so a reader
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
                var error = await Patiently(() => Rename(handle, target, replace), refused => Passing(refused, target), ct);
                if (error == 0) return true;
                if (replace || error != AlreadyExists) throw Failure(path, error);
                Remove(handle, temp);
                return false;
            }
            catch
            {
                Remove(handle, temp);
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

    /// <summary>A turn at the place: a file opened sharing nothing, gone when the turn is let go or its process ends, so no
    /// turn outlives its holder. Another's turn is waited out as a whole write waits out a hold, then refused. The sealing
    /// keyring's changes take turns so.</summary>
    internal async ValueTask<IDisposable> HoldAsync(FilePath path, CancellationToken ct)
    {
        var native = Native(path);
        SafeFileHandle? handle = null;
        var refused = await Patiently(() =>
        {
            handle = CreateFileW(native, GenericRead | DeleteAccess, FileShare.None, IntPtr.Zero, FileMode.OpenOrCreate, DeleteOnClose | OpenReparsePoint, IntPtr.Zero);   // a link there goes, never what it points to
            return handle.IsInvalid ? Marshal.GetLastPInvokeError() : 0;
        }, error => Passing(error, native), ct);
        return refused == 0 ? handle! : throw Failure(path, refused);
    }

    /// <summary>Moves a file to the first of <paramref name="names"/> that is free, only while it holds
    /// <paramref name="content"/>, read and renamed by one handle that lets no writer in; nothing is replaced. Another
    /// program's passing hold is waited out as a whole write waits it out, then refused. The name it is at (a file moved to
    /// the name it has keeps it); none where the file holds something else or is gone. A refused sealing key is set aside
    /// so.</summary>
    internal async ValueTask<FilePath?> MoveIfHoldingAsync(FilePath from, IEnumerable<FilePath> names, byte[] content, CancellationToken ct)
    {
        var native = Native(from);
        SafeFileHandle? handle = null;
        var refused = await Patiently(() =>
        {
            handle = CreateFileW(native, GenericRead | DeleteAccess, FileShare.Read | FileShare.Delete, IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero);
            return handle.IsInvalid ? Marshal.GetLastPInvokeError() : 0;
        }, error => Passing(error, native), ct);
        if (refused != 0) return refused == NotFound ? null : throw Failure(from, refused);
        using (handle!)
        {
            if (RandomAccess.GetLength(handle!) != content.Length) return null;
            var held = new byte[content.Length];
            for (int at = 0, read; at < held.Length; at += read)
                if ((read = RandomAccess.Read(handle!, held.AsSpan(at), at)) == 0) return null;
            if (!content.AsSpan().SequenceEqual(held)) return null;
            foreach (var name in names)
                switch (Rename(handle!, Native(name), replace: false))
                {
                    case 0: return name;
                    case AlreadyExists: continue;
                    case var error: throw Failure(name, error);
                }
            return null;
        }
    }

    /// <summary>Every entry goes by its own handle, opened as itself (<see cref="Unlinking"/>); a file, or a folder, waits out
    /// another program's passing hold as a whole write does, and a read-only file is refused at once. A tree goes in
    /// whole passes while any of it remains (<see cref="Unlinking.Pass"/>), as Orca's tree delete repeats its passes; at the end of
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
            return folder && tree ? Unlinking.Pass(native) : Unlinking.Entry(native, ignoreReadOnly: false);
        }, code => code != Changed && (folder && tree
            ? AttributesOf(native) is not null
            : code is SharingViolation or AccessDenied && AttributesOf(native) is { } held && !held.HasFlag(FileAttributes.ReadOnly)), default);
        if (error == Changed) throw new IOException($"'{path}' turned into another kind of entry while it was deleted");
        if (error != 0) throw Failure(path, error);
    }

    /// <summary>The folder watched by its true name (its case, its long name, its links followed) and known by its identity
    /// (`FILE_ID_INFO`: the volume and a file id unique on it, ReFS's too): a name beside it renamed or deleted, or a read of
    /// its tree refused, ends the watch as gone only when the path no longer names that folder, so a rename of its case
    /// alone, or a namesake in a folder that tells case apart, leaves it. The names beside it are watched first, so no
    /// rename falls before the tree is out, and the path is looked at once both are. A read refused while the folder is still
    /// there ends the watch with the refusal, for its reader to watch again: .NET's watcher stops at one. Paths are told as
    /// the caller wrote the folder.</summary>
    public IWatch Watch(FilePath folder, int most, Func<FilePath, bool>? skip = null)
    {
        var watch = new Watching(most, skip);
        if (AttributesOf(Native(folder)) is not { } attributes) throw new DirectoryNotFoundException($"'{folder}' is not a folder");
        if (!attributes.HasFlag(FileAttributes.Directory)) throw new IOException($"'{folder}' is a file");
        var real = TrueNameAsync(folder).GetAwaiter().GetResult();
        var identity = Identity(Native(real)) ?? throw new DirectoryNotFoundException($"'{folder}' is not a folder");
        FileSystemWatcher? beside = null, tree = null;
        try
        {
            if (real.Parent is { } parent)
            {
                beside = new FileSystemWatcher(Native(parent), real.Name) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.DirectoryName };
                beside.Deleted += (_, _) => Guard(() => Still());
                beside.Renamed += (_, _) => Guard(() => Still());
                beside.Error += (_, e) => Guard(() =>
                {
                    if (Still() && e.GetException() is not InternalBufferOverflowException) watch.Fail(e.GetException());   // it watches no more
                });
                beside.EnableRaisingEvents = true;
            }
            tree = new FileSystemWatcher(Native(real))
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 64 * 1024,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes | NotifyFilters.Size
                    | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.Security,
            };
            tree.Created += (_, e) => Guard(() => Told(e.Name));
            tree.Changed += (_, e) => Guard(() => Told(e.Name));
            tree.Deleted += (_, e) => Guard(() => Told(e.Name));
            tree.Renamed += (_, e) => Guard(() =>
            {
                Told(e.OldName);   // a rename is both its places, each one the system named
                Told(e.Name);
            });
            tree.Error += (_, e) => Guard(() =>
            {
                if (e.GetException() is InternalBufferOverflowException) watch.Lose();
                else if (Still()) watch.Fail(e.GetException());   // its reads refused, the folder still there: it watches no more
            });
            tree.EnableRaisingEvents = true;
            Still();   // the path may have been given to another folder before the names beside were watched
        }
        catch (Exception e)
        {
            tree?.Dispose();
            beside?.Dispose();
            if (e is ArgumentException) throw new DirectoryNotFoundException($"'{folder}' is not a folder", e);   // gone as the watch began
            throw;
        }
        watch.Hold(new Watchers(tree, beside));
        return watch;

        void Told(string? name)
        {
            if (name is not null) watch.Changed(name.Split('\\').Aggregate(folder, (at, part) => at / part));
        }

        // Whether the path still names the folder the watch opened; the watch ends where it does not.
        bool Still()
        {
            if (Identity(Native(real)) == identity) return true;
            watch.Leave();
            return false;
        }

        void Guard(Action told)
        {
            try { told(); }
            catch (Exception e) { watch.Fail(e); }   // on the system's thread, which no fault may end
        }
    }

    /// <summary>A watch's two watchers, let go of together.</summary>
    sealed class Watchers(FileSystemWatcher tree, FileSystemWatcher? beside) : IDisposable
    {
        public void Dispose()
        {
            tree.Dispose();
            beside?.Dispose();
        }
    }

    /// <summary>The folder's volume and file id: what it is, whatever its name; none where the path names nothing.</summary>
    static (ulong Volume, ulong Low, ulong High)? Identity(string native)
    {
        using var handle = CreateFileW(native, 0x80, Everything, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero);   // FILE_READ_ATTRIBUTES
        if (handle.IsInvalid || !GetFileInformationByHandleEx(handle, FileIdInfo, out var info, (uint)Marshal.SizeOf<FileId>())) return null;
        return (info.VolumeSerialNumber, info.Low, info.High);
    }

    const int FileIdInfo = 18;

    [StructLayout(LayoutKind.Sequential)]
    struct FileId
    {
        public ulong VolumeSerialNumber, Low, High;   // FILE_ID_INFO: the volume, then the 128-bit file id
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out FileId info, uint size);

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

    /// <summary>Renames the handle's file over the target, or only to a free one: with POSIX semantics where the volume has
    /// them (a reader holding the target keeps the old file), else a plain rename by the same handle. Zero, or the system's
    /// error (<see cref="AlreadyExists"/> where the target is taken and not replaced).</summary>
    static int Rename(SafeFileHandle handle, string target, bool replace = true)
    {
        var over = replace ? ReplaceIfExists : 0;
        var error = SetInfo(handle, FileRenameInfoEx, over | PosixSemantics, target);
        return error is InvalidParameter or NotSupported or InvalidFunction ? SetInfo(handle, FileRenameInfo, over, target) : error;
    }

    /// <summary>A temp that did not land goes: by its handle, or by its name where the system refused that.</summary>
    static void Remove(SafeFileHandle handle, string temp)
    {
        if (Discard(handle)) return;
        handle.Dispose();
        try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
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
        if (Unlinking.Disposition(handle, FileDispositionInfo, DispositionDelete) != 0) return false;
        handle.Dispose();
        return true;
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

    const int InvalidFunction = 1, NotFound = 2, PathNotFound = 3, AccessDenied = 5, NotSameDevice = 17, SharingViolation = 32, NotSupported = 50, InvalidParameter = 87, DirNotEmpty = 145, AlreadyExists = 183;
    const int Changed = -1;   // a delete's entry turned into another kind: no hold to wait out
    const int FileRenameInfo = 3, FileDispositionInfo = 4, FileRenameInfoEx = 22, ReplaceIfExists = 0x1, PosixSemantics = 0x2, DispositionDelete = 0x1;
    const uint BackupSemantics = 0x02000000;   // opens a folder as well as a file
    const uint OpenReparsePoint = 0x00200000;   // opens a link itself, not what it points to
    const uint DeleteOnClose = 0x04000000;   // the file goes when its last handle closes
    const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, DeleteAccess = 0x00010000;   // DELETE lets a handle rename or remove its own file

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, char[] name, int size, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FlushFileBuffers(SafeFileHandle handle);
}
