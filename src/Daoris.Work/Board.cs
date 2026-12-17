using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Records;
using static Daoris.Work.WorkService;

namespace Daoris.Work;

public sealed record Note(string Author, string Text, string? Action = null);

public sealed record BoardItem(string Repository, string Folder, string Branch, string Title, string Brief, string Role,
    string? Workspace = null, string? Parent = null, string? After = null, RecordQuery? Retrospective = null)
{
    public string Id { get; internal init; } = "";
    public string Status { get; internal init; } = "ready";
    public string? Holder { get; internal init; }
    public IReadOnlyList<string> Affected { get; init; } = [Repository];
    public string Coverage { get; init; } = "not analysed";
    public ImmutableList<string> Children { get; internal init; } = [];
    public ImmutableList<string> WaitingFor { get; internal init; } = [];
    public ImmutableList<Note> Notes { get; internal init; } = [];
    public string? Delivery { get; internal init; }
    public string? Commit { get; internal init; }
    public ImmutableList<Requirement> Requirements { get; internal init; } = [];
    public ImmutableList<LandingProof> Landings { get; internal init; } = [];
    internal bool Settled => Holder is null && Status is "done" or "abandoned";
    internal bool Stopping { get; init; }
    internal long Claim { get; init; }
    internal string? ReturnTo { get; init; }
    [JsonIgnore] public long Version { get; internal init; }
}

/// <summary>Work and the window fold the same small changes. The bus orders simultaneous edits.</summary>
public sealed class Board
{
    public static IReadOnlySet<string> Watched { get; } = new HashSet<string>(Transitions)
        { DeliveryService.Pinned, DeliveryService.Checked, DeliveryService.Landing, DeliveryService.Finished };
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
        if (change.Kind is DeliveryService.Pinned or DeliveryService.Checked or DeliveryService.Landing or DeliveryService.Finished)
        {
            if (change.Re != task.Claim || task.Status != "checking") return task;
            if (change.Kind == DeliveryService.Landing)
            {
                var history = task.Landings;
                var proof = Read<LandingProof>();
                return task with { Landings = !history.IsEmpty && history[0].State is "waiting" or "running"
                    ? history.SetItem(0, proof) : history.Insert(0, proof) };
            }
            if (change.Kind == DeliveryService.Pinned)
            {
                var candidate = Read<Candidate>();
                return task with { Commit = candidate.Commit, Requirements = [.. candidate.Checks.Select(check =>
                    new Requirement(candidate.Commit, candidate.Tree, check, "pending"))] };
            }
            if (change.Kind == DeliveryService.Checked)
            {
                var result = Read<Requirement>();
                var index = task.Requirements.FindIndex(r => r.Check == result.Check && r.Tree == result.Tree && r.Commit == result.Commit);
                return index < 0 ? task : task with { Requirements = task.Requirements.SetItem(index, result) };
            }
            if (task.Stopping && change.Body != "landed") return Stopped(task);
            return task with { Delivery = change.Body,
                Notes = change.Text is null ? task.Notes : task.Notes.Insert(0, new("service:delivery", change.Text)) };
        }
        if (change.Kind == Noted)
        {
            var note = Read<Note>();
            return task with
            {
                Notes = task.Notes.Insert(0, note),
                Stopping = task.Stopping || note.Action == "stop",
            };
        }
        return change.Kind switch
        {
            Staffing => task with { Status = "staffing", Stopping = false, Claim = change.Re!.Value },
            Claimed => task with { Holder = change.Body, Status = "working" },
            Waiting => task with { Status = "waiting", WaitingFor = Read<ImmutableList<string>>() },
            Woken => task with { Status = task.Holder is null ? "ready" : "working", WaitingFor = [] },
            Changed => task with { Status = change.Body, WaitingFor = [] },
            Checking => task with { Holder = null, Status = "checking", Delivery = null,
                Affected = ((Value.Texts)change.Attrs["affected"]!).V,
                Coverage = ((Value.Text)change.Attrs["coverage"]!).V,
                Commit = null, Requirements = [] },
            // An accepted submission still owns the copy until Finished. Only an unsent
            // submission can be dropped here. A racing acceptance is settled by its reply.
            DeliveryService.Cancelled => change.Text == "unsent" ? Stopped(task) with { Status = "ready" } : task,
            Released when task.Stopping && task.Status == "checking" => Stopped(task) with { Status = "ready" },
            Released => task with { Holder = null, Status = task.WaitingFor.IsEmpty ? "ready" : "waiting" },
            Returning => task with { Holder = null, Status = "returning", ReturnTo = change.Body, WaitingFor = [] },
            Returned => task with { Status = task.ReturnTo!, ReturnTo = null },
            _ => throw new ArgumentException(change.Kind),
        };
    }

    static BoardItem Stopped(BoardItem task) => task with
    {
        Delivery = "stopped",
        Landings = !task.Landings.IsEmpty && task.Landings[0].State is "waiting" or "running"
            ? task.Landings.SetItem(0, task.Landings[0] with { State = "stopped" }) : task.Landings,
        Requirements = [.. task.Requirements.Select(r => r.State is "running" or "pending"
            ? r with { State = "notRun", Reason = "Stopped by the person.", Interrupted = true } : r)],
    };

    public BoardItem Fold(Message change, long version)
    {
        var next = After(change);
        if (ReferenceEquals(next, Find(change.Subject))) return next;
        var task = items[change.Subject] = next with { Version = version };
        // A record question can select just the child.
        if (task.Parent is not { } id || !items.ContainsKey(id)) return task;
        if (change.Kind == Opened)
            items[id] = items[id] with { Children = items[id].Children.Add(task.Id) };
        while (items[id].Parent is { } parent) id = parent;
        items[id] = items[id] with { Version = version };
        return task;
    }
}
