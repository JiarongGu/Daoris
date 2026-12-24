using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>Lessons as recorded by Work. A session, the window and an independent subscriber can ask the same
/// history which versions go together and what holds now. The caller chooses whose work to include.</summary>
public sealed class Guidance
{
    readonly List<Lesson> all = [];
    readonly record struct Version(Lesson Fact, string First, Lesson? Next = null);
    readonly Dictionary<string, Version> versions = [];

    /// <summary>In the order recorded: additions, replacements and withdrawals alike.</summary>
    public IReadOnlyList<Lesson> All => all;

    public Lesson Fold(Message learned)
    {
        var lesson = JsonSerializer.Deserialize<Lesson>(learned.Body, JsonSerializerOptions.Web)!;
        var first = lesson.Id;
        if (lesson.Replaces is { } old && versions.TryGetValue(old, out var previous))
        {
            first = previous.First;
            versions[old] = previous with { Next = lesson };
        }
        all.Add(lesson);
        versions[lesson.Id] = new(lesson, first);
        return lesson;
    }

    /// <summary>The exact version by its lesson number, even after a change of mind.</summary>
    public Lesson? Find(string id) => versions.GetValueOrDefault(id).Fact;

    /// <summary>The later lesson that replaced or withdrew this one.</summary>
    public Lesson? EndOf(Lesson lesson) => versions.GetValueOrDefault(lesson.Id).Next;

    /// <summary>Whether this lesson is the one of that id, an earlier or a later version of it, or what ended it.</summary>
    public bool Same(Lesson lesson, string id) => versions.TryGetValue(id, out var a)
        && versions.TryGetValue(lesson.Id, out var b) && a.First == b.First;

    /// <summary>All versions that belong here. Each revision keeps the audience of the one it changes.</summary>
    public IEnumerable<Lesson> HistoryAt(string? workspace, string? repository, string? role, string? companion = null) =>
        all.Where(l => l.Companion is { } own ? own == companion :
            l.Workspace == workspace && l.Repository == (repository ?? "") && (l.Role is null || l.Role == role));

    /// <summary>What holds now. Where a reader leaves out the writer's work, it also leaves out the writer's
    /// changes to earlier lessons. The usual view needs no further selection.</summary>
    public ImmutableArray<Lesson> At(string? workspace, string? repository, string? role, string? companion = null, Func<Lesson, bool>? counts = null) =>
        [.. HistoryAt(workspace, repository, role, companion)
            .Where(l => !l.Withdrawn && counts?.Invoke(l) != false && (EndOf(l) is not { } end || counts?.Invoke(end) == false))
            .Select(l => l.Cited())];
}
