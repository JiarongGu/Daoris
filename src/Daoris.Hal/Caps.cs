namespace Daoris.Hal;

/// <summary>What a group's programs may use, its groups' with its own, each absent unless a layer above gives it (the
/// platform has no caps of its own): memory at which the group is told it passed (a notice: nothing in it is held back),
/// memory past which an allocation in it is refused (a ceiling: a program refused memory may not run on well, so it is
/// given only where asked for), the processors' worth it may run on at most (1.5: one processor and a half), and its
/// processes alive at most, a start past them refused. A group inside another is held to the tighter of its own and each
/// around it.</summary>
public sealed record Caps(long? MemoryNotice = null, long? MemoryCeiling = null, double? Processors = null, int? Processes = null)
{
    /// <summary>The first cap at or below zero, or none: a cap of nothing is none a system can hold.</summary>
    public string? Invalid() =>
        MemoryNotice <= 0 ? "a memory notice is above zero"
        : MemoryCeiling <= 0 ? "a memory ceiling is above zero"
        : Processors is { } share && !(share > 0) ? "a processor share is above zero"
        : Processes <= 0 ? "a process cap is above zero"
        : null;
}

public enum CapKind { MemoryNotice, MemoryCeiling, Processes }

/// <summary>A cap a group reached, and when, on the platform's clock.</summary>
public sealed record CapReached(CapKind Kind, TimeSpan At)
{
    /// <summary>Tells each handler on the thread pool, apart from the one that reached the cap and from each other: a handler
    /// that throws keeps no other from being told, and ends nothing. Every implementation tells so.</summary>
    public static void Tell(Action<CapReached>? handlers, CapReached reached)
    {
        if (handlers is null) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action<CapReached>>())
            Task.Run(() => handler(reached)).ContinueWith(told => _ = told.Exception, TaskContinuationOptions.OnlyOnFaulted);   // the handler's own fault, kept to it
    }

    /// <summary>The caps to tell once reached, as a group's caps change from <paramref name="was"/> to <paramref name="now"/>:
    /// a cap set to a value it did not have is armed, one taken away is not, one as it was is left as it is. Every
    /// implementation arms so.</summary>
    public static void Arm(ISet<CapKind> armed, Caps was, Caps now)
    {
        Arm(armed, CapKind.MemoryNotice, was.MemoryNotice, now.MemoryNotice);
        Arm(armed, CapKind.MemoryCeiling, was.MemoryCeiling, now.MemoryCeiling);
        Arm(armed, CapKind.Processes, was.Processes, now.Processes);
    }

    static void Arm(ISet<CapKind> armed, CapKind kind, long? was, long? now)
    {
        if (now is null) armed.Remove(kind);
        else if (now != was) armed.Add(kind);
    }
}
