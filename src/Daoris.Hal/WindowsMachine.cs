using System.Runtime.InteropServices;
using Daoris.Kernel;

namespace Daoris.Hal;

/// <summary>The Windows reading, by three system calls and no dependency: free memory is the lower of free physical memory and free commit (what the old
/// measure judged on), the idle share is read between two readings of the system times, and the disk is the drive's free space.</summary>
public sealed class WindowsMachine : IMachine
{
    /// <summary>Two samplings are never closer than this: a share over less is noise, and the last one stands.</summary>
    static readonly TimeSpan Apart = TimeSpan.FromMilliseconds(500);

    readonly object sync = new();
    readonly Func<(ulong Idle, ulong Kernel, ulong User)?> times;
    readonly Func<DateTimeOffset> clock;
    (ulong Idle, ulong Total)? last;
    double? share;
    DateTimeOffset sampled;

    /// <param name="times">The system times (idle, kernel, user); none gives the machine's own. A test gives a source it sets.</param>
    /// <param name="now">The clock the samplings are spaced by; none gives the system's.</param>
    public WindowsMachine(Func<(ulong Idle, ulong Kernel, ulong User)?>? times = null, Func<DateTimeOffset>? now = null)
    {
        this.times = times ?? (() => GetSystemTimes(out var idle, out var kernel, out var user) ? (idle, kernel, user) : null);
        clock = now ?? (() => DateTimeOffset.UtcNow);
    }

    public Reading Read()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        long? free = GlobalMemoryStatusEx(ref memory) ? (long)Math.Min(memory.AvailPhys, memory.AvailPageFile) : null;
        lock (sync)
        {
            var now = clock();
            if (now - sampled >= Apart && times() is var (idle, kernel, user))
            {
                var (i, t) = (idle, kernel + user);   // the kernel's time includes the idle's
                if (last is { } before && t > before.Total) share = Math.Clamp((double)(i - before.Idle) / (t - before.Total), 0, 1);
                last = (i, t);
                sampled = now;
            }
            return new Reading(free, share * Environment.ProcessorCount, Environment.ProcessorCount, share is null ? null : sampled);
        }
    }

    public long? DiskFree(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace; }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
}
