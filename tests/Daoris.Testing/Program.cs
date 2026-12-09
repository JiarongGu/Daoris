using System.Collections;
using System.Diagnostics;
using Daoris.Hal;
using Daoris.Testing;

// The behaviour stub as a real program: its arguments, environment, folder and console handed to the one script language
// the stand-in runs in memory.
var environment = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
    .ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? "", StringComparer.OrdinalIgnoreCase);
return await Behaviour.Run(new ProgramIo(args, environment, FilePath.Parse(Directory.GetCurrentDirectory()),
    Console.OpenStandardInput(), Console.OpenStandardOutput(), Console.OpenStandardError(),
    Spawn: script => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [script]) { UseShellExecute = false })!.Dispose()), CancellationToken.None);
