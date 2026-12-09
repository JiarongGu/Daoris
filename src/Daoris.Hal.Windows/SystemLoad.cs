using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>The load contract on Windows: the machine's memory (`GlobalMemoryStatusEx`), its processor time and the busy part of
/// it (`GetSystemTimes`: kernel time holds idle time, so busy is kernel and user less idle), and a folder's volume
/// (`GetDiskFreeSpaceExW`, what this user may still write). Read at each call, on the clock given.</summary>
public sealed class SystemLoad(TimeProvider time) : ILoad
{
    public SystemLoad() : this(TimeProvider.System) { }

    public MachineLoad Machine()
    {
        var at = time.GetElapsedTime(0, time.GetTimestamp());
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory) || !GetSystemTimes(out var idle, out var kernel, out var user)) throw new Win32Exception();
        return new(at, (long)memory.TotalPhysical, (long)memory.AvailablePhysical, TimeSpan.FromTicks(kernel - idle + user), TimeSpan.FromTicks(kernel + user),
            Environment.ProcessorCount);
    }

    public DiskSpace Disk(FilePath folder)
    {
        var path = WindowsPaths.Plain(folder);
        if (!path.EndsWith('\\')) path += '\\';   // a share's name is read only with the separator after it
        if (GetDiskFreeSpaceExW(path, out var free, out var total, out _)) return new((long)total, (long)free);
        var error = Marshal.GetLastPInvokeError();
        throw error is 2 or 3 or 267 ? new DirectoryNotFoundException($"'{folder}' is not a folder") : new IOException($"'{folder}': {new Win32Exception(error).Message}", new Win32Exception(error));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetDiskFreeSpaceExW(string folder, out ulong freeToCaller, out ulong total, out ulong free);
}
