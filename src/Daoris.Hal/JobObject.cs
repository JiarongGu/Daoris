using System.Diagnostics;
using System.Runtime.InteropServices;
using Daoris.Kernel;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal;

/// <summary>A Windows job object that holds a process and everything it starts, so ending it ends the tree. Closing the job ends
/// what is left, so a crashed host leaves no tree behind. A process is added while suspended (<see cref="Child"/>), so none escapes.</summary>
sealed class JobObject : IDisposable
{
    const int ExtendedLimitInformation = 9, AccountingInformation = 1;
    const uint KillOnClose = 0x2000;

    readonly SafeFileHandle handle;

    JobObject(SafeFileHandle handle) => this.handle = handle;

    public static JobObject? Create()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var handle = CreateJobObject(IntPtr.Zero, null);
        var info = new ExtendedLimits { Basic = new BasicLimits { LimitFlags = KillOnClose } };
        var size = Marshal.SizeOf<ExtendedLimits>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, buffer, false);
            if (!SetInformationJobObject(handle, ExtendedLimitInformation, buffer, (uint)size)) { handle.Dispose(); return null; }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return new JobObject(handle);
    }

    public bool Add(SafeProcessHandle process) => AssignProcessToJobObject(handle, process);

    public void Terminate()
    {
        if (!handle.IsClosed) TerminateJobObject(handle, 1);
    }

    public void Dispose()
    {
        lock (handle) handle.Dispose();
    }

    /// <summary>What the job's processes have used so far: the job's peak memory and the processor time of every process it held; null once the job is closed.</summary>
    public ProcessUsage? Read()
    {
        lock (handle)
        {
            if (handle.IsClosed) return null;
            var peak = Query<ExtendedLimits>(ExtendedLimitInformation);
            var time = Query<BasicAccounting>(AccountingInformation);
            return peak is { } p && time is { } t ? new ProcessUsage((long)(ulong)p.PeakJobMemoryUsed, TimeSpan.FromTicks(t.TotalUserTime + t.TotalKernelTime)) : null;
        }
    }

    T? Query<T>(int infoClass) where T : struct
    {
        var size = Marshal.SizeOf<T>();
        var buffer = Marshal.AllocHGlobal(size);
        try { return QueryInformationJobObject(handle, infoClass, buffer, (uint)size, out _) ? Marshal.PtrToStructure<T>(buffer) : null; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicAccounting
    {
        public long TotalUserTime, TotalKernelTime, ThisPeriodTotalUserTime, ThisPeriodTotalKernelTime;
        public uint TotalPageFaultCount, TotalProcesses, ActiveProcesses, TotalTerminatedProcesses;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool QueryInformationJobObject(SafeFileHandle job, int infoClass, IntPtr info, uint length, out uint returned);

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, IntPtr info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);
}
