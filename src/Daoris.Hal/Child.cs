using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal;

/// <summary>One started program and its three streams. On Windows it is made inside its job, the job named at its creation, so there is no moment it is
/// outside one: a host that ends at any point of a start leaves nothing, the job's last handle ending it (a child made first and joined after was left
/// suspended in no job, nothing to resume or end it, by a host that ended between the two). It is made suspended and let go by <see cref="Resume"/> once
/// its record is written; what it starts is in the job too (no breakaway). Elsewhere there is no job, and the program starts as the platform starts it.</summary>
sealed class Child
{
    static readonly UTF8Encoding Utf8 = new(false);

    // Starts are serialized so no start of this product runs while another's pipe ends are inheritable (a process that inherited one holds the
    // output open past the child's end). A program started outside this class still has the few microseconds of CreateProcessW to race.
    static readonly object Starting = new();

    readonly Process? plain;
    readonly SafeProcessHandle? handle;
    IntPtr thread;
    readonly object sync = new();
    readonly TaskCompletionSource<int> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    RegisteredWaitHandle? registration;
    bool closed;

    Child(int id, DateTimeOffset started, Stream input, Stream output, Stream error, Process? plain, SafeProcessHandle? handle, IntPtr thread)
    {
        Id = id;
        Started = started;
        Input = new StreamWriter(input, Utf8) { AutoFlush = true };
        Output = new StreamReader(output, Utf8);
        Error = new StreamReader(error, Utf8);
        this.plain = plain;
        this.handle = handle;
        this.thread = thread;
        Exited = plain is not null ? Task.Run(async () => { await plain.WaitForExitAsync(); return plain.ExitCode; }) : WaitFor(handle!);
    }

    public int Id { get; }
    public DateTimeOffset Started { get; }
    public StreamWriter Input { get; }
    public StreamReader Output { get; }
    public StreamReader Error { get; }
    public Task<int> Exited { get; }

    /// <summary>Starts the program as the platform does: its streams are the process's own.</summary>
    public static Child Start(ProcessStartInfo info)
    {
        Process process;
        lock (Starting) process = Process.Start(info) ?? throw new InvalidOperationException($"'{info.FileName}' did not start");
        return new Child(process.Id, new DateTimeOffset(process.StartTime), process.StandardInput.BaseStream, process.StandardOutput.BaseStream,
            process.StandardError.BaseStream, process, null, IntPtr.Zero);
    }

    /// <summary>Starts the program suspended inside <paramref name="job"/>, its streams this process's pipes (only their ends are inherited). A program that
    /// would not start, or that the job would not take, is not made, and the failure is thrown.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static Child StartIn(JobObject job, ProcessStartInfo info)
    {
        // The client ends are made inheritable only inside the lock, from just before CreateProcessW until their local copies are closed right after it.
        var stdin = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.None);
        var stdout = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
        var stderr = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
        IntPtr handles = IntPtr.Zero, jobs = IntPtr.Zero, attributes = IntPtr.Zero, environment = IntPtr.Zero;
        var holding = false;
        try
        {
            IntPtr[] inherited = [stdin.ClientSafePipeHandle.DangerousGetHandle(), stdout.ClientSafePipeHandle.DangerousGetHandle(), stderr.ClientSafePipeHandle.DangerousGetHandle()];
            handles = Marshal.AllocHGlobal(IntPtr.Size * inherited.Length);
            for (var at = 0; at < inherited.Length; at++) Marshal.WriteIntPtr(handles, at * IntPtr.Size, inherited[at]);
            job.Handle.DangerousAddRef(ref holding);   // the job stays open until the process is made in it
            jobs = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(jobs, job.Handle.DangerousGetHandle());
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
            environment = Marshal.StringToHGlobalUni(Block(info));
            ProcessInformation made;
            lock (Starting)
            {
                try
                {
                    foreach (var end in inherited)
                        if (!SetHandleInformation(end, InheritFlag, InheritFlag)) throw new Win32Exception();
                    if (!CreateProcessW(null, new StringBuilder(CommandLine(info)), IntPtr.Zero, IntPtr.Zero, true,
                            Suspended | UnicodeEnvironment | NoWindow | ExtendedStartupInfoPresent, environment,
                            string.IsNullOrEmpty(info.WorkingDirectory) ? null : info.WorkingDirectory, ref startup, out made))
                        throw new Win32Exception();
                }
                finally
                {
                    stdin.DisposeLocalCopyOfClientHandle();
                    stdout.DisposeLocalCopyOfClientHandle();
                    stderr.DisposeLocalCopyOfClientHandle();
                }
            }

            var process = new SafeProcessHandle(made.Process, true);
            var started = GetProcessTimes(process, out var creation, out _, out _, out _) ? DateTime.FromFileTimeUtc(creation) : DateTime.UtcNow;
            return new Child(made.ProcessId, new DateTimeOffset(started), stdin, stdout, stderr, null, process, made.Thread);
        }
        catch
        {
            stdin.Dispose();
            stdout.Dispose();
            stderr.Dispose();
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
            if (holding) job.Handle.DangerousRelease();
            if (environment != IntPtr.Zero) Marshal.FreeHGlobal(environment);
        }
    }

    /// <summary>Lets a suspended program run, once its record is written; a program started plain already runs.</summary>
    public void Resume()
    {
        var held = Interlocked.Exchange(ref thread, IntPtr.Zero);
        if (held == IntPtr.Zero) return;
        ResumeThread(held);
        CloseHandle(held);
    }

    public void Kill()
    {
        try
        {
            if (plain is not null) plain.Kill(true);
            else if (!handle!.IsClosed) TerminateProcess(handle, 1);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
    }

    public void Dispose()
    {
        Resume();
        plain?.Dispose();
        // The wait's callback reads the exit code under this lock, so it sees the handle open or sees it closed, never half-disposed.
        lock (sync)
        {
            closed = true;
            registration?.Unregister(null);
            handle?.Dispose();
        }
        done.TrySetResult(-1);
    }

    Task<int> WaitFor(SafeProcessHandle process)
    {
        var signal = new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false) };
        registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
        {
            int code;
            lock (sync) code = !closed && GetExitCodeProcess(process, out var exit) ? unchecked((int)exit) : -1;
            done.TrySetResult(code);
            signal.Dispose();
        }, null, Timeout.Infinite, executeOnlyOnce: true);
        return done.Task;
    }

    // The program and its arguments as one command line, each quoted as the C runtime reads it back.
    static string CommandLine(ProcessStartInfo info)
    {
        var line = new StringBuilder(Quote(info.FileName));
        foreach (var argument in info.ArgumentList) line.Append(' ').Append(Quote(argument));
        return line.ToString();
    }

    // Backslashes doubled before a quote and at the end, quotes escaped.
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
    static string Block(ProcessStartInfo info)
    {
        var block = new StringBuilder();
        foreach (var (name, value) in info.Environment.Where(e => e.Value is not null).OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            block.Append(name).Append('=').Append(value).Append('\0');
        return block.Append('\0').ToString();
    }

    const int HandleListAttribute = 0x00020002, JobListAttribute = 0x0002000D, UseStdHandles = 0x00000100;
    const uint ExtendedStartupInfoPresent = 0x00080000, UnicodeEnvironment = 0x00000400, Suspended = 0x00000004, NoWindow = 0x08000000;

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

    const uint InheritFlag = 1;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint ResumeThread(IntPtr thread);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseHandle(IntPtr handle);
}
