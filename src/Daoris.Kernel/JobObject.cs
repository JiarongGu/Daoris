using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Kernel;

/// <summary>A Windows job object that holds a process and everything it starts, so ending it ends the tree. Closing the job ends
/// what is left, so a crashed host leaves no tree behind. A process is added while suspended (<see cref="Child"/>), so none escapes.</summary>
sealed class JobObject : IDisposable
{
    const int ExtendedLimitInformation = 9;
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

    /// <summary>Whether the process is in this job.</summary>
    public bool Holds(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return IsProcessInJob(process.SafeHandle, handle, out var inJob) && inJob;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    public void Terminate()
    {
        if (!handle.IsClosed) TerminateJobObject(handle, 1);
    }

    public void Dispose() => handle.Dispose();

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
    static extern bool IsProcessInJob(SafeProcessHandle process, SafeFileHandle job, [MarshalAs(UnmanagedType.Bool)] out bool result);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);
}
