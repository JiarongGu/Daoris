using Daoris.Driver.Claude;
using Daoris.Hal.Windows;

if (args is not ([_, _] or [_, _, "--dedicated-home"]) || !Directory.Exists(args[0]) || !File.Exists("Daoris.Rebuild.slnx")
    || string.IsNullOrWhiteSpace(args[1]) || !OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("From the repository root on Windows, supply a signed-in Claude account folder and a model.");
    Console.Error.WriteLine("Append --dedicated-home only if no other session uses that home during capture.");
    return 2;
}
using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; deadline.Cancel(); };
try
{
    var capture = await Capture.Run(Directory.GetCurrentDirectory(), args[0], args[1], new SystemFiles(), new SystemProcesses(),
        deadline.Token, machineSettings: true, dedicatedHome: args.Length == 3);
    foreach (var line in capture.Report) Console.WriteLine(line);
    Console.WriteLine($"tests/Daoris.Driver.Claude.Tests/Captures/{capture.Runs[0].Arguments.Last()}.json");
    return capture.Passed ? 0 : 1;
}
catch (Exception e)
{
    Console.Error.WriteLine(e switch
    {
        InvalidDataException => e.Message,
        OperationCanceledException => "Capture cancelled or timed out.",
        _ => $"Capture failed ({e.GetType().Name}). Check the account folder, PATH and repository access."
    });
    return 2;
}
