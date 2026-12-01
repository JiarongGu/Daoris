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
            for (var round = 0; round < 200; round++)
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
            await Task.Delay(300);
        }
        finally { AppDomain.CurrentDomain.UnhandledException -= Seen; }
        lock (unhandled) Assert.Empty(unhandled);
    }
}
