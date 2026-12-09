using System.Runtime.InteropServices;

namespace Daoris.Hal.Windows;

/// <summary>The stop signal's helper. Attaching to a console is process-wide, so Daoris never does it itself: the host
/// composing the platform starts itself again with <see cref="Verb"/> and the tree's process ids, root first, and routes
/// those arguments here (<see cref="Asked"/>, <see cref="Run"/>), as Chromium starts its helpers. The helper attaches to
/// the console of the first of them that has one, and sends Ctrl+Break to every process on it (group 0: the tree's own
/// hidden console holds the tree, and no process group of its own is needed) only when every one of them is the tree's,
/// itself aside; a console shared with any other process is never signalled. It survives its own event. Its code: 0
/// sent; 1 no process of the tree has a console; 2 the system refused; 3 not asked rightly; 4 every console found holds
/// a process outside the tree.</summary>
public static class Breaker
{
    public const string Verb = "daoris-hal-break";
    const int Sent = 0, NoConsole = 1, Refused = 2, Misused = 3, NotConfined = 4;
    const uint CtrlBreak = 1;
    static readonly HandlerRoutine Survive = _ => true;   // kept alive: the system calls it on a thread of its own

    public static bool Asked(IReadOnlyList<string> args) => args is [Verb, ..];

    public static int Run(IReadOnlyList<string> args)
    {
        var ids = new List<uint>();
        foreach (var id in args.Skip(1))
            if (uint.TryParse(id, out var pid)) ids.Add(pid);
            else return Misused;
        if (!Asked(args) || ids.Count == 0) return Misused;
        FreeConsole();
        var found = false;
        foreach (var pid in ids)
        {
            if (!AttachConsole(pid)) continue;
            found = true;
            if (OnlyThese(ids) && SetConsoleCtrlHandler(Survive, true)) return GenerateConsoleCtrlEvent(CtrlBreak, 0) ? Sent : Refused;
            FreeConsole();   // a console shared with another process, or one it could not survive: left untouched
        }
        return found ? NotConfined : NoConsole;
    }

    /// <summary>Whether every process on the console now attached is one of the tree's, or this helper.</summary>
    static bool OnlyThese(List<uint> tree)
    {
        var on = new uint[Math.Max(64, tree.Count + 8)];
        var count = GetConsoleProcessList(on, (uint)on.Length);
        if (count == 0 || count > on.Length) return false;   // unread, or more than the tree and the helper could be
        var self = (uint)Environment.ProcessId;
        return on.Take((int)count).All(pid => pid == self || tree.Contains(pid));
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
