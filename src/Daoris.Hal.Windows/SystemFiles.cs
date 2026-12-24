using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Daoris.Hal.Wsl;
using Microsoft.Win32.SafeHandles;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Hal.Windows;

public sealed class SystemFiles(TimeProvider time, IProcesses programs) : IFiles
{
    /// <summary>A scanner or an indexer can hold what was just written without sharing its deletion, for up to about a second.</summary>
    static readonly TimeSpan[] HeldWaits = [.. Enumerable.Range(0, 10).Select(i => TimeSpan.FromMilliseconds(1 << i))];

    public SystemFiles() : this(TimeProvider.System) { }

    public SystemFiles(TimeProvider time) : this(time, WindowsPlatform.WithSites(new(clock: time), time)) { }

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

    public async ValueTask<(IDisposable? Hold, string? Holder)> TryHoldAsync(FilePath path, IReadOnlyDictionary<string, string> says)
    {
        var native = Native(path);
        var content = HeldFile.By(Environment.ProcessId, says);
        SafeFileHandle? hold = null;
        string? holder = null;
        int error;
        try
        {
            error = await Patiently(() => Hold(native, content, out hold, out holder), code => code switch
            {
                NotFound or SharingViolation => true,   // released or taken over, or open as it is written or scanned: look again
                AccessDenied => !IsFolder(native),      // a released file waits for its readers to close it
                _ => false,
            }, default);
        }
        catch (Exception e) when (Refusal(e)) { throw Fault(path, e); }
        if (error == 0) return (hold, holder);
        if (error == SharingViolation) return (null, holder);   // some program keeps it open, whatever it says
        throw error == AccessDenied && IsFolder(native) ? Taken(path) : Failure(path, error);
    }

    static bool IsFolder(string native) => AttributesOf(native) is { } there && there.HasFlag(FileAttributes.Directory);

    /// <summary>One look: zero with the hold, or with what a live holder wrote; else the refusal.</summary>
    static int Hold(string native, byte[] content, out SafeFileHandle? hold, out string? holder)
    {
        (hold, holder) = (null, null);
        // Readers can identify the holder. Even a crash closes this handle and removes its file.
        var mine = CreateFileW(native, GenericWrite | DeleteAccess, FileShare.Read, IntPtr.Zero, FileMode.CreateNew, (uint)FileOptions.DeleteOnClose, IntPtr.Zero);
        if (!mine.IsInvalid)
        {
            try { RandomAccess.Write(mine, content, 0); }
            catch { mine.Dispose(); throw; }
            hold = mine;
            return 0;
        }
        if (Marshal.GetLastPInvokeError() is var refused and not (80 or 183 or SharingViolation)) return refused;

        // Alone on the file, no writer has it open and no other contender can delete or replace it before this one has judged it.
        using var alone = CreateFileW(native, GenericRead | DeleteAccess, FileShare.None, IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero);
        var error = alone.IsInvalid ? Marshal.GetLastPInvokeError() : 0;
        if (error is not (0 or SharingViolation)) return error;
        using var shared = error == 0 ? null : CreateFileW(native, GenericRead, Everything, IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero);
        if (shared is { IsInvalid: true }) return Marshal.GetLastPInvokeError();
        var file = shared ?? alone;
        var text = new byte[Math.Min(RandomAccess.GetLength(file), 64 * 1024)];
        holder = Encoding.UTF8.GetString(text, 0, RandomAccess.Read(file, text, 0));
        if (HeldFile.Pid(holder) is { } pid && Runs(pid, OnThisComputer(file) ? File.GetLastWriteTimeUtc(file) : null)) return 0;
        if (error != 0) return error;
        holder = null;
        return Unlinking.Delete(alone) is var kept and not 0 ? kept : NotFound;   // gone as this handle closes
    }

    /// <summary>Whether the process that wrote the file still runs. An id the system has since given to another names a process that
    /// started after the file was written (within two seconds, the coarsest time a volume keeps). None where another system's clock
    /// dated the file: that one can be behind, and taking a live hold costs more than waiting out a process with a dead one's id.</summary>
    static bool Runs(int pid, DateTime? written)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return written is not { } at || process.StartTime.ToUniversalTime() <= at.AddSeconds(2);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }   // none has it, or it ended just now
        catch (Win32Exception) { return true; }   // it runs, and will not say since when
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
        // Each opening is a trip to the other side on a share or in a distribution. One tells everything, and all of it about one file.
        using (var itself = Itself(native))
        {
            if (itself.IsInvalid && Marshal.GetLastPInvokeError() is NotFound or PathNotFound) return new((Entry?)null);
            if (!itself.IsInvalid && Told(path, itself) is { Link: false } told) return new(told);
        }
        // What a link leads to takes an opening of its own, and the folder above still tells of what is not opened to Daoris.
        Entry? entry = null;
        if (Attributes(path, native) is { } a)
            try
            {
                entry = a.HasFlag(FileAttributes.Directory)
                    ? FolderInfo(native, Of(path, new DirectoryInfo(native)))
                    : OfFile(native, Of(path, new FileInfo(native)));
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
        return folder.IsInvalid ? entry : entry with { Resolved = Resolved(folder), Identity = EntryId(folder) };
    }

    static FilePath? Resolved(SafeFileHandle folder)
    {
        var name = new char[260];
        var length = GetFinalPathNameByHandleW(folder, name, (uint)name.Length, 0);
        if (length >= name.Length)
        {
            name = new char[length];
            length = GetFinalPathNameByHandleW(folder, name, (uint)name.Length, 0);
        }
        return length > 0 && length < name.Length ? new WindowsPaths().FromSystem(new string(name, 0, (int)length)) : null;
    }

    /// <summary>All that an opened file or folder tells of itself, none where its volume keeps that back.</summary>
    static Entry? Told(FilePath path, SafeFileHandle itself)
    {
        const int written = 16, attributes = 32, length = 8;
        if (Info(itself, FileBasicInfo, 40) is not { } basic || Info(itself, FileStandardInfo, 24) is not { } standard) return null;
        var kind = (FileAttributes)BitConverter.ToInt32(basic, attributes);
        var folder = kind.HasFlag(FileAttributes.Directory);
        return new(path, folder ? EntryKind.Folder : EntryKind.File, folder ? 0 : BitConverter.ToInt64(standard, length),
            DateTimeOffset.FromFileTime(BitConverter.ToInt64(basic, written)).ToUniversalTime(), folder ? Resolved(itself) : null,
            kind.HasFlag(FileAttributes.ReparsePoint), EntryId(itself), folder ? null : Changed(basic), folder ? null : Now(itself));
    }

    static byte[]? Info(SafeFileHandle handle, int kind, int size)
    {
        var at = Marshal.AllocHGlobal(size);
        try
        {
            if (!GetFileInformationByHandleEx(handle, kind, at, (uint)size)) return null;
            var told = new byte[size];
            Marshal.Copy(at, told, 0, size);
            return told;
        }
        finally { Marshal.FreeHGlobal(at); }
    }

    // FILE_ID_INFO combines the volume serial and the 128-bit file id.
    internal static string? EntryId(SafeFileHandle handle)
    {
        const int fileIdInfo = 18;
        if (Info(handle, fileIdInfo, 24) is { } id) return Convert.ToHexString(id);
        // The WSL file server reports ERROR_NOT_SUPPORTED for FILE_ID_INFO. Its 64-bit index survives a rename.
        return GetFileInformationByHandle(handle, out var info) && (info.IndexHigh | info.IndexLow) != 0
            ? $"index:{info.Volume:X8}:{info.IndexHigh:X8}{info.IndexLow:X8}" : null;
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

    public async ValueTask LinkFolderAsync(FilePath path, FilePath folder)
    {
        var there = await StatAsync(folder) ?? throw Failure(folder, NotFound);
        if (there.Kind != EntryKind.Folder) throw new FileFault(FileFaultKind.Taken, folder, $"'{folder}' is a file");
        // A mapped letter or another link can lead elsewhere later, and may lead to a share now.
        if (there.Resolved is not { } real || real.Text.StartsWith('/'))
            throw new FileFault(FileFaultKind.Other, folder, $"'{folder}' is on no drive of this machine, where a link could lead");
        // The server of a share follows a junction kept there by itself, to a drive of its own by that letter.
        if (path.Parent is { } parent && await StatAsync(parent) is { } entry &&
            (entry.Resolved is not { } beside || beside.Text.StartsWith('/')))
            throw new FileFault(FileFaultKind.Other, path, $"'{path}' is on no drive of this machine, where a link could be kept");
        Linking.Make(path, real);
    }

    public ValueTask CopyAsync(FilePath from, FilePath to, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var (source, target) = (Native(from), Native(to));
        if (AttributesOf(target) is not null) throw new FileFault(FileFaultKind.Taken, to, $"'{to}' is there already");
        try { File.Copy(source, target, overwrite: false); }
        catch (Exception e) when (Refusal(e)) { throw Fault(from, e); }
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

    static string? EntryId(string path)
    {
        using var handle = Itself(path);
        return handle.IsInvalid ? null : EntryId(handle);
    }

    static SafeFileHandle Itself(string path) =>
        CreateFileW(path, 0, Everything, IntPtr.Zero, FileMode.Open, BackupSemantics | OpenReparsePoint, IntPtr.Zero);

    /// <summary>What only an opened file tells: which one it is, and when the system last changed it.</summary>
    static Entry OfFile(string path, Entry entry)
    {
        using var handle = Itself(path);
        return handle.IsInvalid ? entry : entry with { Identity = EntryId(handle), Changed = Info(handle, FileBasicInfo, 40) is { } basic ? Changed(basic) : null, Now = Now(handle) };
    }

    // A share reports a remote device even when its server keeps NTFS. A local FAT drive dates writes by this clock too.
    static bool OnThisComputer(SafeFileHandle itself)
    {
        const int deviceInfo = 4, remote = 0x10;
        var device = new int[2];
        return NtQueryVolumeInformationFile(itself, new long[2], device, 2 * sizeof(int), deviceInfo) == 0 && (device[1] & remote) == 0;
    }

    /// <summary>Give a time for comparing changes only on a local volume that records them precisely.</summary>
    static DateTimeOffset? Now(SafeFileHandle itself)
    {
        var system = new char[16];
        return OnThisComputer(itself)
            && GetVolumeInformationByHandleW(itself, null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, system, (uint)system.Length)
            && system.AsSpan().TrimEnd('\0') is "NTFS" or "ReFS" ? DateTimeOffset.UtcNow : null;
    }

    // A volume that keeps none leaves it zero.
    static DateTimeOffset? Changed(byte[] basic) =>
        BitConverter.ToInt64(basic, 24) is > 0 and var time ? DateTimeOffset.FromFileTime(time).ToUniversalTime() : null;

    async ValueTask MoveFolder(FilePath from, FilePath to, string source, string target)
    {
        // An open child can prevent a rename. Retry only the same directory, including when it is a junction.
        var id = EntryId(source);
        var error = await Patiently(() =>
        {
            if (id is not null && EntryId(source) != id) return Unlinking.Changed;
            // Directory.Move compares how the two roots are written, and a share has a drive's letter beside its own name.
            return MoveFileExW(source, target, 0) ? 0 : Marshal.GetLastPInvokeError();
        }, code => id is not null && code is SharingViolation or AccessDenied, default);
        if (error == Unlinking.Changed) throw new FileFault(FileFaultKind.Taken, from, $"'{from}' changed during the move");
        if (error != 0) throw Failure(error is PathNotFound or 80 or 183 ? to : from, error);
    }

    /// <summary>A passing hold is waited out as a whole write's is, and a cancel stops the wait; a read-only file is refused at once;
    /// a tree goes in whole passes, the last refusal told, the tree perhaps part gone. A tree a distribution of Linux serves is deleted there.</summary>
    public async ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default, string? identity = null)
    {
        var native = Native(path);
        if (Attributes(path, native) is not { } first) return;
        var folder = first.HasFlag(FileAttributes.Directory);
        if (tree && folder && !first.HasFlag(FileAttributes.ReparsePoint) &&
            WslSites.Served(FolderInfo(native, default).Resolved ?? path, WslSites.Registered) is { } served)
        {
            ulong number;
            using (var there = CreateFileW(native, 0, Everything, IntPtr.Zero, FileMode.Open, BackupSemantics | OpenReparsePoint, IntPtr.Zero))
            {
                // One handle says that it is the folder meant and which number it has there.
                if (there.IsInvalid || !GetFileInformationByHandle(there, out var info)) throw Failure(path, Marshal.GetLastPInvokeError());
                if (identity is not null && EntryId(there) != identity) throw new FileFault(FileFaultKind.Taken, path, $"Different directory at '{path}'");
                number = (ulong)info.IndexHigh << 32 | info.IndexLow;
            }
            await WslSites.DeleteAsync(programs.Start, served.Site, served.There, path, number, ct);
            return;
        }
        if (identity is not null)
        {
            var pass = tree && folder ? Unlinking.Pass(native, ct, Listed, identity) : Unlinking.Changed;
            if (pass == Unlinking.Changed) throw new FileFault(FileFaultKind.Taken, path, $"Different directory at '{path}'");
            if (pass != 0) throw Failure(path, pass);
            return;
        }
        var id = folder && tree ? EntryId(native) : null;
        var error = await Patiently(() =>
        {
            if (Attributes(path, native) is not { } now) return 0;   // gone meanwhile
            if (now.HasFlag(FileAttributes.Directory) != folder || id is not null && EntryId(native) != id) return Unlinking.Changed;
            return folder && tree ? Unlinking.Pass(native, ct, Listed) : Unlinking.Entry(native, ignoreReadOnly: false, folder);
        }, code => code != Unlinking.Changed && (folder && tree
            ? Attributes(path, native) is not null
            : code is SharingViolation or AccessDenied && Attributes(path, native) is { } held && !held.HasFlag(FileAttributes.ReadOnly)), ct);
        if (error == Unlinking.Changed) throw new FileFault(FileFaultKind.Taken, path, $"'{path}' changed during deletion");
        if (error != 0) throw Failure(path, error);
    }

    /// <summary>64 KiB is the most the system takes over a network. A folder that a distribution of Linux serves is watched there: Windows opens it and
    /// then refuses to tell its changes.</summary>
    public IWatch Watch(FilePath folder, int most)
    {
        var watch = new Watching(folder, most);
        var native = Native(folder);
        // By its name alone: to look at the folder would start its distribution, and wait for it.
        if (WslSites.Served(folder, WslSites.Registered) is { } there) return WslSites.Watch(programs.Start, there.Site, there.There, folder, most, time);
        if (Attributes(folder, native) is not { } attributes) throw NotThere(folder);
        if (!attributes.HasFlag(FileAttributes.Directory)) throw new FileFault(FileFaultKind.Taken, folder, $"'{folder}' is a file");
        if (WslSites.Served(FolderInfo(native, default).Resolved ?? folder, WslSites.Registered) is { } served)   // a drive letter can lead there too
            return WslSites.Watch(programs.Start, served.Site, served.There, folder, most, time);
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
            if (Above() is { } above) tree.Disposed += (_, _) => above.Dispose();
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

        // The system follows a folder that is moved away by its handle and says nothing of it, while whoever watches means the one at this name. The names
        // in the folder above tell when it leaves and when one comes, and all of it is worth a look then. Its reader knows a folder by its identity and
        // watches another one afresh. A folder above that is closed to this user leaves the watch as the system gives it.
        FileSystemWatcher? Above()
        {
            if (Path.GetDirectoryName(native) is not { Length: > 0 } parent) return null;
            FileSystemWatcher? names = null;
            try
            {
                names = new(parent, Path.GetFileName(native)) { NotifyFilter = NotifyFilters.DirectoryName, InternalBufferSize = 4096 };
                names.Renamed += (_, _) => Guard(watch.Lose);
                names.Created += (_, _) => Guard(watch.Lose);
                names.EnableRaisingEvents = true;
                return names;
            }
            catch (Exception e) when (e is ArgumentException || Refusal(e))
            {
                names?.Dispose();
                return null;
            }
        }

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

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetVolumeInformationByHandleW(SafeFileHandle handle, char[]? label, uint labelSize, IntPtr serial, IntPtr longest, IntPtr flags,
        [Out] char[] system, uint systemSize);

    [DllImport("ntdll.dll")]
    static extern int NtQueryVolumeInformationFile(SafeFileHandle handle, [Out] long[] status, [Out] int[] info, uint size, int kind);
}
