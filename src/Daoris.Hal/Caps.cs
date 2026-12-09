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
public sealed record CapReached(CapKind Kind, TimeSpan At);
