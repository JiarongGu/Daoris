using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Hal.Windows;

/// <summary>The files contract over .NET's own file calls, with the system's where .NET has none: a rename by handle with
/// POSIX semantics, so a reader holding the old file never blocks a whole write or a move. Every path goes to the system in
/// its verbatim form (`\\?\`), so what the path value says
/// is what the system reads: no trailing dot or space trimmed, no length limit. Every reader's open shares reading,
/// writing and deleting, so no reader of Daoris's blocks a writer. A watch is .NET's `FileSystemWatcher` (<see cref="Watch"/>).</summary>
public sealed class SystemFiles(TimeProvider time) : IFiles
{
    /// <summary>This implementation's absorb, measured, not a term of the contract (which promises no wait): the waits of an
    /// act another program's hold refuses for a moment (a scanner or an indexer looking at what was just written holds a file
    /// without sharing its deletion, for up to about a second): a whole write's rename, a delete. Ten, doubling from 1 ms to
    /// 512 ms, about a second in all, never past the caller's cancel, then the refusal is told: a sharing hold as busy, a
    /// denial as denied.</summary>
    static readonly TimeSpan[] HeldWaits = [.. Enumerable.Range(0, 10).Select(i => TimeSpan.FromMilliseconds(1 << i))];

    public SystemFiles() : this(TimeProvider.System) { }

    /// <summary>The path as Windows spells it; a name Windows cannot hold (a colon, a root of another system) is a BadName.</summary>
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
            try { entry = a.HasFlag(FileAttributes.Directory) ? Of(path, new DirectoryInfo(native)) : Of(path, new FileInfo(native)); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }   // gone since: nothing is there
            catch (Exception e) when (Refusal(e)) { throw Fault(path, e); }
        return ValueTask.FromResult(entry);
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

    /// <summary>What is at the place (<see cref="AttributesOf"/>), a refusal of the look told as a fault.</summary>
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
            try { Directory.Move(source, target); }
            catch (Exception e) when (Refusal(e)) { throw Fault((e.HResult & 0xFFFF) is PathNotFound or 80 or 183 ? to : from, e); }   // the source was there
            return ValueTask.CompletedTask;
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

    /// <summary>Every entry goes by its own handle, opened as itself (<see cref="Unlinking"/>); a file, or a folder, waits out
    /// another program's passing hold as a whole write does, and a read-only file is refused at once. A tree goes in
    /// whole passes while any of it remains (<see cref="Unlinking.Pass"/>), as Orca's tree delete repeats its passes; at the end of
    /// the patience the last refusal is told, the tree perhaps part gone. An entry that turns into another kind meanwhile
    /// ends it.</summary>
    public async ValueTask DeleteAsync(FilePath path, bool tree = false)
    {
        var native = Native(path);
        if (Attributes(path, native) is not { } first) return;
        var folder = first.HasFlag(FileAttributes.Directory);
        var error = await Patiently(() =>
        {
            if (Attributes(path, native) is not { } now) return 0;   // an earlier pass took the last of it
            if (now.HasFlag(FileAttributes.Directory) != folder) return Unlinking.Changed;
            return folder && tree ? Unlinking.Pass(native) : Unlinking.Entry(native, ignoreReadOnly: false, folder);
        }, code => code != Unlinking.Changed && (folder && tree
            ? Attributes(path, native) is not null
            : code is SharingViolation or AccessDenied && Attributes(path, native) is { } held && !held.HasFlag(FileAttributes.ReadOnly)), default);
        if (error == Unlinking.Changed) throw new FileFault(FileFaultKind.Taken, path, $"'{path}' turned into another kind of entry while it was deleted");
        if (error != 0) throw Failure(path, error);
    }

    /// <summary>One <see cref="FileSystemWatcher"/> (the system's `ReadDirectoryChangesW`, as design 56's spike-6 measured it)
    /// on the folder as given, its whole tree, its buffer the most the system takes (64 KiB, the network's limit): a change is
    /// told by its path as the caller wrote the folder, a folder made or renamed in as a rescan of it, the system's overflow as
    /// a loss, and any other error as the end, where the folder is gone as not found. The system follows a watched folder
    /// renamed or moved away by its handle, so paths go on being told under the name it was given.</summary>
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

    static Entry Of(FilePath path, FileSystemInfo info) =>
        info is FileInfo file ? new(path, EntryKind.File, file.Length, file.LastWriteTimeUtc) : new(path, EntryKind.Folder, 0, info.LastWriteTimeUtc);

    /// <summary>Renames the handle's file over the target: with POSIX semantics where the volume has them (a reader holding
    /// the target keeps the old file), else a plain rename by the same handle. Zero, or the system's error.</summary>
    static int Rename(SafeFileHandle handle, string target)
    {
        var error = SetInfo(handle, FileRenameInfoEx, ReplaceIfExists | PosixSemantics, target);
        return error is InvalidParameter or NotSupported or InvalidFunction ? SetInfo(handle, FileRenameInfo, ReplaceIfExists, target) : error;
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
    static bool Passing(int error, FilePath path, string target) => error switch
    {
        SharingViolation => true,
        AccessDenied => Attributes(path, target) is not { } held || (held & (FileAttributes.ReadOnly | FileAttributes.Directory)) == 0,
        _ => false,
    };

    /// <summary>Marks the handle's file to go when the handle closes, and closes it; false where the system refused.</summary>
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
}
