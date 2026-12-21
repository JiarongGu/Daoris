using System.Collections.Immutable;

namespace Daoris.Runtime;

/// <summary>The version selected for this assignment. Role practices and shared project guidance have different audiences.</summary>
public sealed record Lesson(string Id, string Task, string? Workspace, string Repository, string? Role,
    string Author, string Text, string Why, string? Replaces, bool Withdrawn, DateTimeOffset At)
{
    public string? Seat { get; init; }

    public string AsInstruction()
    {
        var scope = Role is null ? "Project guidance" : $"Practice for {Role}";
        return $"{scope} #{Id} (task {Task}, {Author})\n{Text}\nReason: {Why}";
    }

    internal static string? Include(string? instructions, ImmutableArray<Lesson> lessons)
    {
        if (lessons.IsEmpty) return instructions;
        var lines = lessons.Select(item => item.AsInstruction());
        var prefix = string.IsNullOrEmpty(instructions) ? "" : instructions + "\n\n";
        return prefix + "From earlier work. Follow the current request if it changes this guidance.\n\n"
            + string.Join("\n\n", lines);
    }
}
