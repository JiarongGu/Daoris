using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Why an entry is in front of the agent. A reader finds what to correct by this, never by the entry's kind.</summary>
public enum ContextPart { Setting, Request, Person, Team, Handover, Work, Runtime }

/// <summary>One entry an agent reads: whose words it holds, what it is there for, how long it is and who says so.</summary>
public sealed record ContextPiece(int N, string Source, string Text, long Size)
{
    public SizeSource SizeSource { get; init; }
    /// <summary>The person, a service or another session by its name on the bus. "agent" is whoever worked here, "configuration" the settings, "provider" a tool
    /// of the maker's own and "runtime" Daoris itself. A door's result names the door.</summary>
    public string? Author { get; init; }
    /// <summary>Who passed the words on, where that was not their author.</summary>
    public string? Via { get; init; }
    public string? Seat { get; init; }
    public bool Pinned { get; init; }
    /// <summary>The role's own instructions, without the lessons that close them. Only the instructions have it.</summary>
    public string? Own { get; init; }
    /// <summary>It carries the note of the agent that worked here before.</summary>
    public bool Handed { get; init; }
    public IReadOnlyList<Lesson>? Lessons { get; init; }
    public ActId? Act { get; init; }
    public Call? Call { get; init; }
    public string? Kept { get; init; }
    public int? Reference { get; init; }
    /// <summary>What stood in the place of a summary before it. The record keeps each of these entries.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EntrySpan>? StandsFor { get; init; }
    public string? NotKept { get; init; }

    public ContextPart Part => Source switch
    {
        Entry.Instructions => ContextPart.Setting,
        Entry.Brief => ContextPart.Request,
        Entry.Message when Author == RuntimeProtocol.Person => ContextPart.Person,
        Entry.Message or Entry.Question or Entry.Answer => ContextPart.Team,
        Entry.Continue when Handed => ContextPart.Handover,
        Entry.Continue or Entry.Reset or Entry.Summarise => ContextPart.Runtime,
        _ => ContextPart.Work,
    };

    internal static ContextPiece Of(Window.Item item, string? asker, string? learned)
    {
        var entry = item.Entry;
        return new(entry.N, entry.Kind, entry.Text, item.Size)
        {
            SizeSource = item.SizedBy,
            Author = entry.Kind switch
            {
                Entry.Instructions => "configuration",
                Entry.Brief => asker,
                Entry.Message => entry.Author ?? entry.From,
                Entry.Question when entry.From is not null => entry.From,
                Entry.Said or Entry.Partial or Entry.Thought or Entry.Summary => "agent",
                Entry.ActResult => entry.Call?.Door ?? "provider",
                _ => "runtime",
            },
            Via = entry.Author is null ? null : entry.From, Seat = entry.Seat, Pinned = entry.Pinned,
            Own = entry.Kind != Entry.Instructions ? null
                : learned is not null && entry.Text.EndsWith(learned, StringComparison.Ordinal) ? entry.Text[..^learned.Length].TrimEnd() : entry.Text,
            Handed = HandoverNote.Carries(entry),
            Lessons = entry.Lessons, Act = entry.Act, Call = entry.Call, Kept = entry.Kept, Reference = entry.Reference, NotKept = entry.NotKept,
        };
    }
}

/// <summary>What an agent has before it, told the same way whoever made the agent. Every size here is of the one agent <see cref="Cast"/> names. During a
/// handover that is the one that comes. <see cref="Fill"/> is Daoris's estimate and <see cref="Live"/> the maker's own count, and neither stands in for the
/// other.</summary>
public record ContextAccount
{
    public ContextAccount() { }

    /// <summary><paramref name="asker"/> is whose words the brief holds, and <paramref name="lessons"/> are the ones its instructions close with. Without
    /// <paramref name="rules"/> nothing says when room is made by itself, as after the conversation ended.</summary>
    public ContextAccount(ContextLine line, WindowSize size, Seeding seeding, WindowReadings readings, WindowRules? rules, string? asker = null,
        ImmutableArray<Lesson> lessons = default, IEnumerable<Entry>? waiting = null)
    {
        var window = line.Assemble(seeding);
        // The lessons close the instructions. Say which part is the role's own, so a reader can show each where it came from.
        var learned = Lesson.Include(null, lessons.IsDefault ? [] : lessons);
        ContextPiece Piece(Window.Item item) => ContextPiece.Of(item, asker, learned) with
        {
            StandsFor = item.Entry.Kind == Entry.Summary ? line.Shortened.Find(s => s.Summary?.N == item.Entry.N)?.Dropped : null,
        };
        Entries = [.. window.Items.Select(Piece)];
        Waiting = [.. (waiting ?? []).Select(entry => Piece(Runtime.Window.Native(entry)))];
        (Cast, Fill, Window, Limit, WindowSource) = (size.Cast, window.Fill, size.Whole, size.Limit, size.Source);
        (Live, Ran) = (readings.CountFor(size.Cast), readings.RanFor(size.Cast));
        CompactAt = rules is null ? null : WindowBudget.Of(size, seeding, rules)?.CompactAt;
    }

    public IReadOnlyList<ContextPiece> Entries { get; init; } = [];
    /// <summary>What it reads next. None of it counts yet.</summary>
    public IReadOnlyList<ContextPiece> Waiting { get; init; } = [];
    public Cast? Cast { get; init; }
    /// <summary>The model and effort that really work for that cast, as its maker said. None before it said so, and an effort it left out stays unknown.</summary>
    public Tier? Ran { get; init; }
    /// <summary>What the entries come to by Daoris's estimate.</summary>
    public long Fill { get; init; }
    /// <summary>What the maker itself counted, with its own parts where it told any. None where it told nothing that still holds for this agent.</summary>
    public Report.Fill? Live { get; init; }
    /// <summary>The whole window. The limit leaves out what is kept for the answer.</summary>
    public int? Window { get; init; }
    public int? Limit { get; init; }
    /// <summary>Who told the size of the window. None where nobody did.</summary>
    public WindowSource? WindowSource { get; init; }
    /// <summary>How full it may get before room is made by itself.</summary>
    public long? CompactAt { get; init; }
}

/// <summary>The note the agent before left for the one that goes on. It is an ordinary input, so it carries even where a maker cannot replay another's tool
/// calls.</summary>
public static class HandoverNote
{
    const string Lead = "continue\n\nThe agent before you (";

    public static string Write(Cast from, string text) =>
        $"{Lead}{from.Provider}{(from.Model is null ? "" : "/" + from.Model)}) handed this work over to you:\n{text}";

    /// <summary>Whether this input carries such a note.</summary>
    public static bool Carries(Entry entry) => entry.Kind == Entry.Continue && entry.Text.StartsWith(Lead, StringComparison.Ordinal);
}
