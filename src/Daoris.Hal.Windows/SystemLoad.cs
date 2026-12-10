using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>The load contract on Windows: the machine's memory (`GlobalMemoryStatusEx`), its processor time and the busy part of
/// it (`GetSystemTimes`: kernel time holds idle time, so busy is kernel and user less idle; above 64 processors, those of
/// the reading thread's primary group), its processors in every group (`GetActiveProcessorCount`, whatever limits
/// Daoris's own process has), and a folder's volume by the path as written (`GetDiskFreeSpaceExW`, as this user has it).
/// Read at each call.</summary>
public sealed class SystemLoad : ILoad
{
    public MachineLoad Machine()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory) || !GetSystemTimes(out var idle, out var kernel, out var user)) throw new Win32Exception();
        var (busy, all) = Times(idle, kernel, user);
        return new((long)memory.TotalPhysical, (long)memory.AvailablePhysical, busy, all, Processors());
    }

    /// <summary>The machine's processors in every group, whatever limits this process has.</summary>
    internal static int Processors() => (int)GetActiveProcessorCount(AllProcessorGroups);

    /// <summary>The busy and the whole processor time from the system's times, in 100 ns ticks: its kernel time holds its idle time.</summary>
    internal static (TimeSpan Busy, TimeSpan All) Times(long idle, long kernel, long user) => (TimeSpan.FromTicks(kernel - idle + user), TimeSpan.FromTicks(kernel + user));

    public DiskSpace Disk(FilePath folder)
    {
        var path = SystemFiles.Native(folder);   // through the files' door: a trailing dot or space kept, a name Windows cannot hold a BadName
        if (!path.EndsWith('\\')) path += '\\';   // a share's name is read only with the separator after it
        if (GetDiskFreeSpaceExW(path, out var free, out var total, out _)) return new((long)total, (long)free);
        var error = Marshal.GetLastPInvokeError();
        throw Native.Failure(folder, error == Native.NotAFolder ? Native.PathNotFound : error, new Win32Exception(error));   // the system's own error inside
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
