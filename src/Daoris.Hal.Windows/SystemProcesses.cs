using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>The processes contract on Windows. A program is made inside a kill-on-close job named at its creation
/// (`PROC_THREAD_ATTRIBUTE_JOB_LIST`), so there is no moment it or anything it starts is outside the job; it inherits
/// exactly its three pipe ends (`PROC_THREAD_ATTRIBUTE_HANDLE_LIST`); its environment is exactly the one given. Daoris's
/// ends of the pipes are asynchronous named pipes open to this user only, so no thread waits on a program that does not
/// read. `System.Diagnostics.Process` cannot do this: it starts no process in a job, lists no handles and merges the
/// environment it is given into the host's.</summary>
public sealed class SystemProcesses : IProcesses
{
    // Starts are serialized while the new program's pipe ends are inheritable, so no start of Daoris's hands another
    // program a pipe end that would hold this one's output open after it ended.
    static readonly object Starting = new();

    public StartResult Start(StartSpec spec)
    {
        var folder = WindowsPaths.Plain(spec.WorkingFolder);
        if (!Directory.Exists(folder)) return new StartResult.NotStarted(StartFailure.NoWorkingFolder, $"'{spec.WorkingFolder}' is not a folder");
        if (Find(spec.Program, spec.Environment, folder) is not { } file)
            return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is not on the path given, nor a file");
        if (Path.GetExtension(file).ToLowerInvariant() is not (".exe" or ".com"))
            return new StartResult.NotStarted(StartFailure.NotRunnable, $"'{file}' is a {Path.GetExtension(file)} file, and no runner for that kind is written");
        return Launch(file, spec, folder);
    }

    /// <summary>A name with a folder in it is a path (from the working folder); a bare name is looked for in each fully
    /// qualified folder of the environment's PATH, never the working folder, as itself and with each of its PATHEXT.</summary>
    static string? Find(string program, IReadOnlyDictionary<string, string> environment, string folder)
    {
        var extensions = (Variable(environment, "PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        IEnumerable<string> places = program.IndexOfAny(['\\', '/']) >= 0 || Path.IsPathRooted(program)
            ? [Path.GetFullPath(program, folder)]
            : (Variable(environment, "PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.Trim('"')).Where(Path.IsPathFullyQualified).Select(p => Path.Combine(p, program));
        foreach (var place in places)
        {
            if (Path.HasExtension(place) && File.Exists(place)) return place;
            foreach (var extension in extensions)
                if (File.Exists(place + extension)) return place + extension;
        }
        return null;
    }

    static string? Variable(IReadOnlyDictionary<string, string> environment, string name) =>
        environment.FirstOrDefault(e => string.Equals(e.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    static StartResult Launch(string file, StartSpec spec, string folder)
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        if (job.IsInvalid || !KillOnClose(job))
        {
            job.Dispose();
            return new StartResult.NotStarted(StartFailure.System, $"no job could hold '{file}': {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
        }
        var (input, childInput) = Pair(PipeDirection.Out);
        var (output, childOutput) = Pair(PipeDirection.In);
        var (error, childError) = Pair(PipeDirection.In);
        IntPtr handles = IntPtr.Zero, jobs = IntPtr.Zero, attributes = IntPtr.Zero, environment = IntPtr.Zero;
        var holding = false;
        try
        {
            IntPtr[] inherited = [childInput.SafePipeHandle.DangerousGetHandle(), childOutput.SafePipeHandle.DangerousGetHandle(), childError.SafePipeHandle.DangerousGetHandle()];
            handles = Marshal.AllocHGlobal(IntPtr.Size * inherited.Length);
            Marshal.Copy(inherited, 0, handles, inherited.Length);
            job.DangerousAddRef(ref holding);
            jobs = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(jobs, job.DangerousGetHandle());
            var size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size);
            attributes = Marshal.AllocHGlobal(size);
            if (!InitializeProcThreadAttributeList(attributes, 2, 0, ref size)
                || !UpdateProcThreadAttribute(attributes, 0, HandleListAttribute, handles, IntPtr.Size * inherited.Length, IntPtr.Zero, IntPtr.Zero)
                || !UpdateProcThreadAttribute(attributes, 0, JobListAttribute, jobs, IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception();
            var startup = new StartupInfoEx { AttributeList = attributes };
            startup.StartupInfo.Size = Marshal.SizeOf<StartupInfoEx>();
            startup.StartupInfo.Flags = UseStdHandles;
            (startup.StartupInfo.StdInput, startup.StartupInfo.StdOutput, startup.StartupInfo.StdError) = (inherited[0], inherited[1], inherited[2]);
            environment = Marshal.StringToHGlobalUni(Block(spec.Environment));

            ProcessInformation made;
            int failure;
            lock (Starting)
            {
                foreach (var end in inherited) SetHandleInformation(end, InheritFlag, InheritFlag);
                var created = CreateProcessW(file, new StringBuilder(CommandLine(file, spec.Arguments)), IntPtr.Zero, IntPtr.Zero, true,
                    UnicodeEnvironment | NoWindow | ExtendedStartupInfoPresent, environment, folder, ref startup, out made);
                failure = created ? 0 : Marshal.GetLastPInvokeError();
                childInput.Dispose();   // the program holds its own ends now; ours go, so its output ends when it does
                childOutput.Dispose();
                childError.Dispose();
            }
            if (failure != 0)
            {
                input.Dispose(); output.Dispose(); error.Dispose(); job.Dispose();
                return new StartResult.NotStarted(Why(failure), $"'{file}' did not start: {new Win32Exception(failure).Message}");
            }
            CloseHandle(made.Thread);
            return new StartResult.Started(new SystemTree(made.ProcessId, new SafeProcessHandle(made.Process, true), job, input, output, error));
        }
        catch
        {
            childInput.Dispose(); childOutput.Dispose(); childError.Dispose();
            input.Dispose(); output.Dispose(); error.Dispose(); job.Dispose();
            throw;
        }
        finally
        {
            if (attributes != IntPtr.Zero)
            {
                DeleteProcThreadAttributeList(attributes);
                Marshal.FreeHGlobal(attributes);
            }
            if (handles != IntPtr.Zero) Marshal.FreeHGlobal(handles);
            if (jobs != IntPtr.Zero) Marshal.FreeHGlobal(jobs);
            if (holding) job.DangerousRelease();
            if (environment != IntPtr.Zero) Marshal.FreeHGlobal(environment);
        }
    }

    static StartFailure Why(int error) => error switch
    {
        2 or 3 => StartFailure.NotFound,
        5 => StartFailure.Denied,
        129 or 193 or 216 => StartFailure.NotRunnable,   // a file the system cannot run as a program
        267 => StartFailure.NoWorkingFolder,
        _ => StartFailure.System,
    };

    /// <summary>One pipe: Daoris's end, asynchronous and open to this user only, and the program's, synchronous, connected.
    /// It holds 64 KiB each way: with none, every write waits for a read, and a program writing to one stream while Daoris
    /// reads the other would wait for ever.</summary>
    static (NamedPipeServerStream Ours, NamedPipeClientStream Theirs) Pair(PipeDirection ours)
    {
        var name = $"daoris-{Environment.ProcessId}-{Guid.NewGuid():N}";
        var server = new NamedPipeServerStream(name, ours, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, Buffer, Buffer);
        var client = new NamedPipeClientStream(".", name, ours == PipeDirection.Out ? PipeDirection.In : PipeDirection.Out, PipeOptions.None);
        try
        {
            var connecting = server.WaitForConnectionAsync();
            client.Connect(5000);
            connecting.GetAwaiter().GetResult();
            return (server, client);
        }
        catch
        {
            client.Dispose();
            server.Dispose();
            throw;
        }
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

    /// <summary>A started program and its job. When the program ends, its job is ended with whatever it left running, so its
    /// output ends; a kill ends the job at once.</summary>
    sealed class SystemTree : ITree
    {
        readonly SafeProcessHandle process;
        readonly SafeFileHandle job;
        readonly TaskCompletionSource<Exit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly RegisteredWaitHandle wait;
        volatile bool killed;

        public SystemTree(int id, SafeProcessHandle process, SafeFileHandle job, Stream input, Stream output, Stream error)
        {
            (Id, this.process, this.job, Input, Output, Error) = (id, process, job, input, output, error);
            var signal = new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false) };
            wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
            {
                var code = GetExitCodeProcess(process, out var exit) ? unchecked((int)exit) : -1;
                TerminateJobObject(job, 1);   // the tree ends with its root
                exited.TrySetResult(new Exit(killed ? ExitKind.Killed : ExitKind.Finished, code));
                signal.Dispose();
            }, null, Timeout.Infinite, executeOnlyOnce: true);
        }

        public int Id { get; }
        public Stream Input { get; }
        public Stream Output { get; }
        public Stream Error { get; }
        public Task<Exit> Exited => exited.Task;

        public void Kill()
        {
            if (exited.Task.IsCompleted) return;
            killed = true;
            TerminateJobObject(job, 1);
        }

        public async ValueTask DisposeAsync()
        {
            Kill();
            await Exited;
            wait.Unregister(null);
            await Input.DisposeAsync();
            await Output.DisposeAsync();
            await Error.DisposeAsync();
            job.Dispose();
            process.Dispose();
        }
    }

    const int HandleListAttribute = 0x00020002, JobListAttribute = 0x0002000D, UseStdHandles = 0x00000100;
    const uint ExtendedStartupInfoPresent = 0x00080000, UnicodeEnvironment = 0x00000400, NoWindow = 0x08000000, InheritFlag = 1;
    const int ExtendedLimitInformation = 9, Buffer = 1 << 16;
    const uint KillOnJobClose = 0x2000;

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
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, IntPtr info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);
}
