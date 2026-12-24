using System.ComponentModel;
using System.Globalization;
using System.IO.Pipes;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>The processes contract on Windows. A program is made inside a kill-on-close job named at its creation
/// (`PROC_THREAD_ATTRIBUTE_JOB_LIST`), so there is no moment it or anything it starts is outside the job, and inherits
/// exactly its three pipe ends (`PROC_THREAD_ATTRIBUTE_HANDLE_LIST`), so no start of Daoris's hands another program a
/// pipe end. Its environment is exactly the one given. Its end is its own process's end, told by a wait on its
/// handle; the job is ended then, so what it started is ended with it. Daoris's ends of the pipes are asynchronous named pipes open to
/// this user. `System.Diagnostics.Process` starts no process in a job and lists no handles, hence the system's calls.
/// A start elsewhere in the host that inherits every handle (`Process.Start`) during one of these starts can still take
/// a pipe end: Daoris starts its programs here only. An ask is sent by <see cref="Breaker"/> in the helper, the composing
/// program started again (<see cref="Enter"/>); where none is named no ask goes out. A group's place is a job around
/// its programs' own, and its reading that job's accounting, which keeps what its ended processes used. It knows no
/// <see cref="ISites">site</see>: who has some puts them over this.</summary>
public sealed partial class SystemProcesses : IProcesses
{
    readonly TimeProvider clock;
    StartSpec? helper;

    /// <param name="helper">The program that sends the asks: its file by full path (it starts under the tree's lock) and the arguments that start it
    /// at all. The helper's verb follows them as its own first. <see cref="Enter"/> names the program it is called in.</param>
    public SystemProcesses(StartSpec? helper = null, TimeProvider? clock = null) => (this.helper, this.clock) = (helper, clock ?? TimeProvider.System);

    /// <summary>The first thing a program's entry does with its arguments, before any lock, log or window (<see cref="IPlatform.Enter"/>): the code to
    /// return where it was started again to send an ask, or none, and asks go out through this same program from now on.</summary>
    public int? Enter(IReadOnlyList<string> arguments)
    {
        if (arguments is [Breaker.Verb, ..]) return Breaker.Run(arguments);
        helper = Breaker.ThisProgram();
        return null;
    }

    public IGroup OpenGroup() => new Group(new JobPlace(this), clock);

    public IReadOnlyDictionary<string, string> RequiredEnvironment => Required;

    /// <summary>Windows looks a variable up ignoring case, and its environment block holds one of each such name (<see cref="CommandLines"/>).</summary>
    public StringComparison VariableNames => StringComparison.OrdinalIgnoreCase;

    static readonly IReadOnlyDictionary<string, string> Required = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["SystemRoot"] = Path.GetDirectoryName(Environment.SystemDirectory)!,
    }.AsReadOnly();

    public StartResult Start(StartSpec spec) => Start(spec, group: null);

    StartResult Start(StartSpec spec, SafeFileHandle? group)
    {
        if (spec.Site is { } site) return new StartResult.NotStarted(StartFailure.NotFound, $"'{site}' is not on this computer");
        string folder;
        try { folder = WindowsPaths.Readable(spec.WorkingFolder); }
        catch (ArgumentException e) { return new StartResult.NotStarted(StartFailure.NoWorkingFolder, e.Message); }
        if (FolderProblem(folder, spec.WorkingFolder) is { } notStarted) return notStarted;
        if (spec.Unrepresentable() is { } why) return new StartResult.NotStarted(StartFailure.Unrepresentable, why);
        if (ProgramSearch.Find(spec.Program, spec.Environment, folder, File.Exists) is not { } file)
            return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is not on the path given, nor a file");
        return CommandLines.For(file, spec.Arguments, spec.Environment, folder, Environment.SystemDirectory) switch
        {
            CommandLines.Plan.Run run => Launch(file, run, folder, this, group),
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

    static StartResult Launch(string file, CommandLines.Plan.Run run, string folder, SystemProcesses processes, SafeFileHandle? group)
    {
        var owned = new List<IDisposable>();   // released on every way out but a start, whose tree takes what it needs
        IntPtr handles = IntPtr.Zero, jobs = IntPtr.Zero, attributes = IntPtr.Zero, environment = IntPtr.Zero;
        var listed = false;
        var held = new List<SafeHandle>();   // each job named in the list, kept open until the process is made
        try
        {
            var job = NewJob();
            owned.Add(job);
            var (input, childInput) = Pair(PipeDirection.Out, owned);
            var (output, childOutput) = Pair(PipeDirection.In, owned);
            var (error, childError) = Pair(PipeDirection.In, owned);

            IntPtr[] inherited = [childInput.DangerousGetHandle(), childOutput.DangerousGetHandle(), childError.DangerousGetHandle()];
            foreach (var end in inherited)
                if (!SetHandleInformation(end, InheritFlag, InheritFlag)) throw new Win32Exception();
            handles = Marshal.AllocHGlobal(IntPtr.Size * inherited.Length);
            Marshal.Copy(inherited, 0, handles, inherited.Length);
            SafeFileHandle[] chain = group is null ? [job] : [group, job];   // outermost first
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
                return new StartResult.NotStarted(Why(failure), $"'{file}' did not start: {new Win32Exception(failure).Message.Replace("%1", file)}");
            }
            CloseHandle(made.Thread);
            var process = new SafeProcessHandle(made.Process, true);
            foreach (var mine in new IDisposable[] { job, input, output, error }) owned.Remove(mine);   // the tree's now; the child ends stay to go
            return new StartResult.Started(new SystemTree(made.ProcessId, process, job, input, output, error, processes, run));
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

    /// <summary>Its processes end with its last handle, so with Daoris however that ends; and one that crashes ends at once
    /// rather than waiting on an error dialog nobody sees (libuv sets it too).</summary>
    static SafeFileHandle NewJob()
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        if (!job.IsInvalid && Set(job, ExtendedLimitInformation, new ExtendedLimits { Basic = new BasicLimits { LimitFlags = KillOnJobClose | DieOnUnhandledException } }))
            return job;
        var failure = new Win32Exception();
        job.Dispose();
        throw failure;
    }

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
    /// job counts its commit (`JobObjectMemoryUsageInformation`, the system's own class, which the SDK lists only as
    /// reserved), its processor time and its processes alive.</summary>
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

    /// <summary>The ids of what runs in a job and in the jobs nested in it. One that joins or leaves meanwhile may be missed.</summary>
    static int[] Members(SafeFileHandle job)
    {
        for (var room = 32; ; room *= 2)
        {
            var size = 2 * sizeof(uint) + room * IntPtr.Size;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (QueryInformationJobObject(job, ProcessIdList, buffer, (uint)size, out _))
                    return [.. Enumerable.Range(0, Marshal.ReadInt32(buffer, sizeof(uint))).Select(at => (int)Marshal.ReadIntPtr(buffer, 2 * sizeof(uint) + at * IntPtr.Size))];
                if (Marshal.GetLastPInvokeError() != MoreData) throw new Win32Exception();
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    /// <summary>The process of a job with this id, to wait for, or none where it is gone and the id another's.</summary>
    static ProcessWait? Member(SafeFileHandle job, int id)
    {
        var handle = OpenProcess(Synchronize | QueryLimitedInformation, false, id);
        if (handle.IsInvalid) throw new Win32Exception();
        if (!IsProcessInJob(handle, job, out var ours))
        {
            var failure = new Win32Exception();
            handle.Dispose();
            throw new IOException("could not verify job membership", failure);
        }
        if (ours) return new ProcessWait(handle);
        handle.Dispose();
        return null;
    }

    /// <summary>The end of one process of a job. One that cannot be waited for is left to the job's count.</summary>
    static Task Gone(SafeFileHandle job, int id)
    {
        ProcessWait? process;
        try { process = Member(job, id); }
        catch (Exception e) when (e is Win32Exception or IOException) { return Task.CompletedTask; }
        if (process is null) return Task.CompletedTask;
        var gone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ThreadPool.RegisterWaitForSingleObject(process, (_, _) =>
        {
            process.Dispose();
            gone.SetResult();
        }, null, Timeout.Infinite, executeOnlyOnce: true);
        return gone.Task;
    }

    /// <summary>A started program and its job. When the program ends, its job is ended with whatever it left running, and its
    /// end is told with its code, not waiting to see the last of them gone. Its disposal waits for that. A kill ends the job, unless the program has
    /// already ended.</summary>
    sealed class SystemTree : ITree
    {
        readonly object gate = new();
        readonly SafeProcessHandle process;
        readonly SafeFileHandle job;
        readonly TaskCompletionSource<Exit> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly ProcessWait signal;
        readonly RegisteredWaitHandle wait;
        readonly SystemProcesses processes;
        readonly CommandLines.Plan.Run run;
        // killed: by Daoris, not the tree's end with its root; over: the root has ended
        bool over, disposed, killed, asked;
        ITree? helper;
        Task? disposing;   // one disposal, which a second awaits
        readonly List<Task> leaving = [];   // what its job held as it was ended

        public SystemTree(int id, SafeProcessHandle process, SafeFileHandle job, Stream input, Stream output, Stream error, SystemProcesses processes, CommandLines.Plan.Run run)
        {
            (Id, this.process, this.job, Input, Output, Error, this.processes, this.run) = (id, process, job, input, output, error, processes, run);
            Exited = ended.Task;
            signal = new ProcessWait(process);
            wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => RootEnded(), null, Timeout.Infinite, executeOnlyOnce: true);
        }

        public int Id { get; }
        public Stream Input { get; }
        public Stream Output { get; }
        public Stream Error { get; }
        public Task<Exit> Exited { get; }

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
                try { EndJob(); }
                catch (Win32Exception) { job.Dispose(); }   // the tree's kill-on-close still ends what the root left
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

        // The gate is held. A process leaves the job's count a moment before it lets go of its files (note 47), so whom to wait for is asked first.
        void EndJob()
        {
            try { leaving.AddRange(Members(job).Select(id => Gone(job, id))); }
            catch (Win32Exception) { }   // the count still tells
            Terminate(job);
        }

        /// <summary>Ends the job while anything of the tree may run, the root's end or not: a program that already ended keeps
        /// its own code, so the end is still told as its own.</summary>
        public void Kill()
        {
            lock (gate)
                if (!disposed && !over)
                {
                    EndJob();
                    killed = true;
                }
        }

        /// <summary>None goes to a batch file: the break ends the program `cmd.exe` waits on, and `cmd.exe`, its input ended,
        /// then goes on to the file's next line (148-ending-programs.md). Asked to stop, it would take its next step. Nor to a program
        /// made for windows, which has no console to hear it on.</summary>
        public bool RequestStop()
        {
            lock (gate)
            {
                if (over || disposed || killed) return false;
                if (asked) return true;
                if (run.Batch || processes.helper is not { } spec) return false;
                if (signal.WaitOne(0)) return false;   // the root ended, its end not yet told
                if (ForWindows(run.Application)) return false;
                try
                {
                    string[] ask = [Breaker.Verb, Text(Id), Text(Environment.ProcessId)];
                    if (processes.Start(spec with { Arguments = [.. spec.Arguments, .. ask] }) is StartResult.Started { Tree: var started }) (asked, helper) = (true, started);
                }
                catch (Exception) { }   // a courtesy: it never throws
                return asked;
            }
        }

        static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);

        // The system gives a console by what the file says it is, whatever it was started with.
        static bool ForWindows(string file)
        {
            try
            {
                using var image = new PEReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return image.PEHeaders.PEHeader?.Subsystem == Subsystem.WindowsGui;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException) { return false; }   // not known: asked as any other
        }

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
            var deadline = new GroupDeadline(processes.clock);
            await deadline.WaitAsync(Exited);
            Task[] last;
            lock (gate) last = [.. leaving];
            await deadline.WaitAsync(Task.WhenAll(last));
            // One that started while the job was being ended is in no list, and the count has it.
            for (var delay = 1; !job.IsClosed && Measuring(job).Processes != 0; delay = Math.Min(512, delay * 2))
                await deadline.WaitAsync(Task.Delay(TimeSpan.FromMilliseconds(delay), processes.clock));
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
                job.Dispose();
            }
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
    internal const int NotFound = 2, PathNotFound = 3, AccessDenied = 5, InvalidParameter = 87, MoreData = 234, NotAFolder = 267;
    const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
    const int AccountingInformation = 1, ProcessIdList = 3, AssociateCompletionPortInformation = 7, ExtendedLimitInformation = 9, MemoryUsageInformation = 28, Buffer = 1 << 16;
    const uint KillOnJobClose = 0x2000, DieOnUnhandledException = 0x400;
    const uint NewProcess = 6;   // a job's notice of one that joined it
    const uint Synchronize = 0x100000, QueryLimitedInformation = 0x1000;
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
    struct AssociatePort
    {
        public IntPtr CompletionKey, CompletionPort;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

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
