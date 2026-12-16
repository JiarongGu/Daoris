using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Copies;
using Daoris.Kernel;
using static Daoris.Work.WorkService;

namespace Daoris.Work;

public sealed record Note(string Author, string Text, string? Action = null);

public sealed record BoardItem(string Repository, string Folder, string Branch, string Title, string Brief, string Role,
    string? Workspace = null, string? Parent = null, string? After = null)
{
    public string Id { get; internal init; } = "";
    public string Status { get; internal init; } = "ready";
    public string? Holder { get; internal init; }
    public ImmutableList<string> Children { get; internal init; } = [];
    public ImmutableList<string> WaitingFor { get; internal init; } = [];
    public ImmutableList<Note> Notes { get; internal init; } = [];
    internal bool Settled => Holder is null && Status is "done" or "abandoned";
    internal bool StartCancelled { get; init; }
    internal string StartBrief => Brief + string.Concat(Notes.Reverse().Where(n => n.Action == "redirect")
        .Select(n => $"\n\n[{n.Author}]\n{n.Text}"));
    internal CopyLease? Copy { get; init; }
    internal string? ReturnTo { get; init; }
    [JsonIgnore] public long Version { get; internal init; }
}

/// <summary>Work and the window fold the same small changes. The bus orders simultaneous edits.</summary>
public sealed class Board
{
    readonly Dictionary<string, BoardItem> items = [];
    public IEnumerable<BoardItem> Roots => items.Values.Where(t => t.Parent is null).OrderByDescending(t => t.Version);
    public BoardItem this[string id] => items[id];
    internal IEnumerable<BoardItem> All => items.Values;
    internal BoardItem? Find(string id) => items.GetValueOrDefault(id);

    internal IEnumerable<BoardItem> Tree(BoardItem root)
    {
        var next = new Stack<BoardItem>();
        next.Push(root);
        while (next.TryPop(out var task))
        {
            yield return task;
            foreach (var child in task.Children.Reverse()) next.Push(items[child]);
        }
    }

    internal BoardItem After(Message change)
    {
        T Read<T>() => JsonSerializer.Deserialize<T>(change.Body, JsonSerializerOptions.Web)!;
        var id = change.Subject;
        if (change.Kind == Opened)
        {
            var opened = Read<BoardItem>() with { Id = id };
            return opened.After is { } prior ? opened with { Status = "waiting", WaitingFor = [prior] } : opened;
        }
        var task = items[id];
        if (change.Kind == Noted)
        {
            var note = Read<Note>();
            return task with
            {
                Notes = task.Notes.Insert(0, note),
                StartCancelled = task.StartCancelled || task.Status == "staffing" && note.Action == "stop",
            };
        }
        return change.Kind switch
        {
            Staffing => task with { Status = "staffing", StartCancelled = false },
            Copied => task with { Copy = Read<CopyLease>() },
            Claimed => task with { Holder = change.Body, Status = "working" },
            Waiting => task with { Status = "waiting", WaitingFor = Read<ImmutableList<string>>() },
            Woken => task with { Status = task.Holder is null ? "ready" : "working", WaitingFor = [] },
            Changed => task with { Status = change.Body, WaitingFor = [] },
            Released => task with { Holder = null, Status = task.WaitingFor.IsEmpty ? "ready" : "waiting" },
            Returning => task with { Holder = null, Status = "returning", ReturnTo = change.Body, WaitingFor = [] },
            Returned => task with { Copy = null, Status = task.ReturnTo!, ReturnTo = null },
            _ => throw new ArgumentException(change.Kind),
        };
    }

    public BoardItem Fold(Message change, long version)
    {
        var task = items[change.Subject] = After(change) with { Version = version };
        if (task.Parent is not { } id) return task;
        if (change.Kind == Opened)
            items[id] = items[id] with { Children = items[id].Children.Add(task.Id) };
        while (items[id].Parent is { } parent) id = parent;
        items[id] = items[id] with { Version = version };
        return task;
    }
}
