using System.Diagnostics;
using Xunit;

namespace Daoris.Kernel.Tests;

// The programs started here are the shell's own no-op; no agent is ever started.
[Trait(Category.Name, Category.Process)]
public class ChildTests
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    // A child killed and disposed at once, as the failure path of a start does, while its registered wait fires: the wait's callback never
    // throws on a pool thread (that takes the host down) and its exit still completes.
    [Fact]
    public async Task A_child_killed_and_disposed_at_once_still_completes_its_exit_and_throws_nowhere()
    {
        if (!OperatingSystem.IsWindows()) return;
        var unhandled = new List<Exception>();
        void Seen(object? _, UnhandledExceptionEventArgs e) { lock (unhandled) unhandled.Add((Exception)e.ExceptionObject); }
        AppDomain.CurrentDomain.UnhandledException += Seen;
        try
        {
            // At most 200 rounds, and past the twentieth only while ten seconds have not passed: each is a process start, and two runs of the
            // solution at once took 200 of them past the test host's hang watch.
            var clock = Stopwatch.StartNew();
            for (var round = 0; round < 200 && (round < 20 || clock.Elapsed < TimeSpan.FromSeconds(10)); round++)
            {
                using var job = JobObject.Create()!;
                var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe") { UseShellExecute = false };
                info.ArgumentList.Add("/c");
                info.ArgumentList.Add("exit 0");
                var child = Child.StartIn(job, info);
                child.Kill();
                child.Dispose();
                await child.Exited.WaitAsync(Guard);
            }
        }
        finally { AppDomain.CurrentDomain.UnhandledException -= Seen; }
        lock (unhandled) Assert.Empty(unhandled);
    }

    // A program this product starts at the same moment must not inherit this child's pipe ends: it would hold the output open as long as it ran. The
    // programs started beside the child run until the round ends them, so one holding the child's output keeps the read open to the guard: the test
    // asserts that the read ends, never how soon, and a loaded machine only makes it slower.
    [Fact]
    public async Task A_program_started_meanwhile_does_not_hold_the_childs_output_open()
    {
        if (!OperatingSystem.IsWindows()) return;
        // At most forty rounds, and past the fifth only while ten seconds have not passed: a loaded machine runs fewer, and never overruns the test host's hang watch.
        var clock = Stopwatch.StartNew();
        for (var round = 0; round < 40 && (round < 5 || clock.Elapsed < TimeSpan.FromSeconds(10)); round++)
        {
            var others = new List<Child>();
            var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var beside = Task.Run(() =>   // eight starts, the child's among them
            {
                for (var at = 0; at < 8; at++)
                {
                    var other = Child.Start(new ProcessStartInfo("ping", "-n 600 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true });
                    lock (others) others.Add(other);
                    first.TrySetResult();
                }
            });
            try
            {
                await first.Task.WaitAsync(Guard);
                using var job = JobObject.Create()!;
                var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe") { UseShellExecute = false };
                info.ArgumentList.Add("/c");
                info.ArgumentList.Add("exit 0");
                var child = Child.StartIn(job, info);
                child.Resume();
                using var bound = new CancellationTokenSource(Guard);
                await child.Output.ReadToEndAsync(bound.Token);   // every program started beside it still runs
                child.Dispose();
            }
            finally
            {
                await beside;
                lock (others) foreach (var other in others) { other.Kill(); other.Dispose(); }
            }
        }
    }
}
