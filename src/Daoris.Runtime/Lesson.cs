using System.Collections.Immutable;

namespace Daoris.Runtime;

/// <summary>The version selected for this assignment. Role practices and shared project guidance have different audiences.</summary>
public sealed record Lesson(string Id, string Task, string? Workspace, string Repository, string? Role,
    string Author, string Text, string Why, string? Replaces, bool Withdrawn, DateTimeOffset At)
{
    public string? Seat { get; init; }

    /// <summary>The person's own words: the person recorded them, or Work found them verbatim in what the person said in
    /// <see cref="Task"/>. Anything else is the experience of the agent that recorded it, under its name.</summary>
    public bool PersonSaid { get; init; }

    public string AsInstruction()
    {
        var scope = PersonSaid ? Role is null ? "Project guidance" : $"Practice for {Role}"
            : $"Agent experience for {Role ?? "the project"}";
        return $"{scope} #{Id} (task {Task}, {Author})\n{Text}\nReason: {Why}";
    }

    internal static string? Include(string? instructions, ImmutableArray<Lesson> lessons)
    {
        if (lessons.IsEmpty) return instructions;
        var lines = lessons.Select(item => item.AsInstruction());
        var prefix = string.IsNullOrEmpty(instructions) ? "" : instructions + "\n\n";
        return prefix + "From earlier work. Weigh agent experience independently. The current request takes precedence.\n\n"
            + string.Join("\n\n", lines);
    }
}
