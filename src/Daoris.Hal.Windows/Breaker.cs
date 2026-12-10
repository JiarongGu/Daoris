using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>The ask's helper: the composing host started again with <see cref="Verb"/> (37-platform.md).</summary>
public static class Breaker
{
    public const string Verb = "daoris-hal-break";
    const int Sent = 0, Misused = 1, Refused = 2;
    const uint CtrlBreak = 1;
    static readonly HandlerRoutine Survive = _ => true;   // kept alive: the system calls it on a thread of its own

    /// <summary>Whether the host was started as the helper; its entry asks on its first line.</summary>
    public static bool Asked(IReadOnlyList<string> args) => args is [Verb, ..];

    /// <summary>Ctrl+Break to every process on the root's console, unless the host itself is on it.</summary>
    public static int Run(IReadOnlyList<string> args)
    {
        if (args is not [Verb, var root, var host] || !uint.TryParse(root, out var pid)) return Misused;
        if (!uint.TryParse(host, out var daoris)) return Misused;
        FreeConsole();
        if (!AttachConsole(pid) || OnConsole(daoris)) return Refused;
        return SetConsoleCtrlHandler(Survive, true) && GenerateConsoleCtrlEvent(CtrlBreak, 0) ? Sent : Refused;
    }

    static bool OnConsole(uint pid)
    {
        var on = new uint[1024];
        var count = GetConsoleProcessList(on, (uint)on.Length);
        return count == 0 || count > on.Length || on.AsSpan(0, (int)count).Contains(pid);
    }

    delegate bool HandlerRoutine(uint kind);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FreeConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AttachConsole(uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint GetConsoleProcessList([Out] uint[] list, uint count);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetConsoleCtrlHandler(HandlerRoutine handler, bool add);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GenerateConsoleCtrlEvent(uint kind, uint group);
}
