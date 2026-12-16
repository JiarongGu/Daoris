using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Hal.Windows;

public sealed class SystemFiles(TimeProvider time) : IFiles
{
    /// <summary>A scanner or an indexer can hold what was just written without sharing its deletion, for up to about a second.</summary>
    static readonly TimeSpan[] HeldWaits = [.. Enumerable.Range(0, 10).Select(i => TimeSpan.FromMilliseconds(1 << i))];

    public SystemFiles() : this(TimeProvider.System) { }

    /// <summary>Raised after a child folder has been listed by handle, before any of its entries are taken.</summary>
    internal Action<string>? Listed { get; init; }

    internal static string Native(FilePath path)
    {
        try { return WindowsPaths.Verbatim(path); }
        catch (ArgumentException e) { throw new FileFault(FileFaultKind.BadName, path, e.Message, e); }
    }

    public async ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Stream stream;
        try { stream = OpenRead(path); }
        catch (FileFault e) when (e.Kind == FileFaultKind.NotFound) { return null; }
        await using (stream)
        {
            var content = new MemoryStream();
            try { await stream.CopyToAsync(content, ct); }
            catch (Exception e) when (Refusal(e)) { throw Fault(path, e); }
            return content.ToArray();
        }
    }

    public Stream OpenRead(FilePath path)
    {
        var native = Native(path);
        try { return new FileStream(native, FileMode.Open, FileAccess.Read, Everything, 4096, FileOptions.Asynchronous); }
        catch (UnauthorizedAccessException) when (AttributesOf(native) is { } a && a.HasFlag(FileAttributes.Directory)) { throw Taken(path); }
        catch (Exception e) when (Refusal(e)) { throw Fault(path, e); }
    }

    static FileFault Taken(FilePath path) => new(FileFaultKind.Taken, path, $"'{path}' is a folder");

    public IDisposable? TryHold(FilePath path, ReadOnlyMemory<byte> content)
    {
        var native = Native(path);
        try
        {
            // Readers can identify the holder. Even a crash closes this handle and removes its file.
            var held = File.OpenHandle(native, FileMode.CreateNew, FileAccess.Write, FileShare.Read, FileOptions.DeleteOnClose);
            try { RandomAccess.Write(held, content.Span, 0); return held; }
            catch { held.Dispose(); throw; }
        }
        catch (IOException e) when ((e.HResult & 0xffff) is 80 or 183 or 32) { return null; }
        catch (Exception e) when (Refusal(e)) { throw Fault(path, e); }
    }

    public async ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var target = Native(path);
        var folder = Native(path.Parent ?? throw Taken(path));
        try
        {
            if (AttributesOf(target) is { } there && there.HasFlag(FileAttributes.Directory)) throw Taken(path);
            // A temp of this file goes only if it opens exclusively: a live writer's handle, whatever it shares, refuses that.
            if (AttributesOf(folder) is { } f && f.HasFlag(FileAttributes.Directory))
                foreach (var stale in Directory.EnumerateFiles(folder, $".{path.Name}.*.tmp"))
                    if (TempNames.IsTempOf(Path.GetFileName(stale), path.Name))
                        using (var dead = CreateFileW(stale, DeleteAccess, FileShare.None, IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero))   // a link as itself
                            if (!dead.IsInvalid) Discard(dead);
        }
        catch (Exception e) when (Refusal(e)) { throw Fault(path, e); }

        // One handle writes, flushes and renames itself over the file; sharing read and delete lets readers and the next writer in.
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
                var error = await Patiently(() => Rename(handle, target), refused => Passing(refused, path, target), ct);
                if (error != 0) throw Failure(path, error);
            }
            catch (Exception e)
            {
                Remove(handle, temp);
                if (Refusal(e)) throw Fault(path, e);   // a full volume is met here, writing the temp
                throw;
            }
        }
    }

    public ValueTask<Entry?> StatAsync(FilePath path)
    {
        var native = Native(path);
        Entry? entry = null;
        if (Attributes(path, native) is { } a)
            try
            {
                entry = a.HasFlag(FileAttributes.Directory)
                    ? FolderInfo(native, Of(path, new DirectoryInfo(native)))
                    : Of(path, new FileInfo(native));
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }   // gone since: nothing is there
            catch (Exception e) when (Refusal(e)) { throw Fault(path, e); }
        return ValueTask.FromResult(entry);
    }

    // A link can be anywhere in the path. The opened folder gives its final name in one lookup.
    // A volume that cannot supply a DOS name still has an ordinary stat.
    static Entry FolderInfo(string native, Entry entry)
    {
        using var folder = CreateFileW(native, 0, Everything, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero);
        if (folder.IsInvalid) return entry;
        var name = new char[260];
        var length = GetFinalPathNameByHandleW(folder, name, (uint)name.Length, 0);
        if (length >= name.Length)
        {
            name = new char[length];
            length = GetFinalPathNameByHandleW(folder, name, (uint)name.Length, 0);
        }
        return entry with
        {
            Resolved = length > 0 && length < name.Length ? new WindowsPaths().FromSystem(new string(name, 0, (int)length)) : null,
            Identity = FolderId(folder),
        };
    }

    // FILE_ID_INFO combines the volume serial and the 128-bit file id.
    internal static string? FolderId(SafeFileHandle folder)
    {
        const int fileIdInfo = 18;
        var bytes = new byte[24];
        var buffer = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            if (!GetFileInformationByHandleEx(folder, fileIdInfo, buffer, (uint)bytes.Length)) return null;
            Marshal.Copy(buffer, bytes, 0, bytes.Length);
            return Convert.ToHexString(bytes);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => List(folder).ToAsyncEnumerable();

    IEnumerable<Entry> List(FilePath folder)
    {
        var native = Native(folder);
        if (Attributes(folder, native) is not { } a || !a.HasFlag(FileAttributes.Directory)) throw NotThere(folder);
        IEnumerator<FileSystemInfo> opened;
        try { opened = new DirectoryInfo(native).EnumerateFileSystemInfos().GetEnumerator(); }   // the folder opens here
        catch (Exception e) when (Refusal(e)) { throw Fault(folder, e); }
        using var infos = opened;
        while (true)
        {
            Entry entry;
            try
            {
                if (!infos.MoveNext()) yield break;
                entry = Of(folder / infos.Current.Name, infos.Current);
            }
            catch (Exception e) when (Refusal(e)) { throw Fault(folder, e); }
            yield return entry;
        }
    }

    static FileFault NotThere(FilePath path) => new(FileFaultKind.NotFound, path, $"'{path}' is not a folder");

    static FileAttributes? Attributes(FilePath path, string native)
    {
        try { return AttributesOf(native); }
        catch (Exception e) when (Refusal(e)) { throw Fault(path, e); }
    }

    public ValueTask CreateFolderAsync(FilePath folder)
    {
        try { Directory.CreateDirectory(Native(folder)); }
        catch (Exception e) when (Refusal(e)) { throw Fault(folder, e); }
        return ValueTask.CompletedTask;
    }

    public ValueTask MoveAsync(FilePath from, FilePath to)
    {
        var (source, target) = (Native(from), Native(to));
        var kind = Attributes(from, source) ?? throw Failure(from, NotFound);
        if (kind.HasFlag(FileAttributes.Directory))
        {
            if (to.IsUnder(from)) throw new FileFault(FileFaultKind.Other, from, $"'{from}' cannot move into itself");   // the system tells it a denial
            return MoveFolder(from, to, source, target);
        }
        if (Attributes(to, target) is { } there && there.HasFlag(FileAttributes.Directory)) throw Taken(to);
        int error;
        using (var handle = CreateFileW(source, DeleteAccess, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero))   // a link moves as itself
        {
            if (handle.IsInvalid) throw Failure(from, Marshal.GetLastPInvokeError());
            error = Rename(handle, target);
        }
        if (error != 0) throw Failure(to, error);   // another volume among them: a copy is no one step
        return ValueTask.CompletedTask;
    }

    // An open child can prevent a rename. Retry only the same directory, including when it is a junction.
    static string? DirectoryId(string path)
    {
        using var folder = CreateFileW(path, 0, Everything, IntPtr.Zero, FileMode.Open, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        return folder.IsInvalid ? null : FolderId(folder);
    }

    async ValueTask MoveFolder(FilePath from, FilePath to, string source, string target)
    {
        var id = DirectoryId(source);
        var error = await Patiently(() =>
        {
            if (id is not null && DirectoryId(source) != id) return Unlinking.Changed;
            try { Directory.Move(source, target); return 0; }
            catch (Exception e) when (Refusal(e)) { return e.HResult & 0xFFFF; }
        }, code => id is not null && code is SharingViolation or AccessDenied, default);
        if (error == Unlinking.Changed) throw new FileFault(FileFaultKind.Taken, from, $"'{from}' changed during the move");
        if (error != 0) throw Failure(error is PathNotFound or 80 or 183 ? to : from, error);
    }

    /// <summary>A passing hold is waited out as a whole write's is, and a cancel stops the wait; a read-only file is refused at once;
    /// a tree goes in whole passes, the last refusal told, the tree perhaps part gone.</summary>
    public async ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default, string? identity = null)
    {
        var native = Native(path);
        if (Attributes(path, native) is not { } first) return;
        var folder = first.HasFlag(FileAttributes.Directory);
        if (identity is not null)
        {
            var pass = tree && folder ? Unlinking.Pass(native, ct, Listed, identity) : Unlinking.Changed;
            if (pass == Unlinking.Changed) throw new FileFault(FileFaultKind.Taken, path, $"Different directory at '{path}'");
            if (pass != 0) throw Failure(path, pass);
            return;
        }
        var id = folder && tree ? DirectoryId(native) : null;
        var error = await Patiently(() =>
        {
            if (Attributes(path, native) is not { } now) return 0;   // gone meanwhile
            if (now.HasFlag(FileAttributes.Directory) != folder || id is not null && DirectoryId(native) != id) return Unlinking.Changed;
            return folder && tree ? Unlinking.Pass(native, ct, Listed) : Unlinking.Entry(native, ignoreReadOnly: false, folder);
        }, code => code != Unlinking.Changed && (folder && tree
            ? Attributes(path, native) is not null
            : code is SharingViolation or AccessDenied && Attributes(path, native) is { } held && !held.HasFlag(FileAttributes.ReadOnly)), ct);
        if (error == Unlinking.Changed) throw new FileFault(FileFaultKind.Taken, path, $"'{path}' changed during deletion");
        if (error != 0) throw Failure(path, error);
    }

    /// <summary>64 KiB is the most the system takes over a network; a watched folder moved away is followed by its handle.</summary>
    public IWatch Watch(FilePath folder, int most)
    {
        var watch = new Watching(folder, most);
        var native = Native(folder);
        if (Attributes(folder, native) is not { } attributes) throw NotThere(folder);
        if (!attributes.HasFlag(FileAttributes.Directory)) throw new FileFault(FileFaultKind.Taken, folder, $"'{folder}' is a file");
        FileSystemWatcher? tree = null;
        try
        {
            tree = new FileSystemWatcher(native)   // inside: it throws for a folder gone since the look above
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 64 * 1024,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes | NotifyFilters.Size
                    | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.Security,
            };
            tree.Created += (_, e) => Guard(() => Arrived(e.Name));
            tree.Changed += (_, e) => Guard(() => Touched(e.Name));
            tree.Deleted += (_, e) => Guard(() => Touched(e.Name));
            tree.Renamed += (_, e) => Guard(() =>
            {
                Touched(e.OldName);   // a rename is both its places, each one the system named
                Arrived(e.Name);
            });
            tree.Error += (_, e) => Guard(() =>
            {
                var error = e.GetException();
                if (error is InternalBufferOverflowException) watch.Lose();
                else watch.End(Ended(error));
            });
            tree.EnableRaisingEvents = true;
        }
        catch (Exception e)
        {
            tree?.Dispose();
            if (e is ArgumentException) throw new FileFault(FileFaultKind.NotFound, folder, $"'{folder}' is not a folder", e);   // gone as the watch began
            if (Refusal(e)) throw Fault(folder, e);
            throw;
        }
        watch.Hold(tree!);
        return watch;

        FilePath Under(string name) => name.Split('\\').Aggregate(folder, (at, part) => at / part);

        void Touched(string? name)
        {
            if (name is not null) watch.Touched(Under(name));
        }

        void Arrived(string? name)
        {
            if (name is null) return;
            var path = Under(name);
            FileAttributes? kind;
            try { kind = AttributesOf(Native(path)); }
            catch (Exception e) when (e is FileFault || Refusal(e)) { kind = null; }   // its look refused: the reader looks and meets it
            if (kind is { } a && a.HasFlag(FileAttributes.Directory)) watch.Appeared(path);
            else watch.Touched(path);
        }

        // Gone only where the look says nothing is there; a refused look is the refusal.
        FileFault Ended(Exception error)
        {
            try
            {
                if (AttributesOf(native) is null) return new FileFault(FileFaultKind.NotFound, folder, $"'{folder}' is gone", error);
            }
            catch (Exception e) when (Refusal(e)) { return Fault(folder, e); }
            return Failure(folder, error is Win32Exception w ? w.NativeErrorCode : error.HResult & 0xFFFF, error);
        }

        void Guard(Action told)
        {
            try { told(); }
            catch (Exception e) { watch.End(new FileFault(FileFaultKind.Other, folder, e.Message, e)); }   // on the system's thread, which no fault may end
        }
    }

    static Entry Of(FilePath path, FileSystemInfo info) => new(path, info is FileInfo ? EntryKind.File : EntryKind.Folder,
        info is FileInfo file ? file.Length : 0, info.LastWriteTimeUtc, Link: info.Attributes.HasFlag(FileAttributes.ReparsePoint));

    /// <summary>Plain where the volume lacks POSIX semantics; zero, or the system's error.</summary>
    static int Rename(SafeFileHandle handle, string target)
    {
        var error = SetInfo(handle, FileRenameInfoEx, ReplaceIfExists | PosixSemantics, target);
        return error is InvalidParameter or NotSupported or InvalidFunction ? SetInfo(handle, FileRenameInfo, ReplaceIfExists, target) : error;
    }

    static void Remove(SafeFileHandle handle, string temp)
    {
        if (Discard(handle)) return;
        handle.Dispose();
        try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A cancel that comes as a wait ends still changes nothing; zero, or the system's last error.</summary>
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

    /// <summary>A denial of a writable file is a mapped image's or a scanner's hold, which passes.</summary>
    static bool Passing(int error, FilePath path, string target) => error switch
    {
        SharingViolation => true,
        AccessDenied => Attributes(path, target) is not { } held || (held & (FileAttributes.ReadOnly | FileAttributes.Directory)) == 0,
        _ => false,
    };

    static bool Discard(SafeFileHandle handle)
    {
        if (Unlinking.Delete(handle) != 0) return false;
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

    const int FileRenameInfo = 3, FileRenameInfoEx = 22, ReplaceIfExists = 0x1, PosixSemantics = 0x2;

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FlushFileBuffers(SafeFileHandle handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle folder, [Out] char[] name, uint size, uint flags);
}
