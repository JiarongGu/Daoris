using Daoris.Hal;
using Daoris.Hal.Windows;

/// <summary>The test assembly's own entry, which the test runner never calls: a host that starts programs through the
/// platform, for the cases that end it as a crash would (<see cref="Daoris.Hal.Windows.Tests.HostTests"/>).
/// `hold <program> <arguments>`: starts six trees (two loose, two in a group, two in its inner group), prints each id, and
/// waits on its input, which nobody writes. `starts <program> <arguments>`: starts trees from four threads, loose and in
/// groups, and ends with code 0 once twelve have started, while the threads still start more.</summary>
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
            var group = processes.OpenGroup();
            IProcesses[] places = [processes, group, group.OpenGroup(), processes];
            var started = 0;
            using var twelve = new ManualResetEventSlim();
            foreach (var place in places)
                new Thread(() =>
                {
                    for (; ; )
                        if (place.Start(spec) is StartResult.Started && Interlocked.Increment(ref started) == 12) twelve.Set();
                }) { IsBackground = true }.Start();
            twelve.Wait();
            Environment.Exit(0);
        }
        return 2;
    }
}
