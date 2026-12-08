using Daoris.Kernel;

namespace Daoris.Hal.Tests;

/// <summary>The test assembly's own entry, which the test runner never calls: `dotnet Daoris.Hal.Tests.dll starts <records> <program> <arguments>` is a host that
/// starts the program through the real side on four threads and ends while they still start it, as a test host ends while the fleet's reads start their
/// agents (<see cref="HeldProcessesTests.A_host_that_ends_while_it_starts_processes_leaves_none_of_them_running"/>).</summary>
static class Program
{
    static int Main(string[] args)
    {
        if (args is not ["starts", var records, var program, .. var arguments]) return 2;
        var held = new HeldProcesses(records);
        var started = 0;
        for (var thread = 0; thread < 4; thread++)
            new Thread(() =>
            {
                for (; ; )
                {
                    held.Start(new ProcessSpec(program, arguments, Path.GetDirectoryName(program)!, new Dictionary<string, string?>(), false, null), "host");
                    Interlocked.Increment(ref started);
                }
            }) { IsBackground = true }.Start();
        while (Volatile.Read(ref started) < 12) Thread.Sleep(1);
        Environment.Exit(0);
        return 0;
    }
}
