using Daoris.Runtime;

namespace Daoris.Work;

public sealed record Steer(string Action, bool Single, int Count);
public sealed record Blocker(string Kind, string? Target = null, string? Text = null, DateTimeOffset? Next = null);

public sealed partial class Board
{
    public static readonly IReadOnlyList<string> Steering = ["pause", "resume", "stop", "redirect"];

    public IEnumerable<Steer> Choices(BoardItem task)
    {
        foreach (var action in Steering)
        {
            var count = Tree(task).Count(t => t.Accepts(action));
            if (count > 0) yield return new(action, task.Accepts(action), count);
        }
    }

    public static IEnumerable<string> Actions(BoardItem task)
    {
        yield return "note";
        if (task.Claimable) yield return "claim";
        if (task.Editable)
        {
            yield return "split";
            yield return "wait";
        }
    }

    // Session state and permission cards can change between two board transitions.
    // A failed preparation leaves the last session's reason on an unclaimed task.
    public static IEnumerable<Blocker> Blockers(BoardItem task, Session? session, string? failure, IEnumerable<long> asks)
    {
        foreach (var id in task.WaitingFor) yield return new("task", $"task/{id}");
        if (task.Paused) yield return new("paused");
        if (task.Status == "person") yield return new("person", Text: task.Notes.FirstOrDefault(n => n.Author == "service:delivery")?.Text);
        if (task.Status == "staffing" && task.RetryReason is { } reason) yield return new("retry", Text: reason);
        if (session is null) yield break;
        var target = $"session/{session.Id}";
        if (task.Holder is null)
        {
            if (task.Claimable && failure is not null) yield return new("failed", target, failure);
            yield break;
        }
        var asked = false;
        foreach (var ask in asks)
        {
            asked = true;
            yield return new("ask", $"ask/{ask}");
        }
        if (session.LimitWait is { } wait) yield return new("limit", target, wait.Account, wait.Next);
        else if (session.State == SessionState.WaitingOnPerson && !asked) yield return new("person", target, session.Why);
        else if (session.State == SessionState.Queued) yield return new("queued", target);
    }
}
