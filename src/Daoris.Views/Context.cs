using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

public sealed record ContextRequest(string Session);

/// <summary>One entry the agent works from, in the order it reads them.</summary>
public sealed record ContextEntry(int N, string Source, string Text, long Size, int? Reference)
{
    public SizeSource SizeSource { get; init; }
    public IReadOnlyList<EntrySpan>? StandsFor { get; init; }
    public string? Author { get; init; }
    public string? Seat { get; init; }
    /// <summary>The role's own instructions, without the lessons that close them. Only the instructions have it.</summary>
    public string? Own { get; init; }
    /// <summary>It carries the note of the agent that worked here before.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Handed { get; init; }
    public Words Words => Words.Author(Source, Author, Seat);
    public Words? State { get; init; }
    public ContextPart Part { get; init; }

    internal static ContextEntry Of(ContextPiece piece) => new(piece.N, piece.Source, piece.Text, piece.Size, piece.Reference)
    {
        SizeSource = piece.SizeSource, StandsFor = piece.StandsFor, Author = piece.Author, Seat = piece.Seat, Own = piece.Own, Handed = piece.Handed, Part = piece.Part,
    };
}

/// <summary>One agent that worked in this conversation, and how much of it that agent was opened with. Whole says it was
/// given everything that stood then. Otherwise it went on in its maker's own conversation and only the rest was sent.</summary>
public sealed record ContextRun(int Run, Cast Cast, bool Whole, int Entries, int Sent)
{
    /// <summary>What it had of the setup its maker's program already had, by what became of each thing (note 117).</summary>
    public IReadOnlyList<Brought> Brought { get; init; } = [];
}

/// <summary>Room made in the context: what went, and how many entries it took.</summary>
public sealed record ContextCut(Words Step, int Turn, int Entries, string? Failed);

/// <summary>What the agent of a session works from now. The transcript keeps what the person can read back, and the two
/// differ after a trim or a hand-over.</summary>
public sealed record ContextReply(IReadOnlyList<ContextEntry> Entries, IReadOnlyList<ContextEntry> Waiting,
    long Fill, int? Limit, Refusal? Refusal = null)
{
    /// <summary>The maker's own count, where it reports one. Fill is Daoris's estimate.</summary>
    public long? Measured { get; init; }
    public ImmutableArray<Report.ContextCategory>? Categories { get; init; }
    /// <summary>The whole window. Limit is what is left of it for the context once room is kept for the answer.</summary>
    public int? Window { get; init; }
    /// <summary>Who told that size. None where nobody did.</summary>
    public WindowSource? WindowSource { get; init; }
    /// <summary>The agent every size here is of, as it was asked for: during a handover the one that comes.</summary>
    public Cast? Cast { get; init; }
    /// <summary>What that agent's program said at its opening it would run. It is no evidence of a turn.</summary>
    public Tier? Expects { get; init; }
    /// <summary>What its maker said really works, the last time it told. None before its first turn.</summary>
    public Tier? Ran { get; init; }
    /// <summary>How full it may get before room is made by itself. A session that has ended has none.</summary>
    public long? CompactAt { get; init; }
    public IReadOnlyList<ContextRun> Runs { get; init; } = [];
    public IReadOnlyList<ContextCut> Cuts { get; init; } = [];
    /// <summary>The guidance from earlier work the agent goes by: what it was opened with, or what came since with the person's words.</summary>
    public IReadOnlyList<Lesson>? Lessons { get; init; }
    /// <summary>All that was learned for whoever works there, newest first, as it stands now: what holds, and what was replaced or let go (note 153).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BoardLesson>? Learned { get; init; }

    public static ContextReply Read(string body)
    {
        var read = SessionWindow.Read(body);
        static int Count(ImmutableArray<EntrySpan> spans) => spans.IsDefault ? 0 : spans.Sum(s => s.Last - s.First + 1);
        return new([.. read.Entries.Select(ContextEntry.Of)], [.. read.Waiting.Select(item => ContextEntry.Of(item) with { State = Words.Queued })],
            read.Fill, read.Limit)
        {
            Measured = read.Live?.Tokens, Categories = read.Live?.Categories,
            Lessons = read.Lessons, Window = read.Window, WindowSource = read.WindowSource, CompactAt = read.CompactAt,
            Cast = read.Cast, Ran = read.Ran, Expects = read.Runs.LastOrDefault(r => r.Summary is null) is { } last && last.Cast == read.Cast ? last.Expects : null,
            // A run that only summarised never worked on the request.
            Runs = [.. read.Runs.Where(r => r.Summary is null).Select(r =>
                new ContextRun(r.Run, r.Cast, r.How != Opening.Warm, Count(r.Window), Count(r.Sent)) { Brought = r.Brought ?? [] })],
            Cuts = [.. read.Compactions.Select(t => new ContextCut(
                t.Step is "thoughts" or "heads" or "summary" ? new($"context.cut.{t.Step}")
                    : new("context.cut.other", new Dictionary<string, string> { ["step"] = t.Step }),
                t.Turn, Count(t.Dropped), t.Failed))],
        };
    }
}
