using System.Text.Json.Serialization;

namespace Daoris.Hal.Protocol;

/// <summary>The platform's kinds as the Hal service answered them, the files' and then a start's, then what the kernel said first: the gate or its ask
/// refused the act, or no group reads it; nobody took it by its deadline; it ended (withdrawn, or, a request about one consumer, that consumer ended before
/// taking it); it was interrupted (Hal's handle detached, its take's lease lapsed or Hal ended holding it, the kernel stopped, or the caller's handle
/// detached), which ends the call and not always its act: an act not yet taken when Daoris stopped ends with its maker, whom the next open ends, and never
/// runs.</summary>
public enum Fault
{
    NotFound, Taken, Denied, Busy, NoSpace, BadName, Other, NotRunnable, NoWorkingFolder, Unrepresentable, GroupEnded, System,
    Refused, TimedOut, Ended, Interrupted,
}

/// <summary>A lease's use refused, with the fault a call would answer.</summary>
public sealed class HalFault(Fault fault, string message) : Exception(message)
{
    public Fault Fault { get; } = fault;
}

/// <summary>How a lease or a watch ended, as its event's `end` says: its holder let it go, its holder ended, or the platform ended it.</summary>
public enum LeaseOrWatchEnd { LetGo, HolderEnded, Failed }

/// <summary>What a call came to: done, or a fault and why.</summary>
public record CallResult(Fault? Fault, string Reason = "")
{
    public bool Done => Fault is null;

    public void Check()
    {
        if (Fault is { } fault) throw new HalFault(fault, $"{fault}: {Reason}");
    }
}

/// <summary>A call whose done carries a value: a stat's entry (none where nothing is), a program started, a lease, or the platform's required
/// environment.</summary>
public sealed record CallResult<T>(Fault? Fault, string Reason = "", T? Value = null) : CallResult(Fault, Reason) where T : class
{
    public T Required() => OrThrow() ?? throw new InvalidOperationException("missing Hal reply");
    public T? OrThrow()
    {
        Check();
        return Value;
    }
}

/// <summary>A stat's entry, as the body of its `hal.done@1` carries it; a folder's length is 0. <paramref name="Changed"/> is when the system last changed a file,
/// whatever a program set <paramref name="Modified"/> to, and <paramref name="Now"/> what the same clock said as this was told, none where another system keeps the
/// file. Only a lease in this process tells the two: the body does not carry them.</summary>
public sealed record FileEntry(bool Folder, long Length, DateTimeOffset Modified,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Resolved = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Link = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Identity = null,
    [property: JsonIgnore] DateTimeOffset? Changed = null,
    [property: JsonIgnore] DateTimeOffset? Now = null);

/// <summary>How long a program is given to end by itself once it is to end, whoever ends it: after its input ends, and then after the system's ask to
/// stop, before it is killed. Only its starter knows which of the two it heeds, so every start says which kind it is.</summary>
public readonly record struct ProgramGrace(TimeSpan AfterInput, TimeSpan AfterAsk)
{
    /// <summary>A program that finishes when no more input can come, as an agent's does: it is asked only if it runs on.</summary>
    public static ProgramGrace AtInputsEnd { get; } = new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));

    /// <summary>A program that works on whatever its input does, as Git or a check does. Asked, it can put away what it holds (Git its lock files).</summary>
    public static ProgramGrace WhenAsked { get; } = new(TimeSpan.Zero, TimeSpan.FromSeconds(10));

    public TimeSpan Whole => AfterInput + AfterAsk;
}

/// <summary>A program started: its tree's name and its process id, and its streams, which came beside the reply.</summary>
public sealed record ProgramStarted(string Tree, int Pid)
{
    [JsonIgnore]
    public ProgramStreams? Streams { get; init; }
    /// <summary>The starter can retain the variables it actually supplied for a driver that configures child programs. They never travel in a reply.</summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, string>? Variables { get; init; }
}
