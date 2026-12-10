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
/// a pipe end: Daoris starts its programs here only. A stop waits on the clock given. Its polite signal is Ctrl+Break to
/// the tree's own console, sent by the helper the composing host names: itself started again with <see cref="Breaker.Verb"/>
/// (as Chromium starts its helpers), the verb and the tree's ids after the helper's own arguments, which only start the host
/// (a `dotnet` host's assembly), so its entry reads the verb first. With no helper the signal is
/// skipped, and a stop's kill comes at its grace. A group's place is a job of its own, nested in its outer group's and
/// never ended: a program is made in each job around it, listed outermost first, its tree's last. A reading is the job's
/// own accounting, which keeps what its ended processes used. A group's caps are its job's limits: a memory notice its
/// notification limit (the one the system promises to tell), a ceiling and a process cap its hard limits, a processor
/// share its hard rate (<see cref="JobRates"/>); every job's notices come to one completion port, read by one thread.</summary>
public sealed class SystemProcesses(TimeProvider time, StartSpec? helper = null) : IProcesses
{
    static readonly TimeSpan HelperBound = TimeSpan.FromSeconds(5);
    readonly TimeProvider time = time;
    readonly StartSpec? helper = helper;

    public SystemProcesses() : this(TimeProvider.System) { }

    /// <summary>A job of its own that no kill ends, each program in it in its own as well: a kill ends a tree's job, never one
    /// a start goes into next (a job ending, or one above it, takes no new process until it has ended).</summary>
    public IGroup OpenGroup() => new Group(new JobPlace(this, null));

    public StartResult Start(StartSpec spec) => Start(spec, lent: null, around: [], capped: false);

    /// <summary>A start in the jobs around it, outermost first, that may also lend the program one handle of Daoris's,
    /// inherited beside its three pipe ends: the stop signal's helper is lent the tree's job, to ask of each process it
    /// finds whether it is the tree's.</summary>
    StartResult Start(StartSpec spec, SafeHandle? lent, IReadOnlyList<SafeFileHandle> around, bool capped)
    {
        string folder;
        try { folder = WindowsPaths.Plain(spec.WorkingFolder); }
        catch (ArgumentException e) { return new StartResult.NotStarted(StartFailure.NoWorkingFolder, e.Message); }
        if (FolderProblem(folder, spec.WorkingFolder) is { } notStarted) return notStarted;
        if (spec.Unrepresentable() is { } why) return new StartResult.NotStarted(StartFailure.Unrepresentable, why);
        if (ProgramSearch.Find(spec.Program, spec.Environment, folder, File.Exists) is not { } file)
            return new StartResult.NotStarted(StartFailure.NotFound, $"'{spec.Program}' is not on the path given, nor a file");
        return CommandLines.For(file, spec.Arguments, spec.Environment, folder, Environment.SystemDirectory) switch
        {
            CommandLines.Plan.Run run => Launch(file, run, folder, this, lent, around, capped),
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

    static StartResult Launch(string file, CommandLines.Plan.Run run, string folder, SystemProcesses owner, SafeHandle? lent, IReadOnlyList<SafeFileHandle> around, bool capped)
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
            var emptied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var watch = JobEvents.Watch(job, message => { if (message == ActiveProcessZero) emptied.TrySetResult(); });   // before any process is in it, so no notice is missed
            owned.Add(watch);
            var (input, childInput) = Pair(PipeDirection.Out, owned);
            var (output, childOutput) = Pair(PipeDirection.In, owned);
            var (error, childError) = Pair(PipeDirection.In, owned);

            IntPtr[] inherited = [childInput.DangerousGetHandle(), childOutput.DangerousGetHandle(), childError.DangerousGetHandle(), .. lent is null ? [] : new[] { lent.DangerousGetHandle() }];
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
            foreach (var mine in new IDisposable[] { job, watch, input, output, error }) owned.Remove(mine);   // the tree's now; the child ends stay to go
            return new StartResult.Started(new SystemTree(made.ProcessId, process, job, watch, emptied, new PipeInput(input), output, error, owner));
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

    /// <summary>A group's place: a job inside the jobs of the groups around it, with no kill-on-close and never ended, so a
    /// start goes into it whatever its trees' kills ended (an emptied job keeps its place among the jobs and what it
    /// counted); its limits are the group's caps. Released once its group has ended, what runs in it having ended first.</summary>
    sealed class JobPlace : IGroupPlace
    {
        static readonly object Shares = new();   // every job's caps, and its share, which a share around it changes
        readonly SystemProcesses owner;
        readonly JobPlace? around;
        readonly SafeFileHandle job;
        readonly IDisposable watch;
        readonly List<JobPlace> inside = [];
        readonly HashSet<CapKind> armed = [];
        Caps given = new();   // the caps as last set
        bool unsure;   // a refused change the system could not be put back from: every limit is written next time
        bool rated;           // a rate of its own is set on the job
        volatile bool released;

        public JobPlace(SystemProcesses owner, JobPlace? around)
        {
            (this.owner, this.around) = (owner, around);
            job = CreateJobObjectW(IntPtr.Zero, null);
            if (job.IsInvalid) throw new Win32Exception();
            watch = JobEvents.Watch(job, Notice);
            if (around is not null) lock (Shares) around.inside.Add(this);
        }

        public event Action<CapReached>? Reached;

        IReadOnlyList<SafeFileHandle> Chain() => around is null ? [job] : [.. around.Chain(), job];

        public StartResult Start(StartSpec spec) => owner.Start(spec, lent: null, Chain(), Capped());

        /// <summary>Whether a process cap holds it, its own or one around it.</summary>
        bool Capped() => given.Processes is not null || around?.Capped() == true;

        public IGroupPlace Open() => new JobPlace(owner, this);

        public Usage Measure() => Measuring(job, owner.time);

        /// <summary>The job's limits in place of those before. A cap set to a value it did not have is armed before its limit is
        /// set; a notice set anew is armed in the system too by reading the violation (a notice tells once, and again only
        /// after a read: design 56's spike-5); a limit as it was is left as it is.</summary>
        public Caps Cap(Caps caps)
        {
            lock (Shares)
            {
                var was = given;
                CapKind[] wasArmed;
                lock (armed) wasArmed = [.. armed];
                given = caps;   // before the limits: a notice handled meanwhile is weighed against the caps it may be of
                try { Limit(was, caps); }
                catch
                {
                    given = was;   // refused: the caps believed are those before, and the system's put back where it lets them be
                    try { Limit(caps, was); }
                    catch { unsure = true; }
                    lock (armed)   // as armed as before: a cap already told is not told again for the same value
                    {
                        armed.Clear();
                        armed.UnionWith(wasArmed);
                    }
                    throw;
                }
                unsure = false;
                var machine = SystemLoad.Processors();
                var of = around?.Effective(machine);
                Share(of, machine);
                return caps with { Processors = Held(of, machine) };
            }
        }

        /// <summary>The system's limits and notice for the caps, those before being <paramref name="was"/>: each written where
        /// it changed, or every one while unsure of what the system holds.</summary>
        void Limit(Caps was, Caps caps)
        {
            lock (armed)
            {
                Arm(CapKind.MemoryNotice, was.MemoryNotice, caps.MemoryNotice);
                Arm(CapKind.MemoryCeiling, was.MemoryCeiling, caps.MemoryCeiling);
                Arm(CapKind.Processes, was.Processes, caps.Processes);
            }
            if (unsure || caps.MemoryCeiling != was.MemoryCeiling || caps.Processes != was.Processes)
            {
                var limits = new ExtendedLimits
                {
                    Basic = new BasicLimits { LimitFlags = (caps.MemoryCeiling is null ? 0 : JobMemory) | (caps.Processes is null ? 0 : ActiveProcess), ActiveProcessLimit = (uint)(caps.Processes ?? 0) },
                    JobMemoryLimit = (UIntPtr)(ulong)(caps.MemoryCeiling ?? 0),
                };
                if (!Set(job, ExtendedLimitInformation, limits)) throw new Win32Exception();
            }
            if (unsure || caps.MemoryNotice != was.MemoryNotice)
            {
                var notice = new NotificationLimits { JobMemoryLimit = (ulong)(caps.MemoryNotice ?? 0), LimitFlags = caps.MemoryNotice is null ? 0 : JobMemory };
                if (!Set(job, NotificationLimitInformation, notice)) throw new Win32Exception();
                if (caps.MemoryNotice is not null) ReadViolation();
            }
        }

        void Arm(CapKind kind, long? was, long? now)
        {
            if (now is null) armed.Remove(kind);
            else if (now != was) armed.Add(kind);
        }

        /// <summary>Its own rate, or none, given the share around it, then each job's inside it, whose share is of this one. A
        /// rate the system will not hold (under its fair-share scheduling, say) leaves the job with no rate, the one before
        /// taken off.</summary>
        void Share(double? of, int machine)
        {
            if (given.Processors is { } own && Set(job, CpuRateControlInformation, new CpuRate { Flags = RateEnable | RateHardCap, Rate = JobRates.Rate(own, of, machine) })) rated = true;
            else if (rated) rated = !Set(job, CpuRateControlInformation, new CpuRate());
            var mine = Held(of, machine) ?? of;
            foreach (var place in inside) place.Share(mine, machine);
        }

        double? Held(double? of, int machine) =>
            given.Processors is { } own && rated ? JobRates.Held(JobRates.Rate(own, of, machine), of, machine) : null;

        double? Effective(int machine)
        {
            var of = around?.Effective(machine);
            return Held(of, machine) ?? of;
        }

        void ReadViolation()
        {
            var size = Marshal.SizeOf<LimitViolation>();   // the system takes this class at its own size only
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!QueryInformationJobObject(job, LimitViolationInformation, buffer, (uint)size, out _)) throw new Win32Exception();
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        /// <summary>A notice of the job's, on the port's thread. A memory notice is told only while the job holds more than the
        /// notice set now: one queued from caps since replaced uses no arming of the new ones, and the system's, spent on it,
        /// is armed again.</summary>
        void Notice(uint message)
        {
            if (released) return;
            switch (message)
            {
                case NotificationLimitReached when given.MemoryNotice is { } notice:
                    if (Measuring(job, owner.time).Memory > notice) Tell(CapKind.MemoryNotice);
                    else lock (Shares) if (!released) ReadViolation();
                    break;
                case JobMemoryLimitReached: Tell(CapKind.MemoryCeiling); break;
                case ActiveProcessLimitReached: Tell(CapKind.Processes); break;
            }
        }

        void Tell(CapKind kind)
        {
            lock (armed) if (!armed.Remove(kind)) return;
            CapReached.Tell(Reached, new(kind, owner.time.GetElapsedTime(0, owner.time.GetTimestamp())));
        }

        /// <summary>Out of the groups around it first, so no share set around it reaches its job once closed.</summary>
        public void Dispose()
        {
            lock (Shares)
            {
                around?.inside.Remove(this);
                released = true;
                watch.Dispose();
                job.Dispose();
            }
        }
    }

    /// <summary>What a job's processes have used, its ended ones and its nested jobs' included: memory now and at peak as the
    /// job counts its commit (`JobObjectMemoryUsageInformation`, the system's own class, which the SDK lists only as reserved;
    /// the measure a job's memory limit holds to), its processor time and its processes alive.</summary>
    static Usage Measuring(SafeFileHandle job, TimeProvider time)
    {
        var size = Math.Max(Marshal.SizeOf<BasicAccounting>(), 2 * sizeof(ulong));
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            var at = time.GetElapsedTime(0, time.GetTimestamp());
            if (!QueryInformationJobObject(job, MemoryUsageInformation, buffer, 2 * sizeof(ulong), out _)) throw new Win32Exception();
            var (memory, peak) = (Marshal.ReadInt64(buffer), Marshal.ReadInt64(buffer, sizeof(ulong)));
            if (!QueryInformationJobObject(job, AccountingInformation, buffer, (uint)size, out _)) throw new Win32Exception();
            var accounting = Marshal.PtrToStructure<BasicAccounting>(buffer);
            return new(at, memory, peak, TimeSpan.FromTicks(accounting.TotalUserTime + accounting.TotalKernelTime), (int)accounting.ActiveProcesses);
        }
        finally { Marshal.FreeHGlobal(buffer); }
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
        readonly SystemProcesses owner;
        readonly PipeInput input;
        bool disposed, killed, asked, inputEnded, signalled;   // killed: by Daoris, not the tree's end with its root
        Usage? last;   // what it had used, read as it was disposed
        Task signalling = Task.CompletedTask;
        Task<Exit>? stopping;
        Task? disposing;   // one disposal, which a second awaits

        public SystemTree(int id, SafeProcessHandle process, SafeFileHandle job, IDisposable watch, TaskCompletionSource emptied, PipeInput input, Stream output, Stream error, SystemProcesses owner)
        {
            (Id, this.process, this.job, this.watch, this.emptied, Input, this.input, Output, Error, this.owner) = (id, process, job, watch, emptied, input, input, output, error, owner);
            Exited = Ending();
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
            lock (gate) return last ?? Measuring(job, owner.time);
        }

        // Told from what Daoris did: killed when it killed and the program carries its code (the system keeps a code a program
        // set first, so a kill landing as the program ends by itself leaves the program's own); stopped when it was asked;
        // else finished.
        async Task<Exit> Ending()
        {
            var code = await rootEnded.Task;
            await emptied.Task;
            lock (gate)
                return new Exit(killed && code == unchecked((int)KillCode) ? ExitKind.Killed : asked ? ExitKind.Stopped : ExitKind.Finished, code);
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
                if (!disposed && !Exited.IsCompleted) killed = TerminateJobObject(job, KillCode) || killed;
        }

        public void RequestStop()
        {
            lock (gate)
                if (!inputEnded) EndInput();
                else Signal();
        }

        public Task<Exit> StopAsync(TimeSpan grace)
        {
            lock (gate) return stopping ??= Stopping.Within(new(Exited, EndInput, Signal, Kill), grace, owner.time);
        }

        void EndInput()
        {
            lock (gate)
            {
                if (disposed || inputEnded || Exited.IsCompleted) return;
                (inputEnded, asked) = (true, true);
            }
            input.End();
        }

        /// <summary>Ctrl+Break by the helper, once, under a deadline counted from the ask.</summary>
        void Signal()
        {
            lock (gate)
            {
                if (disposed || signalled || Exited.IsCompleted) return;
                (signalled, asked) = (true, true);
                var at = owner.time.GetTimestamp();
                signalling = Task.Run(() => Send(at));
            }
        }

        /// <summary>A courtesy: a helper missing, refused, failing or overrunning changes nothing, and a stop's kill comes at its
        /// grace.</summary>
        async Task Send(long asked)
        {
            ITree? sender = null;
            SafeFileHandle? lent = null;
            try
            {
                uint[] members;
                lock (gate)
                {
                    if (disposed || Exited.IsCompleted || owner.helper is not { } helper) return;
                    members = Members();
                    lent = Lend();
                }
                var given = (long)lent.DangerousGetHandle();
                var spec = owner.helper with { Arguments = [.. owner.helper.Arguments, Breaker.Verb, given.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    .. members.Select(pid => pid.ToString(System.Globalization.CultureInfo.InvariantCulture))] };
                var start = owner.Start(spec, lent, around: [], capped: false);
                lent.Dispose();   // the helper holds its own now
                if (start is not StartResult.Started { Tree: var started }) return;
                sender = started;
                var left = HelperBound - owner.time.GetElapsedTime(asked);
                if (left > TimeSpan.Zero) await sender.Exited.WaitAsync(left, owner.time);
            }
            catch (Exception) { }
            finally
            {
                lent?.Dispose();
                if (sender is not null) await sender.DisposeAsync();   // one overrunning ends here
            }
        }

        /// <summary>The tree's job, for the helper to ask of a process: a handle that can only query it, made to be inherited.</summary>
        SafeFileHandle Lend()
        {
            var self = GetCurrentProcess();
            return DuplicateHandle(self, job, self, out var lent, JobQuery, inherit: true, 0) ? lent : throw new Win32Exception();
        }

        /// <summary>The tree's process ids, the root first, as the job holds them now: the consoles the helper tries.</summary>
        uint[] Members()
        {
            const int most = 1024;
            var size = 2 * sizeof(uint) + IntPtr.Size * most;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var ids = new List<uint> { (uint)Id };
                if (QueryInformationJobObject(job, ProcessIdListInformation, buffer, (uint)size, out _))
                    for (var i = 0; i < Math.Min(Marshal.ReadInt32(buffer, sizeof(uint)), most); i++)
                        if ((uint)Marshal.ReadIntPtr(buffer, 2 * sizeof(uint) + i * IntPtr.Size) is var pid && pid != Id) ids.Add(pid);
                return [.. ids];
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        public ValueTask DisposeAsync()
        {
            lock (gate) disposing ??= Task.Run(Disposing);
            return new(disposing);
        }

        async Task Disposing()
        {
            Kill();
            await Exited;
            Task sending;
            lock (gate)
            {
                disposed = true;
                sending = signalling;
            }
            try
            {
                await sending;   // a helper on its way, under its own deadline
            }
            finally
            {
                wait.Unregister(null);
                signal.Dispose();
                watch.Dispose();
                await Input.DisposeAsync();
                await Output.DisposeAsync();
                await Error.DisposeAsync();
                process.Dispose();
                try { lock (gate) last = Measuring(job, owner.time); }   // once Daoris let go of what ended (see the contract's Measure)
                finally { job.Dispose(); }   // released though its reading failed, which the disposal then tells
            }
        }

    }

    static uint ActiveProcesses(SafeFileHandle job)
    {
        var size = Marshal.SizeOf<BasicAccounting>();
        var buffer = Marshal.AllocHGlobal(size);
        try { return QueryInformationJobObject(job, AccountingInformation, buffer, (uint)size, out _) ? Marshal.PtrToStructure<BasicAccounting>(buffer).ActiveProcesses : uint.MaxValue; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>The program's input as the caller writes it: once the input ends, a write left waiting and a write after are
    /// refused as a broken pipe's are, with an <see cref="IOException"/>, not as a disposed stream's.</summary>
    sealed class PipeInput(Stream pipe) : Stream
    {
        volatile bool ended;

        public void End()
        {
            ended = true;
            pipe.Dispose();
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            if (ended) throw Ended();
            try { await pipe.WriteAsync(buffer, ct); }
            catch (Exception e) when (ended && e is ObjectDisposedException or OperationCanceledException or IOException) { throw Ended(); }
        }

        public override async Task FlushAsync(CancellationToken ct)
        {
            if (ended) return;
            try { await pipe.FlushAsync(ct); }
            catch (Exception e) when (ended && e is ObjectDisposedException or OperationCanceledException or IOException) { }
        }

        static IOException Ended() => new("the input has ended");

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count, default).GetAwaiter().GetResult();
        public override void Flush() => FlushAsync(default).GetAwaiter().GetResult();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) End();
            base.Dispose(disposing);
        }
    }

    /// <summary>A wait on a process handle the tree owns: it closes nothing of its own.</summary>
    sealed class ProcessWait : WaitHandle
    {
        public ProcessWait(SafeProcessHandle process) => SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false);
    }

    /// <summary>The jobs' notices: one completion port, one thread blocked on it, which hands each job's to its watcher (a
    /// tree's last process gone, a group's cap reached); a watcher's fault is kept from the thread, which every job needs.</summary>
    static class JobEvents
    {
        static readonly IntPtr Port = CreateIoCompletionPort(new IntPtr(-1), IntPtr.Zero, UIntPtr.Zero, 1);
        static readonly ConcurrentDictionary<nuint, Action<uint>> Watched = new();
        static long lastKey;

        static JobEvents() => new Thread(Pump) { IsBackground = true, Name = "daoris-job-notices" }.Start();

        /// <summary>Each notice of the job's handed to <paramref name="notice"/> on the port's thread, which it must not hold up.</summary>
        public static IDisposable Watch(SafeFileHandle job, Action<uint> notice)
        {
            var key = (nuint)Interlocked.Increment(ref lastKey);
            Watched[key] = notice;
            if (!Set(job, AssociateCompletionPortInformation, new AssociatePort { CompletionKey = (IntPtr)key, CompletionPort = Port }))
            {
                Watched.TryRemove(key, out _);
                throw new Win32Exception();
            }
            return new Forget(key);
        }

        static void Pump()
        {
            while (true)
                if (GetQueuedCompletionStatus(Port, out var message, out var key, out _, uint.MaxValue) && Watched.TryGetValue(key, out var notice))
                    try { notice(message); }
                    catch (Exception) { }   // a job closed meanwhile, or a watcher's own fault: the next job's notice still comes
        }

        sealed class Forget(nuint key) : IDisposable
        {
            public void Dispose() => Watched.TryRemove(key, out _);
        }
    }

    const int HandleListAttribute = 0x00020002, JobListAttribute = 0x0002000D, UseStdHandles = 0x00000100;
    const uint ExtendedStartupInfoPresent = 0x00080000, UnicodeEnvironment = 0x00000400, NoWindow = 0x08000000, InheritFlag = 1;
    const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, FileReadAttributes = 0x0080, FileWriteAttributes = 0x0100;
    const int AccountingInformation = 1, ProcessIdListInformation = 3, AssociateCompletionPortInformation = 7, ExtendedLimitInformation = 9, Buffer = 1 << 16;
    const int NotificationLimitInformation = 12, LimitViolationInformation = 13, CpuRateControlInformation = 15, MemoryUsageInformation = 28;
    const uint KillOnJobClose = 0x2000, DieOnUnhandledException = 0x400, ActiveProcess = 0x8, JobMemory = 0x200, JobQuery = 0x0004;
    const uint ActiveProcessLimitReached = 3, ActiveProcessZero = 4, JobMemoryLimitReached = 10, NotificationLimitReached = 11;   // a job's notices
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

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DuplicateHandle(IntPtr sourceProcess, SafeFileHandle source, IntPtr targetProcess, out SafeFileHandle target, uint access, bool inherit, uint options);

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
