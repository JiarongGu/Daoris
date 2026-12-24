using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Serialization;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>One thing somebody said that a lesson came from, exactly as it was said (note 153). The session and the entry's number there say which line it is, so the
/// same words said twice are two. <paramref name="Seq"/> is the place in the record of the fact that holds the whole line. Work reads off the record who said it:
/// <paramref name="Author"/> is the person, or the session of the agent. Nobody's quotation is taken for their word on how things are to be done.</summary>
public sealed record Quote(string Session, int Entry, long Seq, DateTimeOffset At, string Author, string Text)
{
    /// <summary>The companion who said it, by the id the settings name them by, and what they were called then: that name, else their role.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Companion { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Named { get; init; }
    /// <summary>The press that said it to several at once. Each of them has an entry of their own, and the round is the same.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Round { get; init; }
}

/// <summary>The version selected for this assignment. Role practices and shared project guidance have different audiences.
/// <paramref name="Task"/> is empty where it was learned in a conversation the person opened directly, which <see cref="Session"/> then names.
/// <paramref name="Why"/> is empty where the person gave no reason. An agent always gives one.</summary>
public sealed record Lesson(string Id, string Task, string? Workspace, string Repository, string? Role,
    string Author, string Text, string Why, string? Replaces, bool Withdrawn, DateTimeOffset At)
{
    public string? Seat { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Session { get; init; }

    /// <summary>The companion whose own way of working this is. It holds wherever that one works, in any role, and for no one else.
    /// The place is then only where it was learned.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Companion { get; init; }

    /// <summary>The person's own words: the person recorded them, or Work found them verbatim in what the person said in
    /// <see cref="Task"/> or <see cref="Session"/>. Anything else is the experience of the agent that recorded it, under its name.</summary>
    public bool PersonSaid { get; init; }

    /// <summary>What was said that it came from, in the order whoever recorded it gave. Quoting the person makes it no rule of theirs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Quote>? Quotes { get; init; }

    string Origin => Task.Length > 0 ? $"task {Task}" : $"conversation {Session}";

    /// <summary>As others are given it: a quotation cites the person's words without presenting the agent's account of why as the person's.</summary>
    public Lesson Cited() => PersonSaid && Author != RuntimeProtocol.Person
        ? this with { Why = $"The person's own words in {Origin}, quoted exactly by {Author} and checked by Work." } : this;

    public string AsInstruction()
    {
        var scope = Companion is not null ? PersonSaid ? "Your own practice, as the person put it" : "Your own experience"
            : PersonSaid ? Role is null ? "Project guidance" : $"Practice for {Role}"
            : $"Agent experience for {Role ?? "the project"}";
        return $"{scope} #{Id} ({Origin}, {Author})\n{Text}{(Why.Length > 0 ? "\nReason: " + Why : "")}{CameFrom()}";
    }

    // Each quotation stands under whoever said it, so what someone else thought reads neither as the reader's own view nor as something the person settled.
    string CameFrom() => Quotes is not { Count: > 0 } quotes ? "" : "\nWhat it came from:" + string.Concat(quotes.Select(q =>
        $"\n{(q.Author == RuntimeProtocol.Person ? "The person" : Companion is not null && q.Companion == Companion ? "You" : q.Named ?? q.Author)} said, "
        + $"{q.At.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}:\n> {q.Text.ReplaceLineEndings("\n> ")}"));

    internal static string? Include(string? instructions, ImmutableArray<Lesson> lessons)
    {
        if (lessons.IsEmpty) return instructions;
        var prefix = string.IsNullOrEmpty(instructions) ? "" : instructions + "\n\n";
        return prefix + "From earlier work. Weigh agent experience independently. The current request takes precedence.\n\n" + Listed(lessons);
    }

    /// <summary>What goes with the person's next words once the guidance of a conversation's place has changed under it.</summary>
    internal static string Now(IReadOnlyList<Lesson> lessons) => "\n\n[" + (lessons.Count == 0
        ? "Guidance changed: nothing you were given from earlier work is in effect any more.]"
        : "Guidance changed: this is what is in effect now, in place of all you were given from earlier work."
            + " Weigh agent experience independently. The words above take precedence.]\n\n" + Listed(lessons));

    static string Listed(IReadOnlyCollection<Lesson> lessons) => string.Join("\n\n", lessons.Select(l => l.AsInstruction()))
        + (lessons.Any(l => l.Quotes is not null) ? "\n\n[To read what was said around a quotation, call record with that lesson's number in lesson, if you have the tool.]" : "");
}
