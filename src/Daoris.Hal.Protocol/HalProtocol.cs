using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Hal.Protocol;

/// <summary>Hal's kinds (`38-hal-service.md`): each act a request of one of them, a broadcast Hal's group reads, whose subject is the name it acts on, answered
/// as Hal acknowledges its take, `hal.done@1` or `hal.fault@1` (its `fault` the platform's kind). A file act's subject and attribute `path` are its path (a move
/// adds `target`, a tree delete `recursive` and a write lease `write` as the text `true`); a group's or a program's act names its group or tree; and its events
/// (`proc.ended@1`, `group.reached@1`, `lease.ended@1`, `watch.ended@1`) are Hal's own messages, about the consumer the act's `tell` names, or its
/// asker.</summary>
public static class HalProtocol
{
    /// <summary>The subject of an act in the machine's place.</summary>
    public const string Machine = "hal";
    public const string Load = "proc.load@1";
    public const string Stat = "file.stat@1", Write = "file.write@1", Folder = "file.folder@1", Move = "file.move@1", Delete = "file.delete@1";
    public const string OpenGroup = "group.open@1", CapGroup = "group.cap@1", StopGroup = "group.stop@1", KillGroup = "group.kill@1", EndGroup = "group.end@1",
        Start = "proc.start@1", StopTree = "proc.stop@1", KillTree = "proc.kill@1", Environment = "proc.environment@1";
    public const string OpenLease = "lease.open@1", OpenWatch = "watch.open@1";
    public const string Done = "hal.done@1", Fault = "hal.fault@1", ProcEnded = "proc.ended@1", GroupReached = "group.reached@1",
        LeaseEnded = "lease.ended@1", WatchEnded = "watch.ended@1";

    /// <summary>The attributes' names, each as it is written, apart from the kinds so a rule cannot take one for the other.</summary>
    public static class AttrNames
    {
        public const string Path = "path", Target = "target", Recursive = "recursive", Fault = "fault", Write = "write", Most = "most", Lease = "lease",
            Watch = "watch", Identity = "identity";
        public const string In = "in", Tell = "tell", Group = "group", Tree = "tree", Program = "program", Args = "args", Cwd = "cwd", Env = "env",
            MemoryNotice = "memory_notice", Processors = "processors", Processes = "processes", End = "end", Code = "code", For = "for", Cap = "cap";
    }

    public static readonly FrozenSet<string> FileActs = new[] { Stat, Write, Folder, Move, Delete }.ToFrozenSet(StringComparer.Ordinal);
    public static readonly FrozenSet<string> ProgramActs =
        new[] { OpenGroup, CapGroup, StopGroup, KillGroup, EndGroup, Start, StopTree, KillTree, Environment, Load }.ToFrozenSet(StringComparer.Ordinal);
    public static readonly FrozenSet<string> LeaseAndWatchActs = new[] { OpenLease, OpenWatch }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A done's body, as the service writes it and the client reads it.</summary>
    public static string ToBody<T>(T value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);

    public static T? FromBody<T>(string body) => JsonSerializer.Deserialize<T>(body, JsonSerializerOptions.Web);
}

/// <summary>The platform's kinds as the Hal service answered them, the files' and then a start's, then what the kernel said first: the gate or its ask
/// refused the act, or no group reads it; nobody took it by its deadline; it ended (withdrawn, or, a request about one consumer, that consumer ended before
/// taking it); it was interrupted (Hal's handle detached, its take's lease lapsed or Hal ended holding it, the kernel stopped, or the caller's handle
/// detached), which ends the call and not always its act: an act not yet taken when Daoris stopped ends with its maker, whom the next open ends, and never
/// runs.</summary>
public enum Fault
{
    NotFound, Taken, Denied, Busy, NoSpace, BadName, Other, NotRunnable, NoWorkingFolder, Unrepresentable, GroupEnded, AtCap, System,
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
}

/// <summary>A call whose done carries a value: a stat's entry (none where nothing is), a group opened, the caps a group holds, a program started, or the
/// platform's required environment.</summary>
public sealed record CallResult<T>(Fault? Fault, string Reason = "", T? Value = null) : CallResult(Fault, Reason) where T : class
{
    public T Required() => OrThrow() ?? throw new InvalidOperationException("missing Hal reply");
    public T? OrThrow() => Fault is { } fault ? throw new HalFault(fault, $"{fault}: {Reason}") : Value;
}

/// <summary>A stat's entry, as the body of its `hal.done@1` carries it; a folder's length is 0.</summary>
public sealed record FileEntry(bool Folder, long Length, DateTimeOffset Modified,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Resolved = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Link = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Identity = null);

/// <summary>A group's caps as Hal's acts give them and its answers carry them, each none where none is held.</summary>
public sealed record GroupCaps(long? MemoryNotice = null, double? Processors = null, int? Processes = null);

/// <summary>A group opened: its name and the caps it holds.</summary>
public sealed record GroupOpened(string Group, GroupCaps Caps);

// Both halves travel beside the call. The kernel can drop either attachment without closing a resource.
public sealed record LoadGroups(ImmutableArray<string> Names) : IDisposable
{
    public void Dispose() { }
}

public sealed record MachineReading(long MemoryTotal, long MemoryAvailable, TimeSpan ProcessorBusy, TimeSpan ProcessorTime,
    int Processors, IReadOnlyDictionary<string, GroupUsage> Groups, TimeSpan SampledAt) : IDisposable
{
    public IReadOnlyList<ProgramReading> Programs { get; init; } = [];
    public void Dispose() { }
}

public sealed record ProgramReading(string Tree, int Pid, string Program, DateTimeOffset Started,
    string? End = null, int? Code = null, DateTimeOffset? Ended = null);

public sealed record GroupUsage(long Memory, long MemoryPeak, TimeSpan Processor, int Processes);

/// <summary>A program started: its tree's name and its process id, and its streams, which came beside the reply.</summary>
public sealed record ProgramStarted(string Tree, int Pid)
{
    [JsonIgnore]
    public ProgramStreams? Streams { get; init; }
}
