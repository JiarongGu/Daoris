using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>`GetSystemTimes` kernel time holds idle time, and above 64 processors it counts the reading thread's primary group.</summary>
public sealed class SystemLoad : ILoad
{
    public MachineLoad Machine()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory) || !GetSystemTimes(out var idle, out var kernel, out var user)) throw new Win32Exception();
        var (busy, all) = Times(idle, kernel, user);
        return new((long)memory.TotalPhysical, (long)memory.AvailablePhysical, busy, all, Processors());
    }

    /// <summary>Not `Environment.ProcessorCount`, which this process's own limits shrink.</summary>
    internal static int Processors() => (int)GetActiveProcessorCount(AllProcessorGroups);

    internal static (TimeSpan Busy, TimeSpan All) Times(long idle, long kernel, long user) => (TimeSpan.FromTicks(kernel - idle + user), TimeSpan.FromTicks(kernel + user));

    public DiskSpace Disk(FilePath folder)
    {
        var path = SystemFiles.Native(folder);
        if (!path.EndsWith('\\')) path += '\\';   // a share's name is read only with the separator after it
        if (GetDiskFreeSpaceExW(path, out var free, out var total, out _)) return new((long)total, (long)free);
        var error = Marshal.GetLastPInvokeError();
        throw Native.Failure(folder, error == Native.NotAFolder ? Native.PathNotFound : error, new Win32Exception(error));
    }

    const ushort AllProcessorGroups = 0xFFFF;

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

    [DllImport("kernel32.dll")]
    static extern uint GetActiveProcessorCount(ushort group);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetDiskFreeSpaceExW(string folder, out ulong freeToCaller, out ulong total, out ulong free);
}
