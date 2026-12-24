using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

// A room is a named line of work inside a workspace, told by the two names together. Nothing registers one: work opened or handed out in it makes it, and
// what it holds is what that work brought back. Its folders stay each task's own and are cleared as any other's.
public sealed partial class Board
{
    /// <summary>The rooms work has been in, of one workspace, the latest first.</summary>
    internal IEnumerable<string> Rooms(string? workspace) => workspace is null ? []
        : items.Values.Where(t => t.Room is not null && t.Workspace == workspace).OrderByDescending(t => t.Version).Select(t => t.Room!).Distinct();

    /// <summary>The other requests worked on in the task's room, the latest first. A part that stayed in its lead's room is told with its lead, and what
    /// the task has as an answer already is not told again.</summary>
    internal IEnumerable<BoardItem> Beside(BoardItem task)
    {
        if (task.Room is null) return [];
        bool Here(BoardItem other) => other.Room == task.Room && other.Workspace == task.Workspace;
        HashSet<string?> known = [.. Lineage(task).Select(t => t.Id), .. task.Needs, .. task.Notes.Select(n => n.Task)];
        return items.Values.Where(t => Here(t) && !known.Contains(t.Id) && !Lineage(t).Skip(1).Any(Here)).OrderByDescending(t => t.Version);
    }
}

public sealed partial record Grounds
{
    // What the room holds for whoever writes in it next: its results, the latest first and whole while they fit, then the rest by name with what is
    // under way. A reader judges by the request, so none of it is a reader's. The other rooms are named for whoever hands work on, who would
    // otherwise open another beside the one that is meant.
    static IEnumerable<Statement> Room(BoardItem task, Board board)
    {
        var whole = new List<(BoardItem Task, Draft Result, string Text)>();
        var rest = new List<string>();
        var left = NotesBound;
        foreach (var other in board.Beside(task))
        {
            var result = other is { Settled: true, Status: "done" } ? other.Draft : other.LastApproved;
            var text = result is { Empty: false } ? Cut(result.Text) + Handed(result.Files) : null;
            if (text is not null && (whole.Count == 0 || text.Length <= left && whole.Count < RoomLines))
            {
                left -= text.Length;
                whole.Add((other, result!, text));
            }
            else if (text is not null || !other.Settled) rest.Add($"- Task {other.Id} ({other.Title}): {other.DisplayState}.");
        }
        if (whole.Count + rest.Count > 0)
            yield return new($"\n\n[You work in room {task.Room}{(task.Workspace is { } of ? $" of {of}" : "")}]\nThis is what the room already holds, the latest first. "
                + "Go on from it as far as the request does. The request decides wherever the two differ.");
        foreach (var (made, result, text) in whole)
            yield return Under($"Result of task {made.Id} in this room: {made.Title}{(made.Settled ? "" : $", being changed now ({made.DisplayState})")}", text,
                new("room", SessionPrefix + result.Writer, made.Id), result.Files);
        if (rest.Count > 0) yield return new("\n\n[Also in this room]\n" + Listed(rest));
        var others = board.Rooms(task.Workspace).Where(r => r != task.Room).Select(r => $"- {r}").ToList();
        if (others.Count > 0) yield return new($"\n\n[{(task.Room is null ? "Rooms" : "Other rooms")} of {task.Workspace}, by the names to hand work on with]\n" + Listed(others));
    }

    static string Listed(List<string> lines) => string.Join("\n", lines.Take(RoomLines)) + (lines.Count > RoomLines ? $"\n(and {lines.Count - RoomLines} more)" : "");

    const int RoomLines = 24;
}
