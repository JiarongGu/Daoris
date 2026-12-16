using Daoris.Captures.Claude;
using Daoris.Captures.Codex;
using Daoris.Hal.Windows;

var provider = Command.Choose(args);
if (provider == null || !Directory.Exists(args[1]) || !File.Exists("Daoris.Rebuild.slnx")
    || string.IsNullOrWhiteSpace(args[2]) || !OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("From the repository root on Windows, supply claude or codex, a signed-in account folder and a model.");
    Console.Error.WriteLine("For Claude only, append --dedicated-home if no other session uses that home during capture.");
    return 2;
}

using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; deadline.Cancel(); };
try
{
    var capture = await Capture.Run(provider, Directory.GetCurrentDirectory(), args[1], args[2],
        new SystemFiles(), new SystemProcesses(), deadline.Token);
    foreach (var line in capture.Report) Console.WriteLine(line);
    Console.WriteLine(provider.Output(capture.Runs[0]));
    return capture.Passed ? 0 : 1;
}
catch (Exception e)
{
    Console.Error.WriteLine(Command.Failure(e));
    return 2;
}

static class Command
{
    public static string Failure(Exception error) => error switch
    {
        AggregateException errors => string.Join(Environment.NewLine, errors.InnerExceptions.Select(Failure)),
        InvalidDataException => error.Message,
        OperationCanceledException => "Capture cancelled or timed out.",
        _ => $"Capture failed ({error.GetType().Name}). Check the account folder, PATH and repository access."
    };

    public static Provider? Choose(string[] args) => args switch
    {
        ["claude", _, _] or ["claude", _, _, "--dedicated-home"] => new ClaudeCapture(args.Length == 4),
        ["codex", _, _] => new CodexCapture(),
        _ => null
    };
}
