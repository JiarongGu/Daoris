using System.Diagnostics;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>Nothing Daoris starts outlives it: a host that dies, however it dies, leaves no program it started running.
/// The program is a copy of the system's ping under a name of the case's own, so what is left is found by that name.</summary>
public sealed class HostTests : IDisposable
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly string Host = typeof(HostTests).Assembly.Location;   // run by `dotnet`: a test project builds no executable of its own
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    string Program()
    {
        var name = "daoris-held-" + Guid.NewGuid().ToString("N")[..12];
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), scratch.Sub(name + ".exe"));
        return scratch.Sub(name + ".exe");
    }

    [Fact]
    public async Task A_host_killed_as_a_crash_leaves_none_of_its_programs_running_loose_or_in_groups()
    {
        var program = Program();
        using var host = Process.Start(new ProcessStartInfo("dotnet", [Host, "hold", program, "-n", "600", "127.0.0.1"])
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true })!;
        var running = new List<Process>();
        try
        {
            for (var i = 0; i < 6; i++) running.Add(Process.GetProcessById(int.Parse((await host.StandardOutput.ReadLineAsync().WaitAsync(Bound))!)));
            host.Kill();   // no code of the host runs: as a crash
            foreach (var process in running) await process.WaitForExitAsync().WaitAsync(Bound);
        }
        finally
        {
            foreach (var process in running) process.Dispose();
        }
    }

    [Fact]
    public async Task A_host_that_ends_while_it_starts_programs_leaves_none_of_them_running()
    {
        var program = Program();
        for (var round = 0; round < 3; round++)
        {
            using (var host = Process.Start(new ProcessStartInfo("dotnet", [Host, "starts", program, "-n", "600", "127.0.0.1"]) { UseShellExecute = false })!)
                await host.WaitForExitAsync().WaitAsync(Bound);
            foreach (var left in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(program)))
                using (left)
                    await left.WaitForExitAsync().WaitAsync(Bound);   // one held outside every job would run on: ping for ten minutes
        }
    }
}
