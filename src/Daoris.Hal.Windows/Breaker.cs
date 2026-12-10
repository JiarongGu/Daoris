using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daoris.Hal.Windows;

/// <summary>The stop signal's helper. Attaching to a console is process-wide, so Daoris never does it itself: the host
/// composing the platform starts itself again with <see cref="Verb"/>, a query-only handle to the tree's job it inherits,
/// and the tree's process ids, root first, and routes those arguments here (<see cref="Asked"/>, <see cref="Run"/>), as
/// Chromium starts its helpers. The helper attaches to the console of the first of them that has one, and sends
/// Ctrl+Break to every process on it (group 0: the tree's own hidden console holds the tree, and no process group of its
/// own is needed) only when the system says every one of them is in the tree's job, itself aside; a console shared with
/// any other process as it looks is never signalled (one that joins between its look and its signal is: a known limit). It survives its own event. Its code: 0 sent; 1 no process of the tree has a
/// console; 2 the system refused; 3 not asked rightly; 4 every console found holds a process outside the tree.</summary>
public static class Breaker
{
    public const string Verb = "daoris-hal-break";
    const int Sent = 0, NoConsole = 1, Refused = 2, Misused = 3, NotConfined = 4;
    const uint CtrlBreak = 1, QueryLimited = 0x1000;
    static readonly HandlerRoutine Survive = _ => true;   // kept alive: the system calls it on a thread of its own

    /// <summary>Whether the host's entry was started as the helper: what it reads begins with the verb, the helper's own
    /// arguments only starting the host (a `dotnet` host's assembly).</summary>
    public static bool Asked(IReadOnlyList<string> args) => args is [Verb, ..];

    public static int Run(IReadOnlyList<string> args)
    {
        if (!Asked(args) || args.Count < 3 || !long.TryParse(args[1], out var job)) return Misused;
        var ids = new List<uint>();
        foreach (var id in args.Skip(2))
            if (uint.TryParse(id, out var pid)) ids.Add(pid);
            else return Misused;
        FreeConsole();
        var found = false;
        foreach (var pid in ids)
        {
            if (!AttachConsole(pid)) continue;
            found = true;
            if (OnlyTheTree(new IntPtr(job)) && SetConsoleCtrlHandler(Survive, true)) return GenerateConsoleCtrlEvent(CtrlBreak, 0) ? Sent : Refused;
            FreeConsole();   // a console shared with another process, or one it could not survive: left untouched
        }
        return found ? NotConfined : NoConsole;
    }

    /// <summary>Whether the system says every process on the console now attached is in the tree's job, this helper aside:
    /// a process started after the helper was asked is the tree's, and a reused id is not.</summary>
    static bool OnlyTheTree(IntPtr job)
    {
        var on = new uint[1024];
        var count = GetConsoleProcessList(on, (uint)on.Length);
        if (count == 0 || count > on.Length) return false;
        var self = (uint)Environment.ProcessId;
        foreach (var pid in on.Take((int)count))
        {
            if (pid == self) continue;
            using var process = OpenProcess(QueryLimited, false, pid);
            if (process.IsInvalid || !IsProcessInJob(process, job, out var inJob) || !inJob) return false;
        }
        return true;
    }

    delegate bool HandlerRoutine(uint kind);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FreeConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AttachConsole(uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint GetConsoleProcessList([Out] uint[] list, uint count);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool IsProcessInJob(SafeProcessHandle process, IntPtr job, out bool result);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetConsoleCtrlHandler(HandlerRoutine handler, bool add);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GenerateConsoleCtrlEvent(uint kind, uint group);
}
