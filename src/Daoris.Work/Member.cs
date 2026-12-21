using Daoris.Kernel;
using Daoris.Delivery;
using Daoris.Runtime.Protocol;

namespace Daoris.Work;

// Tests of inner layers link only this declaration when composing the desktop charter.
public sealed partial class WorkService
{
    internal const string Opened = "task.opened@1", Staffing = "task.staffing@1", Copied = "task.copied@1",
        Claimed = "task.claimed@1", Noted = "task.noted@1", Changed = "task.status@1",
        Waiting = "task.waiting@1", Woken = "task.woken@1",
        Offered = "task.offered@1", Cleared = "task.cleared@1", Retrying = "task.retrying@1",
        Released = "task.released@1", Returning = "task.returning@1", Returned = "task.returned@1";
    /// <summary>A part's new repository as Copies made it, its folder the body; then as Configuration registered it, its folder the body and its main
    /// line the text.</summary>
    internal const string Made = "task.made@1", Enrolled = "task.registered@1";
    const string Due = "work.due@1";
    internal const string ReadRetry = "task.readRetry@1";
    /// <summary>The room a plain reading took for its reader, apart from the writer's.</summary>
    internal const string ReadRoom = "task.readRoom@1";
    internal const string Checking = "task.checking@1";
    /// <summary>One lesson recorded from a task (<see cref="Runtime.Lesson"/>), its subject the task it came from.</summary>
    public const string Learned = "task.learned@1";

    internal static readonly string[] Transitions = [Opened, Staffing, Claimed, Noted, Changed, Released, Returning,
        Returned, Waiting, Woken, Checking, DeliveryService.Cancelled, Enrolled];
    static readonly string[] DispatchFacts = [Copied, Offered, Cleared, Retrying, Made];

    public static Service Member { get; } = new("work",
        [.. Transitions, .. DispatchFacts, DeliveryService.ReadBack, ReadRetry, ReadRoom, Learned],
        [.. new[] { "open", "requirements", "board", "claim", "status", "note", "split", "wait", "pause", "resume", "stop", "redirect", "retrospective", "land", "learn" }
            .Select(RuntimeProtocol.Act)], [Due]);
}
