using System.Text.Json;

namespace Daoris.Machine;

/// <summary>The machine's address and its kinds: each act a request to `machine` whose subject and attribute `path` are the path in its one printed form
/// (a move adds `to`), answered `machine.done@1` or `machine.fault@1`.</summary>
public static class MachineKinds
{
    public const string Address = "machine";
    public const string Stat = "file.stat@1", Write = "file.write@1", Folder = "file.folder@1", Move = "file.move@1", Delete = "file.delete@1";
    public const string Done = "machine.done@1", Fault = "machine.fault@1";

    public static readonly IReadOnlySet<string> Acts = new HashSet<string>(StringComparer.Ordinal) { Stat, Write, Folder, Move, Delete };
}

/// <summary>The platform's seven kinds as the port answered them, then what the kernel said first: the gate or an ask's holder refused the act, or there
/// was no address; its deadline passed; it ended (taken back, or its holder ended); the kernel stopped while it was carried out.</summary>
public enum Fault { NotFound, Taken, Denied, Busy, NoSpace, BadName, Other, Refused, TimedOut, Ended, Interrupted }

/// <summary>What a call came to: done, with a stat's entry where there is one, or a fault and why.</summary>
public sealed record Result(Fault? Fault, string Reason = "", FileEntry? Entry = null)
{
    public bool Done => Fault is null;
}

/// <summary>A stat's entry, as the body of its `machine.done@1` carries it; a folder's length is 0.</summary>
public sealed record FileEntry(bool Folder, long Length, DateTimeOffset Modified)
{
    public string ToJson() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);

    public static FileEntry? FromJson(string json) => JsonSerializer.Deserialize<FileEntry>(json, JsonSerializerOptions.Web);
}
