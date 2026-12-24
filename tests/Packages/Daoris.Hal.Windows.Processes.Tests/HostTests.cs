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

    /// <summary>Ends what a failed case left behind, so a failure leaves no ping running for ten minutes.</summary>
    static async Task Reap(IEnumerable<Process> processes)
    {
        foreach (var process in processes)
            using (process)
                try
                {
                    if (!process.HasExited) process.Kill();
                    await process.WaitForExitAsync().WaitAsync(Bound);
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }   // it had ended
    }

    [Fact]
    public async Task A_host_killed_as_a_crash_leaves_none_of_its_programs_running_loose_or_in_a_group()
    {
        var program = Program();
        var host = Process.Start(new ProcessStartInfo("dotnet", [Host, "hold", program, "-n", "600", "127.0.0.1"])
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true })!;
        var running = new List<Process>();
        try
        {
            for (var i = 0; i < 4; i++) running.Add(Process.GetProcessById(int.Parse((await host.StandardOutput.ReadLineAsync().WaitAsync(Bound))!)));
            host.Kill();   // no code of the host runs: as a crash
            foreach (var process in running) await process.WaitForExitAsync().WaitAsync(Bound);
        }
        finally
        {
            await Reap([host, .. running]);
        }
    }

    [Fact]
    public async Task A_host_that_enters_first_can_ask_a_program_it_started_to_stop()
    {
        var stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Testing.exe");
        using var host = Process.Start(new ProcessStartInfo("dotnet", [Host, "asks", stub, "onbreak 42; print ready; hang"])
            { UseShellExecute = false, RedirectStandardOutput = true })!;
        try { Assert.Equal(new Exit(ExitKind.Stopped, 42).ToString(), (await host.StandardOutput.ReadToEndAsync().WaitAsync(Bound)).Trim()); }
        finally { await Reap([host]); }
    }

    [Fact]
    public async Task A_host_that_ends_while_it_starts_programs_leaves_none_of_them_running()
    {
        var program = Program();
        var name = Path.GetFileNameWithoutExtension(program);
        var hosts = new List<Process>();
        try
        {
            var host = Process.Start(new ProcessStartInfo("dotnet", [Host, "starts", program, "-n", "600", "127.0.0.1"]) { UseShellExecute = false })!;
            hosts.Add(host);
            await host.WaitForExitAsync().WaitAsync(Bound);
            Assert.Equal(0, host.ExitCode);   // it started one in each place, and ended as it meant to
            foreach (var left in Process.GetProcessesByName(name))
                using (left)
                    await left.WaitForExitAsync().WaitAsync(Bound);   // one held outside every job would run on: ping for ten minutes
        }
        finally
        {
            await Reap(hosts);   // first, so no host starts another after the search below
            await Reap(Process.GetProcessesByName(name));
        }
    }
}
