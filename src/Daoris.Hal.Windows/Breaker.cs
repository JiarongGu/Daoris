using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>The stop signal's helper. Attaching to a console is process-wide, so Daoris never does it itself: the host
/// composing the platform starts itself again with <see cref="Verb"/> and the root's process id, and routes those arguments
/// here (<see cref="Asked"/>, <see cref="Run"/>) on its entry's first line, as Chromium starts its helpers. The helper
/// attaches to that process's console and sends Ctrl+Break to every process on it (group 0: the tree's own hidden console
/// holds the tree, and no process group of its own is needed), surviving its own event. Its code: 0 sent; 1 not asked
/// rightly; 2 the system refused.</summary>
public static class Breaker
{
    public const string Verb = "daoris-hal-break";
    const int Sent = 0, Misused = 1, Refused = 2;
    const uint CtrlBreak = 1;
    static readonly HandlerRoutine Survive = _ => true;   // kept alive: the system calls it on a thread of its own

    /// <summary>Whether the host's entry was started as the helper: what it reads begins with the verb, the helper's own
    /// arguments only starting the host (a `dotnet` host's assembly).</summary>
    public static bool Asked(IReadOnlyList<string> args) => args is [Verb, ..];

    public static int Run(IReadOnlyList<string> args)
    {
        if (args is not [Verb, var id] || !uint.TryParse(id, out var pid)) return Misused;
        FreeConsole();
        return AttachConsole(pid) && SetConsoleCtrlHandler(Survive, true) && GenerateConsoleCtrlEvent(CtrlBreak, 0) ? Sent : Refused;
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
