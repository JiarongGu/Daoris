using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

public sealed partial class SystemProcesses
{
    /// <summary>A group's place is a job around its programs' own. Ending the job itself covers descendants even after their
    /// root has gone.</summary>
    sealed class JobPlace : IGroupPlace
    {
        readonly object gate = new();
        readonly SystemProcesses processes;
        readonly SafeFileHandle job = NewJob();
        readonly IDisposable watch;
        readonly JobExits exits;
        bool released;

        public JobPlace(SystemProcesses processes)
        {
            this.processes = processes;
            exits = new JobExits(id => Member(job, id));
            try { watch = JobEvents.Watch(job, Notice); }
            catch { job.Dispose(); throw; }
        }

        public StartResult Start(StartSpec spec) => processes.Start(spec, job);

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
            lock (gate)
            {
                if (!exits.Empty()) return false;
                released = true;   // even a notice the pump already looked up must now pass us by
                watch.Dispose();
                exits.Dispose();
                return true;
            }
        }

        void Notice(uint message, IntPtr detail)
        {
            lock (gate)
                if (!released && message == NewProcess) exits.Joined((int)detail);
        }

        public void Dispose() => job.Dispose();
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

    /// <summary>The jobs' notices: one completion port, one thread blocked on it, which hands each job's to its watcher; a
    /// watcher's fault is kept from the thread, which every job needs.</summary>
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
