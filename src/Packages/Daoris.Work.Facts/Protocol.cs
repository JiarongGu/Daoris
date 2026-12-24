using Daoris.Delivery;
using Daoris.Runtime.Protocol;

namespace Daoris.Work;

/// <summary>What the record calls the steps of shared work. Each fact's subject is the task it is about. The inner layers' wiring tests link this file
/// on its own.</summary>
public static class WorkProtocol
{
    public const string Opened = "task.opened@1", Staffing = "task.staffing@1", Copied = "task.copied@1",
        Claimed = "task.claimed@1", Noted = "task.noted@1", Changed = "task.status@1",
        Waiting = "task.waiting@1", Checking = "task.checking@1",
        Offered = "task.offered@1", Cleared = "task.cleared@1", Retrying = "task.retrying@1",
        Released = "task.released@1", Returning = "task.returning@1", Returned = "task.returned@1";
    /// <summary>A part's new repository as Copies made it, its folder the body; then as Configuration registered it, its folder the body and its main
    /// line the text.</summary>
    public const string Made = "task.made@1", Enrolled = "task.registered@1";
    /// <summary>A plain reading that is tried again, for the reason in its body.</summary>
    public const string ReadRetry = "task.readRetry@1";

    /// <summary>Everything Work and the reader of plain work put on the record about a task, a lesson learned from it included.</summary>
    public static IReadOnlyList<string> Facts { get; } = [Opened, Staffing, Claimed, Noted, Changed, Released, Returning, Returned, Waiting, Checking,
        DeliveryProtocol.Cancelled, Enrolled, Copied, Offered, Cleared, Retrying, Made, DeliveryProtocol.ReadBack, ReadRetry, RuntimeProtocol.Learned];

    /// <summary>The doors Work answers.</summary>
    public static IReadOnlyList<string> Doors { get; } = ["open", "requirements", "board", "claim", "status", "note", "split", "wait", "pause", "resume",
        "stop", "redirect", "retrospective", "land", Accepting, "learn", Reassigned];

    internal const string Name = "work";
    /// <summary>The author of what Work itself writes on a task, as the kernel would stamp it.</summary>
    public const string Author = RuntimeProtocol.ServicePrefix + Name;

    /// <summary>The action of a note that tells what a returned task brought whoever waited for it: an answer, or the reason there is none.</summary>
    public const string Replied = "reply", Unanswered = "unanswered";
    /// <summary>The person's word that the newest version is the result.</summary>
    public const string Accepting = "accept";
    /// <summary>Somebody else goes on with the task (note 226): the door, the note that says to whom, and why their writer starts.</summary>
    public const string Reassigned = "reassign";
    /// <summary>What a writer said as it stopped to wait for what it is still owed.</summary>
    public const string Yielded = "yield";
    /// <summary>Whom Work told that the task does not move.</summary>
    public const string Telling = "told";
    /// <summary>Why nobody is at the task any more, and why the last start for it failed.</summary>
    public const string Freed = "ready", Unstaffed = "staffing";

    /// <summary>When the call a <see cref="Retrying"/> tells of is tried again: the moment Work set its timer for.</summary>
    internal const string NextTry = "next";

    /// <summary>Marks an offer that only says how things stand.</summary>
    internal const string Notice = "notice";

    /// <summary>The key of the call that a fact owes, by which its answer is found again.</summary>
    internal static string CallKey(long id) => FormattableString.Invariant($"work/{id}");

    /// <summary>The session an author is, or null for the person or a service.</summary>
    public static string? SessionOf(string author) =>
        author.StartsWith(RuntimeProtocol.SessionPrefix, StringComparison.Ordinal) ? author[RuntimeProtocol.SessionPrefix.Length..] : null;
}
