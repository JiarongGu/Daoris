using Daoris.Delivery;

namespace Daoris.Work;

public sealed record Steer(string Action, bool Single, int Count);
public sealed record Blocker(string Key, string? Target = null, string? Text = null);

public sealed partial class Board
{
    public static readonly IReadOnlyList<string> Steering = ["pause", "resume", "stop", "redirect"];

    readonly Dictionary<string, string[]> targets = [];
    ILookup<string, string>? dependents;

    // A task and everyone who goes on only after it, through every wait: what it must not wait for in turn.
    internal HashSet<string> Behind(string task)
    {
        dependents ??= All.SelectMany(t => t.WaitingFor, (t, id) => (Dependency: id, Waiter: t.Id))
            .ToLookup(edge => edge.Dependency, edge => edge.Waiter);
        var behind = new HashSet<string>();
        var next = new Stack<string>();
        next.Push(task);
        while (next.TryPop(out var id))
            if (behind.Add(id))
                foreach (var waiter in dependents[id]) next.Push(waiter);
        return behind;
    }

    /// <summary>The tasks on the same repository's board this one could wait for.</summary>
    public IReadOnlyList<string> Targets(BoardItem task)
    {
        if (!task.Editable || task.Plain) return [];
        if (targets.TryGetValue(task.Id, out var known)) return known;
        var behind = Behind(task.Id);
        return targets[task.Id] = [.. All.Where(t => t.Repository == task.Repository && !behind.Contains(t.Id)).Select(t => t.Id)];
    }

    /// <summary>A task and what is still under way for it, wherever that works.</summary>
    internal IEnumerable<BoardItem> SteeringTargets(BoardItem task) => Walk(task, part => !part.Settled);

    internal bool Leads(string? session, BoardItem task) =>
        session is not null && (Lineage(task).Skip(1).Any(ancestor => ancestor.Holder == session) || ConversationOf(task) == session);

    // Whether a steer would do anything. New words reopen the same request rather than another one: a finished root goes on with them, and a part
    // that came back, with an answer or without, goes on for its lead while that lead can still use it. A conversation always can.
    internal bool Accepts(BoardItem task, string action) => (task.ReturnTo ?? (task.Settled ? task.Status : null)) is { } end
        ? action == "redirect" && (end == "ready" || (task.Part ? task.Parent is not { } lead || this[lead].Open : end == "done" && task.Retrospective is null))
        : action switch
        {
            "pause" => !task.Paused && task.Status != "abandoned",
            "resume" => task is { Paused: true, Settling: false, Holder: null } && task.Status is not ("staffing" or "checking"),
            "stop" or "redirect" => true,
            _ => false,
        };

    public IEnumerable<Steer> Choices(BoardItem task)
    {
        foreach (var action in Steering)
        {
            var count = SteeringTargets(task).Count(t => Accepts(t, action));
            if (count > 0) yield return new(action, Accepts(task, action), count);
        }
    }

    public IEnumerable<string> Actions(BoardItem task)
    {
        yield return "note";
        // A retrospective reads a project's record and proposes to its repository; plain work has neither.
        if (task.Settled && !task.Plain) yield return "retrospective";
        if (task.CanLand) yield return "land";
        if (task.CanAccept) yield return WorkProtocol.Accepting;
        if (task.CanAbandon) yield return "abandon";
        if (task.Claimable) yield return "claim";
        if (task.Editable)
        {
            yield return "split";
            if (Targets(task).Count > 0) yield return "wait";
        }
    }

    public static IEnumerable<Blocker> Waits(IEnumerable<string> ids) =>
        ids.Select(id => new Blocker("tasks.wait.task", $"task/{id}"));

    public static IEnumerable<Blocker> Blockers(BoardItem task, string? failure)
    {
        foreach (var wait in Waits(task.WaitingFor)) yield return wait;
        if (task.Settling) yield return new("tasks.settling");
        if (task.Paused) yield return new("tasks.wait.paused");
        if (task.Status == "person") yield return new("tasks.wait.person", Text: task.Notes.FirstOrDefault(n => n.Author == DeliveryProtocol.Author)?.Text);
        if (task.Failing is { } failing) yield return new("tasks.wait.retry", Text: failing.Reason);
        if (task.Claimable && failure is not null) yield return new("tasks.wait.failed", $"session/{task.LastSession}", failure);
    }
}
