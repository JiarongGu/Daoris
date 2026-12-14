using Daoris.Driver.Claude;
using Daoris.Hal.Windows;

if (args is not [var home, var model] || !Directory.Exists(home) || !File.Exists("Daoris.Rebuild.slnx")
    || string.IsNullOrWhiteSpace(model) || !OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("From the repository root on Windows, supply a signed-in Claude account folder and a model.");
    return 2;
}
using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; deadline.Cancel(); };
try
{
    var capture = await Capture.Run(Directory.GetCurrentDirectory(), home, model, new SystemFiles(), new SystemProcesses(),
        deadline.Token, machineSettings: true);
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
