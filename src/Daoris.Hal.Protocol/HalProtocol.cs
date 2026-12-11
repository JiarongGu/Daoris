using System.Collections.Frozen;
using System.Text.Json;

namespace Daoris.Hal.Protocol;

/// <summary>Hal's address and its kinds: each act a request to `hal` whose subject and attribute `path` are the path in its one printed form (a move
/// adds `target`, a tree delete `tree` as the text `true`; `msg.to` is the address), answered by a reply, `hal.done@1` or `hal.fault@1` (its `fault`
/// the platform's kind).</summary>
public static class HalProtocol
{
    public const string Address = "hal";
    public const string Stat = "file.stat@1", Write = "file.write@1", Folder = "file.folder@1", Move = "file.move@1", Delete = "file.delete@1";
    public const string Done = "hal.done@1", Fault = "hal.fault@1";
    public const string Path = "path", Target = "target", Tree = "tree", FaultKind = "fault";

    public static readonly FrozenSet<string> Acts = new[] { Stat, Write, Folder, Move, Delete }.ToFrozenSet(StringComparer.Ordinal);
}

/// <summary>The platform's seven kinds as the Hal service answered them, then what the kernel said first: the gate or an ask's holder refused the act, or there
/// was no address; its deadline passed; it ended (taken back, or its holder ended); it was interrupted (the kernel stopped, or the caller's seat left).</summary>
public enum Fault { NotFound, Taken, Denied, Busy, NoSpace, BadName, Other, Refused, TimedOut, Ended, Interrupted }

/// <summary>What a call came to: done, with a stat's entry where there is one, or a fault and why.</summary>
public sealed record CallResult(Fault? Fault, string Reason = "", FileEntry? Entry = null)
{
    public bool Done => Fault is null;
}

/// <summary>A stat's entry, as the body of its `hal.done@1` carries it; a folder's length is 0.</summary>
public sealed record FileEntry(bool Folder, long Length, DateTimeOffset Modified)
{
    public string ToJson() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);

    public static FileEntry? FromJson(string json) => JsonSerializer.Deserialize<FileEntry>(json, JsonSerializerOptions.Web);
}
