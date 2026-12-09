using System.Collections;
using System.Diagnostics;
using Daoris.Hal;
using Daoris.Testing;

// The behaviour stub as a real program: its arguments, environment, folder and console handed to the one script language
// the stand-in runs in memory. The stop signal it takes is the console's Ctrl+Break; one it does not take ends it by the
// system's default handler.
var environment = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
    .ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? "", StringComparer.OrdinalIgnoreCase);
var stop = new CancellationTokenSource();
var taken = 0;
return await Behaviour.Run(new ProgramIo(args, environment, FilePath.Parse(Directory.GetCurrentDirectory()),
    Console.OpenStandardInput(), Console.OpenStandardOutput(), Console.OpenStandardError(),
    TakeStopSignal: () =>
    {
        if (Interlocked.Exchange(ref taken, 1) == 0)
            Console.CancelKeyPress += (_, e) =>
            {
                if (e.SpecialKey != ConsoleSpecialKey.ControlBreak) return;
                e.Cancel = true;
                stop.Cancel();
            };
        return stop.Token;
    },
    Spawn: script => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [script]) { UseShellExecute = false })!.Dispose()), CancellationToken.None);
