using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Kernel;

namespace Daoris.Hal.Protocol;

/// <summary>Hal's address and its kinds (`38-hal-service.md`): each act a request to `hal` whose subject is the name it acts on, answered by a reply,
/// `hal.done@1` or `hal.fault@1` (its `fault` the platform's kind). A file act's subject and attribute `path` are the path in its one printed form (a move
/// adds `target`, a tree delete `recursive` as the text `true`; `msg.to` is the address); a group's or a program's act names its group or tree and the owner
/// of it, and its events (`proc.ended@1`, `group.reached@1`) are Hal's own messages; a seal's or an open's subject and `label` are the value's name.</summary>
public static class HalProtocol
{
    public const string Address = "hal";
    public const string Stat = "file.stat@1", Write = "file.write@1", Folder = "file.folder@1", Move = "file.move@1", Delete = "file.delete@1";
    public const string OpenGroup = "group.open@1", CapGroup = "group.cap@1", StopGroup = "group.stop@1", KillGroup = "group.kill@1", EndGroup = "group.end@1",
        Start = "proc.start@1", StopTree = "proc.stop@1", KillTree = "proc.kill@1", Environment = "proc.environment@1";
    public const string Seal = "seal.seal@1", Open = "seal.open@1";
    public const string Done = "hal.done@1", Fault = "hal.fault@1", ProcEnded = "proc.ended@1", GroupReached = "group.reached@1";
    public const string Path = "path", Target = "target", Recursive = "recursive", FaultKind = "fault";
    public const string In = "in", Owner = "owner", Tell = "tell", Group = "group", Tree = "tree", Program = "program", Args = "args", Cwd = "cwd", Env = "env",
        MemoryNotice = "memory_notice", Processors = "processors", Processes = "processes", End = "end", Code = "code", For = "for", Cap = "cap";
    public const string Label = "label", Sealed = "sealed";

    /// <summary>A start's attribute naming the variable its value sealed under the label goes into.</summary>
    public static string SealedAs(string label) => $"{Sealed}.{label}";

    /// <summary>The observer address whoever opens the service binds to `hal`, to learn which principal ended: the kernel's word to its parent's box.</summary>
    public const string Ends = "hal.ends";
    public static readonly Watch EndsWatch = new(Kinds.Ended, "principal/*", "principal/*");

    public static readonly FrozenSet<string> FileActs = new[] { Stat, Write, Folder, Move, Delete }.ToFrozenSet(StringComparer.Ordinal);
    public static readonly FrozenSet<string> ProgramActs =
        new[] { OpenGroup, CapGroup, StopGroup, KillGroup, EndGroup, Start, StopTree, KillTree, Environment }.ToFrozenSet(StringComparer.Ordinal);
    public static readonly FrozenSet<string> SealActs = new[] { Seal, Open }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A done's body, as the service writes it and the client reads it.</summary>
    public static string ToBody<T>(T value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);

    public static T? FromBody<T>(string body) => JsonSerializer.Deserialize<T>(body, JsonSerializerOptions.Web);
}

/// <summary>The platform's kinds as the Hal service answered them, the files', a start's and then a sealed value's (not here: it may open later; damaged:
/// it never will), then what the kernel said first: the gate or an ask's holder refused the act, or there was no address; its deadline passed; it ended
/// (taken back, or its holder ended); it was interrupted (the kernel stopped, or the caller's seat left).</summary>
public enum Fault
{
    NotFound, Taken, Denied, Busy, NoSpace, BadName, Other, NotRunnable, NoWorkingFolder, Unrepresentable, GroupEnded, AtCap, System, NotHere, Damaged,
    Refused, TimedOut, Ended, Interrupted,
}

/// <summary>What a call came to: done, or a fault and why.</summary>
public record CallResult(Fault? Fault, string Reason = "")
{
    public bool Done => Fault is null;
}

/// <summary>A call whose done carries a value: a stat's entry (none where nothing is), a group opened, the caps a group holds, a program started, the
/// platform's required environment, an envelope or a value opened.</summary>
public sealed record CallResult<T>(Fault? Fault, string Reason = "", T? Value = null) : CallResult(Fault, Reason) where T : class;

/// <summary>A stat's entry, as the body of its `hal.done@1` carries it; a folder's length is 0.</summary>
public sealed record FileEntry(bool Folder, long Length, DateTimeOffset Modified);

/// <summary>A group's caps as Hal's acts give them and its answers carry them, each none where none is held.</summary>
public sealed record GroupCaps(long? MemoryNotice = null, double? Processors = null, int? Processes = null);

/// <summary>A group opened: its name and the caps it holds.</summary>
public sealed record GroupOpened(string Group, GroupCaps Caps);

/// <summary>A program started: its tree's name and its process id, and its streams, which came beside the reply.</summary>
public sealed record ProgramStarted(string Tree, int Pid)
{
    [JsonIgnore]
    public ProgramStreams? Streams { get; init; }
}
