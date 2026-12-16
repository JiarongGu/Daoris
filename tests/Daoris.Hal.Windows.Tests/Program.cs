using Daoris.Hal;
using Daoris.Hal.Windows;

/// <summary>The test assembly's own entry, which the test runner never calls: a host that starts programs through the
/// platform, for the cases that end it as a crash would (<see cref="Daoris.Hal.Windows.Tests.HostTests"/>).
/// `hold <program> <arguments>`: starts six trees (two loose, two in a group, two in its inner group), prints each id, and
/// waits on its input, which nobody writes. `starts <program> <arguments>`: starts trees from four threads, loose and in
/// groups, and ends with code 0 once one has started in each place, while the threads still start more. Started with
/// the stop signal's verb, it is the helper (<see cref="Daoris.Hal.Windows.Breaker"/>), as a host composing the platform is.</summary>
static class Program
{
    static async Task<int> Main(string[] args)
    {
        if (Breaker.Asked(args)) return Breaker.Run(args);   // started again as the stop signal's helper
        if (args is not [var mode, var program, .. var arguments]) return 2;
        var environment = new Dictionary<string, string> { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")! };
        var spec = new StartSpec(program, arguments, environment, new WindowsPaths().FromSystem(Path.GetDirectoryName(program)!));
        var processes = new SystemProcesses();
        if (mode == "hold")
        {
            var group = processes.OpenGroup();
            var inner = group.OpenGroup();
            foreach (var scope in new IProcesses[] { processes, processes, group, group, inner, inner })
                Console.WriteLine(((StartResult.Started)scope.Start(spec)).Tree.Id);
            using var input = new StreamReader(Console.OpenStandardInput());
            await input.ReadLineAsync().WaitAsync(TimeSpan.FromMinutes(2));
            return 0;
        }
        if (mode == "starts")
        {
            var group = processes.OpenGroup();
            IProcesses[] places = [processes, group, group.OpenGroup(), processes];
            var first = new List<Task>();
            foreach (var place in places)
            {
                var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                first.Add(started.Task);
                new Thread(() =>
                {
                    for (; ; )
                        if (place.Start(spec) is StartResult.Started) started.TrySetResult();
                }) { IsBackground = true }.Start();
            }
            await Task.WhenAll(first).WaitAsync(TimeSpan.FromMinutes(2));
            Environment.Exit(0);
        }
        return 2;
    }
}
