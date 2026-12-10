using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Daoris.Hal;
using Daoris.Testing;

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
    TakeStopSignal: handler => Console.CancelKeyPress += (_, e) =>
    {
        if (e.SpecialKey != ConsoleSpecialKey.ControlBreak) return;
        e.Cancel = true;
        handler();
    },
    Commit: bytes =>
    {
        try { held.Add(Marshal.AllocHGlobal((nint)bytes)); }
        catch (OutOfMemoryException) { return false; }   // a memory ceiling refused it
        return true;
    },
    Busy: span =>
    {
        var until = Process.GetCurrentProcess().TotalProcessorTime + span;
        while (Process.GetCurrentProcess().TotalProcessorTime < until) { }
    },
    Spawn: async script =>
    {
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [script]) { UseShellExecute = false })!;
        await child.WaitForExitAsync();
    }), CancellationToken.None);
