using Daoris.Hal;
using Daoris.Hal.Windows;

/// <summary>The test assembly's own entry, which the test runner never calls: a host that starts programs, for the cases that
/// end it as a crash would (<see cref="Daoris.Hal.Windows.Tests.HostTests"/>).
/// `hold <program> <arguments>`: starts four trees (two loose, two in a group), prints each id, and waits on its input,
/// which nobody writes. `starts <program> <arguments>`: starts trees from three threads, loose and in a group, and ends
/// with code 0 once one has started in each place, while the threads still start more. `asks <program> <arguments>`: asks
/// the program to stop once it has written a line, and prints its end. It enters first, as every host does.</summary>
static class Program
{
    static async Task<int> Main(string[] args)
    {
        var processes = new SystemProcesses();
        if (processes.Enter(args) is { } done) return done;
        if (args is not [var mode, var program, .. var arguments]) return 2;
        var environment = new Dictionary<string, string> { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")! };
        var spec = new StartSpec(program, arguments, environment, new WindowsPaths().FromSystem(Path.GetDirectoryName(program)!));
        if (mode == "hold")
        {
            var group = processes.OpenGroup();
            foreach (var start in new Func<StartSpec, StartResult>[] { processes.Start, processes.Start, group.Start, group.Start })
                Console.WriteLine(((StartResult.Started)start(spec)).Tree.Id);
            using var input = new StreamReader(Console.OpenStandardInput());
            await input.ReadLineAsync().WaitAsync(TimeSpan.FromMinutes(2));
            return 0;
        }
        if (mode == "asks")
        {
            await using var tree = ((StartResult.Started)processes.Start(spec)).Tree;
            using var output = new StreamReader(tree.Output);
            await output.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20));   // it took the signal before the ask
            await new Grace(TimeSpan.Zero, TimeSpan.FromSeconds(10)).GiveAsync(tree, TimeProvider.System);
            tree.Kill();
            Console.WriteLine(await tree.Exited);
            return 0;
        }
        if (mode == "starts")
        {
            var group = processes.OpenGroup();
            Func<StartSpec, StartResult>[] places = [processes.Start, group.Start, processes.Start];
            var first = new List<Task>();
            foreach (var place in places)
            {
                var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                first.Add(started.Task);
                new Thread(() =>
                {
                    for (; ; )
                        if (place(spec) is StartResult.Started) started.TrySetResult();
                }) { IsBackground = true }.Start();
            }
            await Task.WhenAll(first).WaitAsync(TimeSpan.FromMinutes(2));
            Environment.Exit(0);
        }
        return 2;
    }
}
