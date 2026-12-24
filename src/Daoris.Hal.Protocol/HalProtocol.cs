using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Hal.Protocol;

/// <summary>Hal's kinds (`38-hal-service.md`): each act a request of one of them, a broadcast Hal's group reads, whose subject is the name it acts on, answered
/// as Hal acknowledges its take, `hal.done@1` or `hal.fault@1` (its `fault` the platform's kind). A file act's subject and attribute `path` are its path (a move
/// and a link add `target`, a tree delete `recursive` and a write lease `write` as the text `true`); a group's act or a start names its group; and its events
/// (`proc.ended@1`, `lease.ended@1`, `watch.ended@1`) are Hal's own messages, about the act's asker, or the consumer a start's `tell` names.</summary>
public static class HalProtocol
{
    /// <summary>The subject of an act in the machine's place.</summary>
    public const string Machine = "hal";
    public const string Load = "proc.load@1";
    public const string Stat = "file.stat@1", Folder = "file.folder@1", Link = "file.link@1", Move = "file.move@1", Delete = "file.delete@1";
    public const string OpenGroup = "group.open@1", EndGroup = "group.end@1", Start = "proc.start@1", Environment = "proc.environment@1",
        Sites = "proc.sites@1";
    public const string OpenLease = "lease.open@1", OpenRepository = "lease.repository@1", OpenWatch = "watch.open@1";
    public const string Done = "hal.done@1", Fault = "hal.fault@1", ProcEnded = "proc.ended@1", LeaseEnded = "lease.ended@1", WatchEnded = "watch.ended@1";

    /// <summary>The attributes' names, each as it is written, apart from the kinds so a rule cannot take one for the other.</summary>
    public static class AttrNames
    {
        public const string Path = "path", Target = "target", Recursive = "recursive", Fault = "fault", Write = "write", Most = "most", Lease = "lease",
            Watch = "watch", Identity = "identity";
        public const string Tell = "tell", Tag = "tag", Group = "group", Tree = "tree", Program = "program", Args = "args", Cwd = "cwd", Env = "env",
            AfterInput = "after_input", AfterAsk = "after_ask", End = "end", Code = "code", For = "for", Site = "site", Again = "again";
    }

    public static readonly FrozenSet<string> FileActs = new[] { Stat, Folder, Link, Move, Delete }.ToFrozenSet(StringComparer.Ordinal);
    public static readonly FrozenSet<string> ProgramActs = new[] { OpenGroup, EndGroup, Start, Environment, Sites, Load }.ToFrozenSet(StringComparer.Ordinal);
    public static readonly FrozenSet<string> LeaseAndWatchActs = new[] { OpenLease, OpenRepository, OpenWatch }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A done's body, as the service writes it and the client reads it.</summary>
    public static string ToBody<T>(T value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);

    public static T? FromBody<T>(string body) => JsonSerializer.Deserialize<T>(body, JsonSerializerOptions.Web);
}

// It travels beside the call, as the reading does beside the answer. The kernel can drop either without closing a resource.
public sealed record LoadGroups(ImmutableArray<string> Names) : IDisposable
{
    public void Dispose() { }
}
