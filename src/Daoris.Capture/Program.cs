var platform = CapturePlatform.Open();
if (platform.Enter(args) is { } done) return done;
var provider = Command.Choose(args);
if (provider == null || !Directory.Exists(args[1]) || !File.Exists("Daoris.Rebuild.slnx")
    || string.IsNullOrWhiteSpace(args[2]) || !CapturePlatform.Available)
{
    foreach (var line in Command.Help()) Console.Error.WriteLine(line);
    return 2;
}

using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; deadline.Cancel(); };
try
{
    var capture = await Capture.Run(provider, Directory.GetCurrentDirectory(), args[1], args[2],
        platform, CapturePlatform.Watch, deadline.Token);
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

    public static Provider? Choose(string[] args) => args is [var word, _, _, .. var options]
        && Provider.All().FirstOrDefault(p => p.Word == word) is { } provider && provider.Options(options) ? provider : null;

    public static IEnumerable<string> Help() =>
    [
        "From the repository root, supply a driver, a signed-in account folder and a model, then that driver's options:",
        .. Provider.All().Select(p => "  " + p.Help)
    ];
}
