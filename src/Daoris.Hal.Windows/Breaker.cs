using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>The stop signal's helper, this project's executable: `break &lt;pid&gt;` leaves the console it was given, attaches
/// to the program's, and sends Ctrl+Break to every process on it (group 0: the tree's own hidden console holds the tree,
/// and no process group of its own is needed), itself surviving its own event. Attaching to a console is process-wide,
/// so a short process of its own does it, never Daoris. Its code: 0 sent, 1 the program is gone or has no console, 2 the
/// system refused the event, 3 not asked rightly.</summary>
static class Breaker
{
    const uint CtrlBreak = 1;
    static readonly HandlerRoutine Survive = _ => true;   // kept alive: the system calls it on a thread of its own

    static int Main(string[] args)
    {
        if (args is not ["break", var id] || !uint.TryParse(id, out var pid)) return 3;
        FreeConsole();
        if (!AttachConsole(pid)) return 1;
        SetConsoleCtrlHandler(Survive, true);
        var sent = GenerateConsoleCtrlEvent(CtrlBreak, 0);
        FreeConsole();
        return sent ? 0 : 2;
    }

    delegate bool HandlerRoutine(uint kind);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FreeConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AttachConsole(uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetConsoleCtrlHandler(HandlerRoutine handler, bool add);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GenerateConsoleCtrlEvent(uint kind, uint group);
}
