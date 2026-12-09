using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>The processes contract on Windows. A program is made inside a kill-on-close job named at its creation
/// (`PROC_THREAD_ATTRIBUTE_JOB_LIST`), so there is no moment it or anything it starts is outside the job, and inherits
/// exactly its three pipe ends (`PROC_THREAD_ATTRIBUTE_HANDLE_LIST`), so no start of Daoris's hands another program a
/// pipe end. Its environment is exactly the one given. Its end is told once the job reports no process left (the job's
/// completion port), so nothing it started still runs. Daoris's ends of the pipes are asynchronous named pipes open to
/// this user. `System.Diagnostics.Process` starts no process in a job and lists no handles, hence the system's calls.
/// A start elsewhere in the host that inherits every handle (`Process.Start`) during one of these starts can still take
/// a pipe end: Daoris starts its programs here only.</summary>
public sealed class SystemProcesses : IProcesses
{
    const int CommandLineLimit = 32767;

    public StartResult Start(StartSpec spec)
    {
        string folder;
        try { folder = WindowsPaths.Plain(spec.WorkingFolder); }
        catch (ArgumentException e) { return new StartResult.NotStarted(StartFailure.NoWorkingFolder, e.Message); }
        if (FolderProblem(folder, spec.WorkingFolder) is { } notStarted) return notStarted;
        if (spec.Unrepresentable() is { } why) return new StartResult.NotStarted(StartFailure.Unrepresentable, why);
        if (spec.Environment.Keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            return new StartResult.NotStarted(StartFailure.Unrepresentable, $"the variable {twice.Key} is given twice, differing only in case, which Windows holds as one");
        if (Find(spec.Program, spec.Environment, folder) is not { } file)
            return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is not on the path given, nor a file");
        if (Path.GetExtension(file).ToLowerInvariant() is not (".exe" or ".com"))
            return new StartResult.NotStarted(StartFailure.NotRunnable, $"'{file}' is not an executable, and no runner for its kind is written");
        var commandLine = CommandLine(file, spec.Arguments);
        if (commandLine.Length >= CommandLineLimit)
            return new StartResult.NotStarted(StartFailure.Unrepresentable, $"the command line is {commandLine.Length} characters, past Windows' {CommandLineLimit - 1}: give a long input through the program's input");
        return Launch(file, commandLine, spec.Environment, folder);
    }

    static StartResult.NotStarted? FolderProblem(string folder, FilePath given)
    {
        try { return File.GetAttributes(folder).HasFlag(FileAttributes.Directory) ? null : new(StartFailure.NoWorkingFolder, $"'{given}' is a file"); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(StartFailure.NoWorkingFolder, $"'{given}' is not there"); }
        catch (UnauthorizedAccessException) { return new(StartFailure.Denied, $"'{given}' is not open to Daoris"); }
    }

    /// <summary>A name with a folder in it is a path (from the working folder); a bare name is looked for in each fully
    /// qualified folder of the environment's PATH, never the working folder. In each place the name is taken as written; a
    /// name whose extension is not one of PATHEXT is also tried with each of PATHEXT.</summary>
    static string? Find(string program, IReadOnlyDictionary<string, string> environment, string folder)
    {
        var extensions = (Variable(environment, "PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var exact = extensions.Contains(Path.GetExtension(program), StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> places = program.IndexOfAny(['\\', '/']) >= 0 || Path.IsPathRooted(program)
            ? [Path.GetFullPath(program, folder)]
            : (Variable(environment, "PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.Trim('"')).Where(Path.IsPathFullyQualified).Select(p => Path.Combine(p, program));
        foreach (var place in places)
        {
            if (File.Exists(place)) return place;
            if (!exact)
                foreach (var extension in extensions)
                    if (File.Exists(place + extension)) return place + extension;
        }
        return null;
    }

    static string? Variable(IReadOnlyDictionary<string, string> environment, string name) =>
        environment.FirstOrDefault(e => string.Equals(e.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    static StartResult Launch(string file, string commandLine, IReadOnlyDictionary<string, string> variables, string folder)
    {
        var owned = new List<IDisposable>();   // released on every way out but a start, whose tree takes what it needs
        IntPtr handles = IntPtr.Zero, jobs = IntPtr.Zero, attributes = IntPtr.Zero, environment = IntPtr.Zero;
        var (listed, holding) = (false, false);
        SafeFileHandle? job = null;
        try
        {
            job = CreateJobObjectW(IntPtr.Zero, null);
            owned.Add(job);
            if (job.IsInvalid || !KillOnClose(job)) throw new Win32Exception();
            var emptied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var watch = JobEvents.Watch(job, emptied);   // before any process is in it, so no notice is missed
            owned.Add(watch);
            var (input, childInput) = Pair(PipeDirection.Out, owned);
            var (output, childOutput) = Pair(PipeDirection.In, owned);
            var (error, childError) = Pair(PipeDirection.In, owned);

            IntPtr[] inherited = [childInput.DangerousGetHandle(), childOutput.DangerousGetHandle(), childError.DangerousGetHandle()];
            foreach (var end in inherited)
                if (!SetHandleInformation(end, InheritFlag, InheritFlag)) throw new Win32Exception();
            handles = Marshal.AllocHGlobal(IntPtr.Size * inherited.Length);
            Marshal.Copy(inherited, 0, handles, inherited.Length);
            job.DangerousAddRef(ref holding);
            jobs = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(jobs, job.DangerousGetHandle());
            var size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size);
            attributes = Marshal.AllocHGlobal(size);
            if (!InitializeProcThreadAttributeList(attributes, 2, 0, ref size)) throw new Win32Exception();
            listed = true;
            if (!UpdateProcThreadAttribute(attributes, 0, HandleListAttribute, handles, IntPtr.Size * inherited.Length, IntPtr.Zero, IntPtr.Zero)
                || !UpdateProcThreadAttribute(attributes, 0, JobListAttribute, jobs, IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception();
            var startup = new StartupInfoEx { AttributeList = attributes };
            startup.StartupInfo.Size = Marshal.SizeOf<StartupInfoEx>();
            startup.StartupInfo.Flags = UseStdHandles;
            (startup.StartupInfo.StdInput, startup.StartupInfo.StdOutput, startup.StartupInfo.StdError) = (inherited[0], inherited[1], inherited[2]);
            environment = Marshal.StringToHGlobalUni(Block(variables));

            if (!CreateProcessW(file, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, true,
                    UnicodeEnvironment | NoWindow | ExtendedStartupInfoPresent, environment, folder, ref startup, out var made))
            {
                var failure = Marshal.GetLastPInvokeError();
                return new StartResult.NotStarted(Why(failure), $"'{file}' did not start: {new Win32Exception(failure).Message.Replace("%1", file)}");
            }
            CloseHandle(made.Thread);
            var process = new SafeProcessHandle(made.Process, true);
            foreach (var mine in new IDisposable[] { job, watch, input, output, error }) owned.Remove(mine);   // the tree's now; the child ends stay to go
            return new StartResult.Started(new SystemTree(made.ProcessId, process, job, watch, emptied, input, output, error));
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
            if (holding) job!.DangerousRelease();
            if (environment != IntPtr.Zero) Marshal.FreeHGlobal(environment);
        }
    }

    static StartFailure Why(int error) => error switch
    {
        2 or 3 => StartFailure.NotFound,
        5 => StartFailure.Denied,
        129 or 193 or 216 => StartFailure.NotRunnable,   // a file the system cannot run as a program
        206 => StartFailure.Unrepresentable,              // the command line or a name past the system's length
        267 => StartFailure.NoWorkingFolder,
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
        var client = CreateFileW(@"\\.\pipe\" + name, access, 0, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        owned.Add(client);
        if (client.IsInvalid) throw new Win32Exception();
        connecting.GetAwaiter().GetResult();
        return (server, client);
    }

    static bool KillOnClose(SafeFileHandle job)
    {
        var limits = new ExtendedLimits { Basic = new BasicLimits { LimitFlags = KillOnJobClose } };
        var size = Marshal.SizeOf<ExtendedLimits>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(limits, buffer, false);
            return SetInformationJobObject(job, ExtendedLimitInformation, buffer, (uint)size);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    // The program and its arguments as one command line, each quoted as the C runtime reads it back (CommandLineToArgvW).
    static string CommandLine(string file, IReadOnlyList<string> arguments)
    {
        var line = new StringBuilder(Quote(file));
        foreach (var argument in arguments) line.Append(' ').Append(Quote(argument));
        return line.ToString();
    }

    // Backslashes doubled before a quote and at the end, quotes escaped; an empty argument is a pair of quotes.
    static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0) return argument;
        var quoted = new StringBuilder("\"");
        for (var at = 0; at < argument.Length; at++)
        {
            var slashes = 0;
            while (at < argument.Length && argument[at] == '\\') { slashes++; at++; }
            if (at == argument.Length) { quoted.Append('\\', slashes * 2); break; }
            if (argument[at] == '"') quoted.Append('\\', slashes * 2 + 1).Append('"');
            else quoted.Append('\\', slashes).Append(argument[at]);
        }
        return quoted.Append('"').ToString();
    }

    // The environment as the block CreateProcessW reads, sorted as the system keeps its own.
    static string Block(IReadOnlyDictionary<string, string> environment)
    {
        var block = new StringBuilder();
        foreach (var (name, value) in environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            block.Append(name).Append('=').Append(value).Append('\0');
        return block.Append('\0').ToString();
    }

    /// <summary>A started program and its job. When the program ends, its job is ended with whatever it left running; its end
    /// is told once the job reports no process left. A kill ends the job, unless the program has already ended.</summary>
    sealed class SystemTree : ITree
    {
        readonly object gate = new();
        readonly SafeProcessHandle process;
        readonly SafeFileHandle job;
        readonly IDisposable watch;
        readonly TaskCompletionSource emptied;
        readonly TaskCompletionSource<int> rootEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly ProcessWait signal;
        readonly RegisteredWaitHandle wait;
        bool disposed;

        public SystemTree(int id, SafeProcessHandle process, SafeFileHandle job, IDisposable watch, TaskCompletionSource emptied, Stream input, Stream output, Stream error)
        {
            (Id, this.process, this.job, this.watch, this.emptied, Input, Output, Error) = (id, process, job, watch, emptied, input, output, error);
            Exited = Ending();
            signal = new ProcessWait(process);
            wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => RootEnded(), null, Timeout.Infinite, executeOnlyOnce: true);
        }

        public int Id { get; }
        public Stream Input { get; }
        public Stream Output { get; }
        public Stream Error { get; }
        public Task<Exit> Exited { get; }

        // Killed is told by the code: the system keeps a program's own code once it set it, so a kill that lands as the
        // program ends by itself leaves its code, and only a program the kill ended carries Daoris's.
        async Task<Exit> Ending()
        {
            var code = await rootEnded.Task;
            await emptied.Task;
            return new Exit(code == unchecked((int)KillCode) ? ExitKind.Killed : ExitKind.Finished, code);
        }

        void RootEnded()
        {
            int code;
            lock (gate)
            {
                code = GetExitCodeProcess(process, out var exit) ? unchecked((int)exit) : -1;
                TerminateJobObject(job, KillCode);   // the tree ends with its root
                if (ActiveProcesses(job) == 0) emptied.TrySetResult();   // its notice may have come, or be on its way
            }
            rootEnded.TrySetResult(code);
        }

        /// <summary>Ends the job while anything of the tree may run, the root's end or not: a program that already ended keeps
        /// its own code, so the end is still told as its own.</summary>
        public void Kill()
        {
            lock (gate)
                if (!disposed && !Exited.IsCompleted) TerminateJobObject(job, KillCode);
        }

        public async ValueTask DisposeAsync()
        {
            Kill();
            await Exited;
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
            }
            wait.Unregister(null);
            signal.Dispose();
            watch.Dispose();
            await Input.DisposeAsync();
            await Output.DisposeAsync();
            await Error.DisposeAsync();
            job.Dispose();
            process.Dispose();
        }

        static uint ActiveProcesses(SafeFileHandle job)
        {
            var size = Marshal.SizeOf<BasicAccounting>();
            var buffer = Marshal.AllocHGlobal(size);
            try { return QueryInformationJobObject(job, AccountingInformation, buffer, (uint)size, out _) ? Marshal.PtrToStructure<BasicAccounting>(buffer).ActiveProcesses : uint.MaxValue; }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    /// <summary>A wait on a process handle the tree owns: it closes nothing of its own.</summary>
    sealed class ProcessWait : WaitHandle
    {
        public ProcessWait(SafeProcessHandle process) => SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false);
    }

    /// <summary>The jobs' notices: one completion port, one thread blocked on it, which tells each job's watcher when its last
    /// process has gone (`JOB_OBJECT_MSG_ACTIVE_PROCESS_ZERO`).</summary>
    static class JobEvents
    {
        static readonly IntPtr Port = CreateIoCompletionPort(new IntPtr(-1), IntPtr.Zero, UIntPtr.Zero, 1);
        static readonly ConcurrentDictionary<nuint, TaskCompletionSource> Watched = new();
        static long lastKey;

        static JobEvents() => new Thread(Pump) { IsBackground = true, Name = "daoris-job-notices" }.Start();

        public static IDisposable Watch(SafeFileHandle job, TaskCompletionSource emptied)
        {
            var key = (nuint)Interlocked.Increment(ref lastKey);
            Watched[key] = emptied;
            var association = new AssociatePort { CompletionKey = (IntPtr)key, CompletionPort = Port };
            var size = Marshal.SizeOf<AssociatePort>();
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(association, buffer, false);
                if (!SetInformationJobObject(job, AssociateCompletionPortInformation, buffer, (uint)size))
                {
                    Watched.TryRemove(key, out _);
                    throw new Win32Exception();
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return new Forget(key);
        }

        static void Pump()
        {
            while (true)
                if (GetQueuedCompletionStatus(Port, out var message, out var key, out _, uint.MaxValue)
                    && message == ActiveProcessZero && Watched.TryRemove(key, out var emptied))
                    emptied.TrySetResult();
        }

        sealed class Forget(nuint key) : IDisposable
        {
            public void Dispose() => Watched.TryRemove(key, out _);
        }
    }

    const int HandleListAttribute = 0x00020002, JobListAttribute = 0x0002000D, UseStdHandles = 0x00000100;
    const uint ExtendedStartupInfoPresent = 0x00080000, UnicodeEnvironment = 0x00000400, NoWindow = 0x08000000, InheritFlag = 1;
    const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, FileReadAttributes = 0x0080, FileWriteAttributes = 0x0100;
    const int AccountingInformation = 1, AssociateCompletionPortInformation = 7, ExtendedLimitInformation = 9, Buffer = 1 << 16;
    const uint KillOnJobClose = 0x2000, ActiveProcessZero = 4;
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

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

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
}
