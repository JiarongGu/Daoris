using Daoris.Hal;
using Daoris.Hal.Windows;

/// <summary>The test assembly's own entry, which the test runner never calls: a host that starts programs through the
/// platform, for the cases that end it as a crash would (<see cref="Daoris.Hal.Windows.Tests.HostTests"/>).
/// `hold <program> <arguments>`: starts six trees (two loose, two in a group, two in its inner group), prints each id, and
/// waits on its input, which nobody writes. `starts <program> <arguments>`: starts trees from four threads and ends while
/// they still start them.</summary>
static class Program
{
    static int Main(string[] args)
    {
        if (args is not [var mode, var program, .. var arguments]) return 2;
        var environment = new Dictionary<string, string> { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")! };
        var spec = new StartSpec(program, arguments, environment, FilePath.Parse(Path.GetDirectoryName(program)!));
        var processes = new SystemProcesses();
        if (mode == "hold")
        {
            var group = processes.OpenGroup();
            var inner = group.OpenGroup();
            foreach (var scope in new IProcesses[] { processes, processes, group, group, inner, inner })
                Console.WriteLine(((StartResult.Started)scope.Start(spec)).Tree.Id);
            Console.In.ReadLine();
            return 0;
        }
        if (mode == "starts")
        {
            using var twelve = new CountdownEvent(12);
            for (var thread = 0; thread < 4; thread++)
                new Thread(() =>
                {
                    for (; ; )
                    {
                        processes.Start(spec);
                        if (!twelve.IsSet) twelve.Signal();
                    }
                }) { IsBackground = true }.Start();
            twelve.Wait();
            Environment.Exit(0);
        }
        return 2;
    }
}
