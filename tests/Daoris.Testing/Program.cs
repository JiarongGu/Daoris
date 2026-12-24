using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Daoris.Hal;
using Daoris.Testing;

if (args is ["acp", ..]) return await AcpStandIn.RunAsync(args.ElementAtOrDefault(1));

// The behaviour stub as a real program: its arguments, environment, folder and console handed to the one script language
// the stand-in runs in memory. The stop signal it takes is the console's Ctrl+Break; one it does not take ends it by the
// system's default handler.
var held = new List<nint>();   // memory committed, kept to the end
var environment = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
    .ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? "", StringComparer.OrdinalIgnoreCase);
// The stub runs on Windows only (its steps call kernel32); its folder is read as WindowsPaths reads a plain one, which this
// project, referencing the contract alone, cannot call.
return await Behaviour.Run(new ProgramIo(args, environment, FilePath.Parse(Directory.GetCurrentDirectory().Replace('\\', '/')),
    Console.OpenStandardInput(), Console.OpenStandardOutput(), Console.OpenStandardError(),
    TakeStopSignal: handler => Console.CancelKeyPress += async (_, e) =>
    {
        if (e.SpecialKey != ConsoleSpecialKey.ControlBreak) return;
        e.Cancel = true;
        await handler();
    },
    Commit: bytes => held.Add(Marshal.AllocHGlobal((nint)bytes)),
    Busy: span =>
    {
        using var process = Process.GetCurrentProcess();
        var until = process.TotalProcessorTime + span;
        var work = new byte[1024 * 1024];
        do
        {
            System.Security.Cryptography.SHA256.HashData(work);
            process.Refresh();
        } while (process.TotalProcessorTime < until);
    },
    Spawn: async script =>
    {
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [script]) { UseShellExecute = false })!;
        await child.WaitForExitAsync();
    }), CancellationToken.None);
