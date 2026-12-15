using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Hal.Windows;

public sealed partial class SystemProcesses
{
    internal static uint GroupFlags(int? processes) => KillOnJobClose | (processes is null ? 0 : ActiveProcess);

    /// <summary>A group's place is a nested job. A kill leaves it open for starts. Only an end terminates the job
    /// itself, which covers descendants even after their root has gone.</summary>
    sealed class JobPlace : IGroupPlace
    {
        static readonly object Shares = new();   // every job's caps, and its share, which a share around it changes
        readonly SystemProcesses processes;
        readonly JobPlace? around;
        readonly SafeFileHandle job;
        readonly IDisposable watch;
        readonly JobExits exits;
        readonly List<JobPlace> inside = [];
        readonly HashSet<CapKind> armed = [];
        Caps given = new();   // the caps as last set
        bool unsure;   // a refused change the system could not be put back from: every limit is written next time
        bool rated;           // a rate of its own is set on the job
        volatile bool released;

        public JobPlace(SystemProcesses processes, JobPlace? around)
        {
            (this.processes, this.around) = (processes, around);
            job = CreateJobObjectW(IntPtr.Zero, null);
            if (job.IsInvalid) throw new Win32Exception();
            exits = new JobExits(OpenMember);
            try
            {
                LimitProcesses(null);
                watch = JobEvents.Watch(job, Notice);
            }
            catch { job.Dispose(); throw; }
            if (around is not null) lock (Shares) around.inside.Add(this);
        }

        public event Action<CapReached>? Reached;

        IReadOnlyList<SafeFileHandle> Chain() => around is null ? [job] : [.. around.Chain(), job];

        public StartResult Start(StartSpec spec) => processes.Start(spec, Chain(), Capped());

        /// <summary>Whether a process cap holds it, its own or one around it.</summary>
        bool Capped() => given.Processes is not null || around?.Capped() == true;

        public IGroupPlace Open() => new JobPlace(processes, this);

        public Usage Measure() => Measuring(job);

        public void Terminate(IReadOnlyList<ITree> roots)
        {
            foreach (SystemTree root in roots) root.Killing();
            SystemProcesses.Terminate(job);
        }

        // The job can report zero before a grandchild's process handle signals (note 47). Keep the handles we
        // saw join until they signal. A notice can be missed, so the group always checks job accounting too.
        public Task FlushAsync() => JobEvents.FlushAsync();

        public bool TrySeal()
        {
            lock (Shares)
            {
                if (!exits.Empty()) return false;
                released = true;   // even a notice the pump already looked up must now pass us by
                watch.Dispose();
                exits.Dispose();
                return true;
            }
        }

        WaitHandle? OpenMember(int id)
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
            return null;   // the id was reused
        }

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
                given = caps;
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
            lock (armed) CapReached.Arm(armed, was, caps);
            if (unsure || caps.Processes != was.Processes) LimitProcesses(caps.Processes);
            if (unsure || caps.MemoryNotice != was.MemoryNotice)
            {
                var notice = new NotificationLimits { JobMemoryLimit = (ulong)(caps.MemoryNotice ?? 0), LimitFlags = caps.MemoryNotice is null ? 0 : JobMemory };
                if (!Set(job, NotificationLimitInformation, notice)) throw new Win32Exception();
                if (caps.MemoryNotice is not null) ReadViolation();
            }
        }

        void LimitProcesses(int? limit)
        {
            var limits = new ExtendedLimits
            {
                Basic = new BasicLimits { LimitFlags = GroupFlags(limit), ActiveProcessLimit = (uint)(limit ?? 0) },
            };
            if (!Set(job, ExtendedLimitInformation, limits)) throw new Win32Exception();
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
        /// is armed again, the memory weighed once more after, as a crossing in between is told by no notice.</summary>
        void Notice(uint message, IntPtr detail)
        {
            CapKind? told = null;
            lock (Shares)
            {
                if (released) return;
                switch (message)
                {
                    case NewProcess: exits.Joined((int)detail); break;
                    case NotificationLimitReached when given.MemoryNotice is { } notice:
                        if (Measuring(job).Memory > notice) told = CapKind.MemoryNotice;
                        else
                        {
                            ReadViolation();
                            if (Measuring(job).Memory > notice) told = CapKind.MemoryNotice;
                        }
                        break;
                    case ActiveProcessLimitReached: told = CapKind.Processes; break;
                }
                if (told is { } kind) lock (armed) if (!armed.Remove(kind)) told = null;
            }
            if (told is { } tell) CapReached.Tell(Reached, new(tell));
        }

        /// <summary>Out of the groups around it first, so no share set around it reaches its job once closed.</summary>
        public void Dispose()
        {
            lock (Shares)
            {
                around?.inside.Remove(this);
                job.Dispose();
            }
        }
    }

    internal sealed class JobExits(Func<int, WaitHandle?> open) : IDisposable
    {
        readonly Dictionary<WaitHandle, RegisteredWaitHandle> exits = [];
        readonly HashSet<int> unverified = [];

        public void Joined(int id)
        {
            unverified.Add(id);
            try { Verify(id); }
            catch (Exception e) when (e is Win32Exception or IOException) { }   // retry at the end, off the pump
        }

        void Verify(int id)
        {
            WaitHandle? exit;
            try { exit = open(id); }
            catch (Win32Exception e) when (e.NativeErrorCode == InvalidParameter) { exit = null; }   // the process is gone
            if (exit is not null)
            {
                try
                {
                    lock (exits) exits[exit] = ThreadPool.RegisterWaitForSingleObject(exit, (_, _) => Release(exit), null, Timeout.Infinite, executeOnlyOnce: true);
                }
                catch { exit.Dispose(); throw; }
            }
            unverified.Remove(id);
        }

        void Release(WaitHandle exit)
        {
            lock (exits)
            {
                if (!exits.Remove(exit, out var wait)) return;
                wait.Unregister(null);
                exit.Dispose();
            }
        }

        public bool Empty()
        {
            while (unverified.Count != 0) Verify(unverified.First());
            lock (exits) return exits.Keys.All(exit => exit.WaitOne(0));
        }

        public void Dispose()
        {
            lock (exits) foreach (var exit in exits.Keys.ToArray()) Release(exit);
        }
    }

    /// <summary>The jobs' notices: one completion port, one thread blocked on it, which hands each job's to its watcher (a
    /// group's cap reached); a watcher's fault is kept from the thread, which every job needs.</summary>
    static class JobEvents
    {
        static readonly IntPtr Port = CreateIoCompletionPort(new IntPtr(-1), IntPtr.Zero, UIntPtr.Zero, 1);
        static readonly ConcurrentDictionary<nuint, Action<uint, IntPtr>> Watched = new();
        static long lastKey;

        static JobEvents() => new Thread(Pump) { IsBackground = true, Name = "daoris-job-notices" }.Start();

        /// <summary>Each notice of the job's handed to <paramref name="notice"/> on the port's thread, which it must not hold up.</summary>
        public static IDisposable Watch(SafeFileHandle job, Action<uint, IntPtr> notice)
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

        // One reader for the entire port. A fresh key keeps each group's marker distinct even across retries.
        public static Task FlushAsync()
        {
            var key = (nuint)Interlocked.Increment(ref lastKey);
            var passed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Watched[key] = (message, detail) =>
            {
                Watched.TryRemove(key, out _);
                passed.SetResult();
            };
            if (PostQueuedCompletionStatus(Port, 0, key, IntPtr.Zero)) return passed.Task;
            var failure = new Win32Exception();
            Watched.TryRemove(key, out _);
            throw failure;
        }

        static void Pump()
        {
            while (true)
                if (GetQueuedCompletionStatus(Port, out var message, out var key, out var detail, uint.MaxValue) && Watched.TryGetValue(key, out var notice))
                    try { notice(message, detail); }
                    catch (Exception) { }   // a job closed meanwhile, or a watcher's own fault: the next job's notice still comes
        }

        sealed class Forget(nuint key) : IDisposable
        {
            public void Dispose() => Watched.TryRemove(key, out _);
        }
    }
}
