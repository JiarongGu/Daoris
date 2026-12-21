namespace Daoris.Work;

public sealed record Steer(string Action, bool Single, int Count);
public sealed record Blocker(string Key, string? Target = null, string? Text = null);

public sealed partial class Board
{
    public static readonly IReadOnlyList<string> Steering = ["pause", "resume", "stop", "redirect"];

    readonly Dictionary<string, string[]> targets = [];
    ILookup<string, string>? dependents;

    // A new wait closes a cycle exactly when its target already depends on this
    // task. Walk back through named waits, ordered siblings and unfinished children.
    public IReadOnlyList<string> Targets(BoardItem task)
    {
        if (!task.Editable) return [];
        if (targets.TryGetValue(task.Id, out var known)) return known;
        dependents ??= All.Where(t => !t.Settled).SelectMany(t =>
            t.WaitingFor.Concat(t.Children.Where(id => !this[id].Settled)), (t, id) => (Dependency: id, Waiter: t.Id))
            .ToLookup(edge => edge.Dependency, edge => edge.Waiter);
        var excluded = new HashSet<string>();
        var next = new Stack<string>();
        next.Push(task.Id);
        while (next.TryPop(out var id))
            if (excluded.Add(id))
                foreach (var waiter in dependents[id]) next.Push(waiter);
        return targets[task.Id] = [.. All.Where(t => t.Repository == task.Repository && !excluded.Contains(t.Id)).Select(t => t.Id)];
    }

    // A subtree is the task's line. The parts it handed out answer to it: a change or stop of its request reaches them through
    // Work, and one can be steered on its own.
    internal IEnumerable<BoardItem> SteeringTargets(BoardItem task) => Line(task);

    internal bool Leads(string? session, BoardItem task) =>
        session is not null && Lineage(task).Skip(1).Any(ancestor => ancestor.Holder == session);

    public IEnumerable<Steer> Choices(BoardItem task)
    {
        foreach (var action in Steering)
        {
            var count = SteeringTargets(task).Count(t => t.Accepts(action));
            if (count > 0) yield return new(action, task.Accepts(action), count);
        }
    }

    public IEnumerable<string> Actions(BoardItem task)
    {
        yield return "note";
        // A retrospective reads a project's record and proposes to its repository; plain work has neither.
        if (task.Settled && !task.Plain) yield return "retrospective";
        if (task.CanLand) yield return "land";
        if (task.CanAbandon) yield return "abandon";
        if (task.Claimable) yield return "claim";
        if (task.Editable && !task.Plain)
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
        if (task.Status == "person") yield return new("tasks.wait.person", Text: task.Notes.FirstOrDefault(n => n.Author == "service:delivery")?.Text);
        if (task.Status == "staffing" && task.RetryReason is { } reason) yield return new("tasks.wait.retry", Text: reason);
        if (task.Claimable && failure is not null) yield return new("tasks.wait.failed", $"session/{task.LastSession}", failure);
    }
}
