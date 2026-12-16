using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Copies;
using Daoris.Kernel;
using static Daoris.Work.WorkService;

namespace Daoris.Work;

public sealed record Note(string Author, string Text);

public sealed record BoardItem(string Repository, string Folder, string Branch, string Title, string Brief, string Role,
    string? Workspace = null)
{
    public string Id { get; internal init; } = "";
    public string Status { get; internal init; } = "ready";
    public string? Holder { get; internal init; }
    public ImmutableList<Note> Notes { get; internal init; } = [];
    internal CopyLease? Copy { get; init; }
    internal string? ReturnTo { get; init; }
    [JsonIgnore] public long Version { get; internal init; }
}

/// <summary>Work and the window fold the same small changes. The bus orders simultaneous edits.</summary>
public sealed class Board
{
    readonly Dictionary<string, BoardItem> items = [];
    public IEnumerable<BoardItem> Latest => items.Values.OrderByDescending(item => item.Version);
    internal BoardItem? Find(string id) => items.GetValueOrDefault(id);

    internal BoardItem After(Message change)
    {
        T Read<T>() => JsonSerializer.Deserialize<T>(change.Body, JsonSerializerOptions.Web)!;
        var id = change.Subject;
        if (change.Kind == Opened) return Read<BoardItem>() with { Id = id };
        var task = items[id];
        return change.Kind switch
        {
            Staffing => task with { Status = "staffing" },
            Copied => task with { Copy = Read<CopyLease>() },
            Claimed => task with { Holder = change.Body, Status = "working" },
            Noted => task with { Notes = task.Notes.Insert(0, Read<Note>()) },
            Changed => task with { Status = change.Body },
            Released => task with { Holder = null, Status = "ready" },
            Returning => task with { Holder = null, Status = "returning", ReturnTo = change.Body },
            Returned => task with { Copy = null, Status = task.ReturnTo!, ReturnTo = null },
            _ => throw new ArgumentException(change.Kind),
        };
    }

    public BoardItem Fold(Message change, long version) => items[change.Subject] = After(change) with { Version = version };
}
