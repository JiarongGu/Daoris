using System.ComponentModel;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Hal.Windows;

/// <summary>The processes contract on Windows. A program is made inside a kill-on-close job named at its creation
/// (`PROC_THREAD_ATTRIBUTE_JOB_LIST`), so there is no moment it or anything it starts is outside the job, and inherits
/// exactly its three pipe ends (`PROC_THREAD_ATTRIBUTE_HANDLE_LIST`), so no start of Daoris's hands another program a
/// pipe end. Its environment is exactly the one given. Its end is its own process's end, told by a wait on its
/// handle; the job is ended then, so what it started is ended with it. Daoris's ends of the pipes are asynchronous named pipes open to
/// this user. `System.Diagnostics.Process` starts no process in a job and lists no handles, hence the system's calls.
/// A start elsewhere in the host that inherits every handle (`Process.Start`) during one of these starts can still take
/// a pipe end: Daoris starts its programs here only. The ask is sent by <see cref="Breaker"/> in the helper the
/// composing host names, its own file by full path (the start runs under the tree's lock), or skipped where it names
/// none; the helper's arguments only start the host, the verb follows them as the host's first. A group's place is a
/// job of its own, nested in its outer group's until disposal: a program is made in each job around it, listed
/// outermost first, its tree's last. A reading is the job's own accounting, which keeps what its ended processes used.
/// A group's caps are its job's limits: a memory notice its notification limit (the one the system promises to tell), a
/// process cap its hard limit, a processor share its hard rate (<see cref="JobRates"/>); the groups' jobs' notices come
/// to one completion port, read by one thread.</summary>
public sealed partial class SystemProcesses(StartSpec? helper = null, TimeProvider? clock = null) : IProcesses
{
    readonly StartSpec? helper = helper;
    readonly TimeProvider clock = clock ?? TimeProvider.System;

    /// <summary>A job of its own that only disposal ends, each program in it in its own as well: a kill ends a tree's job, never one
    /// a start goes into next (a job ending, or one above it, takes no new process until it has ended).</summary>
    public IGroup OpenGroup() => new Group(new JobPlace(this, null), this, clock);

    public IReadOnlyDictionary<string, string> RequiredEnvironment => Required;

    /// <summary>Windows looks a variable up ignoring case, and its environment block holds one of each such name (<see cref="CommandLines"/>).</summary>
    public StringComparison VariableNames => StringComparison.OrdinalIgnoreCase;

    static readonly IReadOnlyDictionary<string, string> Required = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["SystemRoot"] = Path.GetDirectoryName(Environment.SystemDirectory)!,
    }.AsReadOnly();

    public StartResult Start(StartSpec spec) => Start(spec, around: [], capped: false);

    /// <summary>A start in the jobs around it, outermost first.</summary>
    StartResult Start(StartSpec spec, IReadOnlyList<SafeFileHandle> around, bool capped)
    {
        string folder;
        try { folder = WindowsPaths.Readable(spec.WorkingFolder); }
        catch (ArgumentException e) { return new StartResult.NotStarted(StartFailure.NoWorkingFolder, e.Message); }
        if (FolderProblem(folder, spec.WorkingFolder) is { } notStarted) return notStarted;
        if (spec.Unrepresentable() is { } why) return new StartResult.NotStarted(StartFailure.Unrepresentable, why);
        if (ProgramSearch.Find(spec.Program, spec.Environment, folder, File.Exists) is not { } file)
            return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is not on the path given, nor a file");
        return CommandLines.For(file, spec.Arguments, spec.Environment, folder, Environment.SystemDirectory) switch
        {
            CommandLines.Plan.Run run => Launch(file, run, folder, this, around, capped),
            CommandLines.Plan.Refused refused => new StartResult.NotStarted(refused.Why, refused.Detail),
            _ => throw new InvalidOperationException("a plan is a run or a refusal"),
        };
    }

    static StartResult.NotStarted? FolderProblem(string folder, FilePath given)
    {
        try { return File.GetAttributes(folder).HasFlag(FileAttributes.Directory) ? null : new(StartFailure.NoWorkingFolder, $"'{given}' is a file"); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(StartFailure.NoWorkingFolder, $"'{given}' is not there"); }
        catch (UnauthorizedAccessException) { return new(StartFailure.Denied, $"'{given}' is not open to Daoris"); }
        catch (IOException e) { return new(StartFailure.NoWorkingFolder, $"'{given}': {e.Message}"); }   // a share out of reach, say
    }

    static StartResult Launch(string file, CommandLines.Plan.Run run, string folder, SystemProcesses processes, IReadOnlyList<SafeFileHandle> around, bool capped)
    {
        var owned = new List<IDisposable>();   // released on every way out but a start, whose tree takes what it needs
        IntPtr handles = IntPtr.Zero, jobs = IntPtr.Zero, attributes = IntPtr.Zero, environment = IntPtr.Zero;
        var listed = false;
        var held = new List<SafeHandle>();   // each job named in the list, kept open until the process is made
        SafeFileHandle? job = null;
        try
        {
            job = CreateJobObjectW(IntPtr.Zero, null);
            owned.Add(job);
            if (job.IsInvalid || !KillOnClose(job)) throw new Win32Exception();
            var (input, childInput) = Pair(PipeDirection.Out, owned);
            var (output, childOutput) = Pair(PipeDirection.In, owned);
            var (error, childError) = Pair(PipeDirection.In, owned);

            IntPtr[] inherited = [childInput.DangerousGetHandle(), childOutput.DangerousGetHandle(), childError.DangerousGetHandle()];
            foreach (var end in inherited)
                if (!SetHandleInformation(end, InheritFlag, InheritFlag)) throw new Win32Exception();
            handles = Marshal.AllocHGlobal(IntPtr.Size * inherited.Length);
            Marshal.Copy(inherited, 0, handles, inherited.Length);
            SafeFileHandle[] chain = [.. around, job];   // outermost first: each job is empty or already inside the one before
            jobs = Marshal.AllocHGlobal(IntPtr.Size * chain.Length);
            for (var at = 0; at < chain.Length; at++)
            {
                var holding = false;
                chain[at].DangerousAddRef(ref holding);
                if (holding) held.Add(chain[at]);
                Marshal.WriteIntPtr(jobs, at * IntPtr.Size, chain[at].DangerousGetHandle());
            }
            var size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size);
            attributes = Marshal.AllocHGlobal(size);
            if (!InitializeProcThreadAttributeList(attributes, 2, 0, ref size)) throw new Win32Exception();
            listed = true;
            if (!UpdateProcThreadAttribute(attributes, 0, HandleListAttribute, handles, IntPtr.Size * inherited.Length, IntPtr.Zero, IntPtr.Zero)
                || !UpdateProcThreadAttribute(attributes, 0, JobListAttribute, jobs, IntPtr.Size * chain.Length, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception();
            var startup = new StartupInfoEx { AttributeList = attributes };
            startup.StartupInfo.Size = Marshal.SizeOf<StartupInfoEx>();
            startup.StartupInfo.Flags = UseStdHandles;
            (startup.StartupInfo.StdInput, startup.StartupInfo.StdOutput, startup.StartupInfo.StdError) = (inherited[0], inherited[1], inherited[2]);
            environment = Marshal.StringToHGlobalUni(run.Environment);

            if (!CreateProcessW(run.Application, new StringBuilder(run.CommandLine), IntPtr.Zero, IntPtr.Zero, true,
                    UnicodeEnvironment | NoWindow | ExtendedStartupInfoPresent, environment, folder, ref startup, out var made))
            {
                var failure = Marshal.GetLastPInvokeError();
                var why = Why(failure) is StartFailure.AtCap && !capped ? StartFailure.System : Why(failure);   // a quota, with no process cap around it
                return new StartResult.NotStarted(why, $"'{file}' did not start: {new Win32Exception(failure).Message.Replace("%1", file)}");
            }
            CloseHandle(made.Thread);
            var process = new SafeProcessHandle(made.Process, true);
            foreach (var mine in new IDisposable[] { job, input, output, error }) owned.Remove(mine);   // the tree's now; the child ends stay to go
            return new StartResult.Started(new SystemTree(made.ProcessId, process, job, input, output, error, processes));
        }
        catch (Exception e) when (e is Win32Exception or IOException or TimeoutException or UnauthorizedAccessException)
        {
            return new StartResult.NotStarted(StartFailure.System, $"'{file}' could not be made ready to start: {e.Message}");
        }
        finally
        {
            foreach (var mine in owned) mine.Dispose();   // the program holds its own pipe ends; ours go, so its output ends when it does
            if (listed) DeleteProcThreadAttributeList(attributes);
            if (attributes != IntPtr.Zero) Marshal.FreeHGlobal(attributes);
            if (handles != IntPtr.Zero) Marshal.FreeHGlobal(handles);
            if (jobs != IntPtr.Zero) Marshal.FreeHGlobal(jobs);
            foreach (var handle in held) handle.DangerousRelease();
            if (environment != IntPtr.Zero) Marshal.FreeHGlobal(environment);
        }
    }

    static StartFailure Why(int error) => error switch
    {
        1816 => StartFailure.AtCap,   // a job's process limit, or another of the system's quotas
        NotFound or PathNotFound => StartFailure.NotFound,
        AccessDenied => StartFailure.Denied,
        129 or 193 or 216 => StartFailure.NotRunnable,   // a file the system cannot run as a program
        206 => StartFailure.Unrepresentable,              // the command line or a name past the system's length
        NotAFolder => StartFailure.NoWorkingFolder,
        _ => StartFailure.System,
    };

    /// <summary>One pipe, both ends added to <paramref name="owned"/>: Daoris's, asynchronous, open to this user, holding 64 KiB
    /// each way (with none, every write waits for a read, and a program writing one stream while Daoris reads the other
    /// would wait for ever); and the program's, opened as `CreatePipe` opens its own (a reading end may also set its pipe's
    /// state, as runtimes that make their input non-blocking do).</summary>
    static (NamedPipeServerStream Ours, SafeFileHandle Theirs) Pair(PipeDirection ours, List<IDisposable> owned)
    {
        var name = $"daoris-{Environment.ProcessId}-{Guid.NewGuid():N}";
        var server = new NamedPipeServerStream(name, ours, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, Buffer, Buffer);
        owned.Add(server);
        var connecting = server.WaitForConnectionAsync();
        var access = ours == PipeDirection.Out ? GenericRead | FileWriteAttributes : GenericWrite | FileReadAttributes;
        var client = CreateFileW(@"\\.\pipe\" + name, access, FileShare.None, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        owned.Add(client);
        if (client.IsInvalid) throw new Win32Exception();
        connecting.GetAwaiter().GetResult();
        return (server, client);
    }

    internal static void Terminate(SafeFileHandle job)
    {
        if (!TerminateJobObject(job, KillCode)) throw new Win32Exception();
    }

    // A program that crashes ends at once rather than waiting on an error dialog nobody sees (libuv sets it too).
    static bool KillOnClose(SafeFileHandle job) =>
        Set(job, ExtendedLimitInformation, new ExtendedLimits { Basic = new BasicLimits { LimitFlags = KillOnJobClose | DieOnUnhandledException } });

    static bool Set<T>(SafeFileHandle job, int infoClass, T value) where T : struct
    {
        var size = Marshal.SizeOf<T>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(value, buffer, false);
            return SetInformationJobObject(job, infoClass, buffer, (uint)size);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>What a job's processes have used, its ended ones and its nested jobs' included: memory now and at peak as the
    /// job counts its commit (`JobObjectMemoryUsageInformation`, the system's own class, which the SDK lists only as reserved;
    /// the measure a notice is weighed against), its processor time and its processes alive.</summary>
    static Usage Measuring(SafeFileHandle job)
    {
        var size = Math.Max(Marshal.SizeOf<BasicAccounting>(), 2 * sizeof(ulong));
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!QueryInformationJobObject(job, MemoryUsageInformation, buffer, 2 * sizeof(ulong), out _)) throw new Win32Exception();
            var (memory, peak) = (Marshal.ReadInt64(buffer), Marshal.ReadInt64(buffer, sizeof(ulong)));
            if (!QueryInformationJobObject(job, AccountingInformation, buffer, (uint)size, out _)) throw new Win32Exception();
            var accounting = Marshal.PtrToStructure<BasicAccounting>(buffer);
            return new(memory, peak, TimeSpan.FromTicks(accounting.TotalUserTime + accounting.TotalKernelTime), (int)accounting.ActiveProcesses);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>A started program and its job. When the program ends, its job is ended with whatever it left running, and its
    /// end is told with its code, not waiting to see the last of them gone. A kill ends the job, unless the program has already ended.</summary>
    sealed class SystemTree : ITree
    {
        readonly object gate = new();
        readonly SafeProcessHandle process;
        readonly SafeFileHandle job;
        readonly TaskCompletionSource<Exit> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly ProcessWait signal;
        readonly RegisteredWaitHandle wait;
        readonly SystemProcesses processes;
        // killed: by Daoris, not the tree's end with its root; over: the root has ended; lost: its last reading failed
        bool over, disposed, killed, asked, lost;
        ITree? helper;
        Usage? last;   // what it had used, read as it was disposed
        Task? disposing;   // one disposal, which a second awaits

        public SystemTree(int id, SafeProcessHandle process, SafeFileHandle job, Stream input, Stream output, Stream error, SystemProcesses processes)
        {
            (Id, this.process, this.job, Input, Output, Error, this.processes) = (id, process, job, input, output, error, processes);
            Exited = ended.Task;
            signal = new ProcessWait(process);
            wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => RootEnded(), null, Timeout.Infinite, executeOnlyOnce: true);
        }

        public int Id { get; }
        public Stream Input { get; }
        public Stream Output { get; }
        public Stream Error { get; }
        public Task<Exit> Exited { get; }

        public Usage Measure()
        {
            lock (gate)
                return last ?? (lost ? throw new InvalidOperationException("the tree has ended and its last reading failed")
                    : Measuring(job));
        }

        // The end, told as the root's wait fires, its kind from what Daoris did, fixed in the hold of the gate that reads the
        // code (an ask after the program ended by itself does not make it stopped): killed when it killed and the program
        // carries its code (the system keeps a code a program set first, so a kill landing as the program ends by itself leaves
        // the program's own); stopped once the ask's helper started; else finished.
        void RootEnded()
        {
            Exit end;
            lock (gate)
            {
                var code = GetExitCodeProcess(process, out var exit) ? unchecked((int)exit) : -1;
                over = true;
                try { Terminate(job); }
                catch (Win32Exception) { CloseJob(); }   // the tree's kill-on-close still ends what the root left
                try { helper?.Kill(); }
                catch (Win32Exception) { }   // its disposal asks again
                end = new(killed && code == unchecked((int)KillCode) ? ExitKind.Killed : asked ? ExitKind.Stopped : ExitKind.Finished, code);
            }
            ended.TrySetResult(end);
        }

        public void Killing()
        {
            lock (gate) if (!over) killed = true;   // the group's job supplies the kill code
        }

        /// <summary>Ends the job while anything of the tree may run, the root's end or not: a program that already ended keeps
        /// its own code, so the end is still told as its own.</summary>
        public void Kill()
        {
            lock (gate)
                if (!disposed && !over)
                {
                    Terminate(job);
                    killed = true;
                }
        }

        public void RequestStop()
        {
            lock (gate)
            {
                if (over || disposed || killed || asked || processes.helper is not { } spec) return;
                if (signal.WaitOne(0)) return;   // the root ended, its end not yet told
                try
                {
                    string[] ask = [Breaker.Verb, Text(Id), Text(Environment.ProcessId)];
                    var start = processes.Start(spec with { Arguments = [.. spec.Arguments, .. ask] }, around: [], capped: false);
                    if (start is StartResult.Started { Tree: var started }) (asked, helper) = (true, started);
                }
                catch (Exception) { }   // a courtesy: it never throws
            }
        }

        static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);

        public ValueTask DisposeAsync()
        {
            lock (gate)
            {
                if (disposing is null or { IsFaulted: true }) disposing = Task.Run(Disposing);
                return new(disposing);
            }
        }

        async Task Disposing()
        {
            Kill();
            await new GroupDeadline(processes.clock).WaitAsync(Exited);
            ITree? sending;
            lock (gate)
            {
                disposed = true;
                sending = helper;
            }
            try
            {
                if (sending is not null) await sending.DisposeAsync();   // before the root's handle goes: its id is the root's only while held
            }
            catch (Exception) { }   // the ask's helper is a courtesy
            finally
            {
                wait.Unregister(null);
                signal.Dispose();
                await Input.DisposeAsync();
                await Output.DisposeAsync();
                await Error.DisposeAsync();
                process.Dispose();
                lock (gate) CloseJob();
            }
        }

        void CloseJob()
        {
            if (job.IsClosed) return;
            try { last = Measuring(job); }
            catch (Win32Exception) { lost = true; }   // kept for Measure
            finally { job.Dispose(); }
        }
    }

    /// <summary>A wait borrowing a tree's process handle or owning the handle opened for a group.</summary>
    sealed class ProcessWait : WaitHandle
    {
        public ProcessWait(SafeProcessHandle process) => SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false);
        public ProcessWait(SafeWaitHandle process) => SafeWaitHandle = process;
    }

    const int HandleListAttribute = 0x00020002, JobListAttribute = 0x0002000D, UseStdHandles = 0x00000100;
    const uint ExtendedStartupInfoPresent = 0x00080000, UnicodeEnvironment = 0x00000400, NoWindow = 0x08000000, InheritFlag = 1;
    const uint FileReadAttributes = 0x0080, FileWriteAttributes = 0x0100;
    const int AccountingInformation = 1, AssociateCompletionPortInformation = 7, ExtendedLimitInformation = 9, Buffer = 1 << 16;
    const int NotificationLimitInformation = 12, LimitViolationInformation = 13, CpuRateControlInformation = 15, MemoryUsageInformation = 28;
    const uint KillOnJobClose = 0x2000, DieOnUnhandledException = 0x400, ActiveProcess = 0x8, JobMemory = 0x200;
    const uint ActiveProcessLimitReached = 3, NewProcess = 6, NotificationLimitReached = 11;   // a job's notices
    const uint Synchronize = 0x100000, QueryLimitedInformation = 0x1000;
    const uint RateEnable = 0x1, RateHardCap = 0x4;
    const uint KillCode = 0xDA0510FF;   // the code a kill gives: no program's own

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, Reserved2Size;
        public IntPtr Reserved2, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public IntPtr AttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation
    {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }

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

    [StructLayout(LayoutKind.Sequential)]
    struct BasicAccounting
    {
        public long TotalUserTime, TotalKernelTime, ThisPeriodTotalUserTime, ThisPeriodTotalKernelTime;
        public uint TotalPageFaultCount, TotalProcesses, ActiveProcesses, TotalTerminatedProcesses;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NotificationLimits
    {
        public ulong IoReadBytesLimit, IoWriteBytesLimit;
        public long PerJobUserTimeLimit;
        public ulong JobMemoryLimit;
        public int RateControlTolerance, RateControlToleranceInterval;
        public uint LimitFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct LimitViolation
    {
        public uint LimitFlags, ViolationLimitFlags;
        public ulong IoReadBytes, IoReadBytesLimit, IoWriteBytes, IoWriteBytesLimit;
        public long PerJobUserTime, PerJobUserTimeLimit;
        public ulong JobMemory, JobMemoryLimit;
        public int RateControlTolerance, RateControlToleranceLimit;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CpuRate
    {
        public uint Flags, Rate;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AssociatePort
    {
        public IntPtr CompletionKey, CompletionPort;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returnSize);

    [DllImport("kernel32.dll")]
    static extern void DeleteProcThreadAttributeList(IntPtr list);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateProcessW(string? application, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment, string? directory, ref StartupInfoEx startup, out ProcessInformation information);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeWaitHandle OpenProcess(uint access, bool inherit, int id);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool IsProcessInJob(SafeWaitHandle process, SafeFileHandle job, out bool inJob);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, IntPtr info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool QueryInformationJobObject(SafeFileHandle job, int infoClass, IntPtr info, uint length, out uint returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr CreateIoCompletionPort(IntPtr file, IntPtr existingPort, UIntPtr key, uint threads);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetQueuedCompletionStatus(IntPtr port, out uint bytes, out nuint key, out IntPtr overlapped, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool PostQueuedCompletionStatus(IntPtr port, uint bytes, nuint key, IntPtr overlapped);
}
