using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>The files contract over .NET's own file calls. Every open shares reading, writing and deleting, so a reader never
/// refuses a whole write's replace. The true name is the system's (`GetFinalPathNameByHandleW`), which .NET does not offer.</summary>
public sealed class SystemFiles : IFiles
{
    const FileShare Everything = FileShare.ReadWrite | FileShare.Delete;

    static string Native(FilePath path) => path.Text.Replace('/', '\\');

    public async ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default)
    {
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
        try { return new FileStream(Native(path), FileMode.Open, FileAccess.Read, Everything, 4096, FileOptions.Asynchronous); }
        catch (UnauthorizedAccessException) when (Directory.Exists(Native(path))) { throw new IOException($"'{path}' is a folder"); }
    }

    public async ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default)
    {
        var target = Native(path);
        var folder = Native(path.Parent ?? throw new IOException($"'{path}' is a root"));
        if (Directory.Exists(folder))
            foreach (var stale in Directory.EnumerateFiles(folder, $".{path.Name}.*.tmp"))
                if (TempNames.IsTempOf(Path.GetFileName(stale), path.Name))
                    try { File.Delete(stale); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // a live writer holds it

        // One handle writes the temp, flushes it to the disk and renames itself over the file. The rename has POSIX semantics, so a
        // reader holding the old file keeps it while the name moves to the new one; a volume that cannot falls back to a plain replace.
        var temp = Path.Combine(folder, TempNames.For(path.Name));
        var handle = CreateFileW(temp, GenericWrite | DeleteAccess, FileShare.None, IntPtr.Zero, FileMode.CreateNew, 0, IntPtr.Zero);
        if (handle.IsInvalid) throw Failure(path, Marshal.GetLastPInvokeError());
        bool renamed;
        try
        {
            await RandomAccess.WriteAsync(handle, content, 0, ct);
            if (!FlushFileBuffers(handle)) throw Failure(path, Marshal.GetLastPInvokeError());
            renamed = RenameOver(handle, target);
        }
        catch
        {
            handle.Dispose();
            Discard(temp);
            throw;
        }
        handle.Dispose();
        if (renamed) return;
        try { File.Move(temp, target, overwrite: true); }
        catch
        {
            Discard(temp);
            throw;
        }
    }

    static void Discard(string temp)
    {
        try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // FILE_RENAME_INFO for FileRenameInfoEx: the flags (a DWORD padded to the handle's alignment), the root handle (none), the
    // name's length in bytes, then the name and its terminating zero.
    static bool RenameOver(SafeFileHandle handle, string target)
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
            Marshal.WriteInt32(info, 0, ReplaceIfExists | PosixSemantics);
            Marshal.WriteIntPtr(info, rootAt, IntPtr.Zero);
            Marshal.WriteInt32(info, lengthAt, bytes);
            Marshal.Copy(target.ToCharArray(), 0, info + nameAt, target.Length);
            Marshal.WriteInt16(info, nameAt + bytes, 0);
            if (SetFileInformationByHandle(handle, FileRenameInfoEx, info, (uint)size)) return true;
            var error = Marshal.GetLastPInvokeError();
            if (error is InvalidParameter or NotSupported) return false;   // a volume without POSIX renames: the plain replace follows
            throw Failure(FilePath.Parse(target), error);
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    static Exception Failure(FilePath path, int error) => error switch
    {
        NotFound => new FileNotFoundException($"'{path}' is not there", path.Text),
        PathNotFound => new DirectoryNotFoundException($"'{path.Parent}' is not a folder"),
        AccessDenied => new UnauthorizedAccessException($"'{path}' is not open to Daoris", new Win32Exception(error)),
        _ => new IOException($"'{path}': {new Win32Exception(error).Message}", new Win32Exception(error)),
    };

    public ValueTask<Entry?> StatAsync(FilePath path)
    {
        var native = Native(path);
        Entry? entry = File.Exists(native) ? Of(path, new FileInfo(native)) : Directory.Exists(native) ? Of(path, new DirectoryInfo(native)) : null;
        return ValueTask.FromResult(entry);
    }

    public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => List(folder).ToAsyncEnumerable();

    IEnumerable<Entry> List(FilePath folder)
    {
        var native = Native(folder);
        if (!Directory.Exists(native)) throw new DirectoryNotFoundException($"'{folder}' is not a folder");
        foreach (var info in new DirectoryInfo(native).EnumerateFileSystemInfos()) yield return Of(folder / info.Name, info);
    }

    public ValueTask CreateFolderAsync(FilePath folder)
    {
        Directory.CreateDirectory(Native(folder));
        return ValueTask.CompletedTask;
    }

    public ValueTask MoveAsync(FilePath from, FilePath to)
    {
        if (Directory.Exists(Native(from))) Directory.Move(Native(from), Native(to));
        else File.Move(Native(from), Native(to), overwrite: true);
        return ValueTask.CompletedTask;
    }

    public ValueTask DeleteAsync(FilePath path, bool tree = false)
    {
        var native = Native(path);
        if (File.Exists(native)) File.Delete(native);
        else if (Directory.Exists(native)) Directory.Delete(native, tree);
        return ValueTask.CompletedTask;
    }

    public ValueTask<FilePath> TrueNameAsync(FilePath path)
    {
        using var handle = CreateFileW(Native(path), 0, Everything, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error is NotFound or PathNotFound) throw new FileNotFoundException($"'{path}' is not there", path.Text);
            throw new IOException($"'{path}' cannot be opened", new Win32Exception(error));
        }
        var name = new StringBuilder(512);
        var length = GetFinalPathNameByHandleW(handle, name, name.Capacity, 0);
        if (length > name.Capacity)
        {
            name.Capacity = (int)length;
            length = GetFinalPathNameByHandleW(handle, name, name.Capacity, 0);
        }
        if (length == 0) throw new IOException($"'{path}' has no name the system gives", new Win32Exception(Marshal.GetLastPInvokeError()));
        return ValueTask.FromResult(FilePath.Parse(name.ToString(0, (int)length)));
    }

    static Entry Of(FilePath path, FileSystemInfo info) =>
        info is FileInfo file ? new(path, EntryKind.File, file.Length, file.LastWriteTimeUtc) : new(path, EntryKind.Folder, 0, info.LastWriteTimeUtc);

    const int NotFound = 2, PathNotFound = 3, AccessDenied = 5, NotSupported = 50, InvalidParameter = 87;
    const int FileRenameInfoEx = 22, ReplaceIfExists = 0x1, PosixSemantics = 0x2;
    const uint BackupSemantics = 0x02000000;   // opens a folder as well as a file
    const uint GenericWrite = 0x40000000, DeleteAccess = 0x00010000;   // DELETE lets the handle rename its own file

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, IntPtr info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FlushFileBuffers(SafeFileHandle handle);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder name, int size, uint flags);
}
