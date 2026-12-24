using System.Collections.Immutable;
using System.Globalization;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

/// <summary>One thing said in a conversation. The session and the entry's number there are what it is known by, so the same words said twice are two lines.</summary>
sealed record Line(string Session, int Entry, long Seq, DateTimeOffset At, string Author, string Text)
{
    internal string? Companion { get; init; }
    internal string? Named { get; init; }
    internal long? Round { get; init; }

    /// <summary>The id of its row in the window.</summary>
    internal string Id => $"session/{Session}/entry/{Entry}";

    /// <summary>The words of whoever said it. What the person answers stands quoted above theirs, and is somebody else's.</summary>
    internal string Own { get; } = Author == Person ? Unquoted(Text) : Text;

    internal Quote Quoted(string? words) => new(Session, Entry, Seq, At, Author, words ?? Own) { Companion = Companion, Named = Named, Round = Round };

    static string Unquoted(string text)
    {
        var lines = text.Split('\n');
        var at = 0;
        while (at < lines.Length && lines[at].StartsWith('>'))
        {
            while (at < lines.Length && lines[at].StartsWith('>')) at++;
            if (at == lines.Length || lines[at++].Trim().Length > 0) return text;
        }
        var own = string.Join('\n', lines[at..]);
        return string.IsNullOrWhiteSpace(own) ? text : own;
    }
}

/// <summary>A quotation as whoever records a lesson gives it: the words, the line, or both.</summary>
sealed record Cited(string? Text, string? Line);

/// <summary>A line as it is read back around what a lesson came from.</summary>
public sealed record LineSaid(string Session, int Entry, DateTimeOffset At, string Author, string? Companion, string? Named, string Text, bool? Quoted);

/// <summary>What was said in each conversation and which of it each agent has heard, line by line with whose words they are (note 153). A lesson names the lines it
/// came from, and is read back among the ones around them. It is all read from the sessions' own facts. Nothing is stored for it.</summary>
sealed class Lines
{
    /// <summary>The fact this reads beside those the board does.</summary>
    internal const string Watched = Runtime.Protocol.RuntimeProtocol.Opened;

    sealed class Talk(SessionFact.Requested start)
    {
        internal readonly SessionFact.Requested Start = start;
        internal string Called = start.Role;
        /// <summary>What was said in this session, by the number it has here. A line taken along from another conversation is still the first one.</summary>
        internal readonly SortedDictionary<int, Line> Said = [];
        /// <summary>What others of the chat said, by the words that brought it.</summary>
        internal readonly Dictionary<int, ImmutableArray<Line>> Heard = [];
    }

    readonly Dictionary<string, Talk> talks = [];
    readonly Dictionary<string, Line[]> around = [];

    internal void Hear(SessionFact fact, Kernel.Stored row)
    {
        if (fact is SessionFact.Requested { Parent: null, ReadOnly: false } start) talks[start.Session] = new(start);
        if (!talks.TryGetValue(fact.Session, out var talk)) return;
        switch (fact)
        {
            case SessionFact.Opened { Named: { } name }:
                talk.Called = name;
                break;
            case SessionFact.Branched branch when talk.Start.Origin is { } origin:
                if (!talks.TryGetValue(origin.Session, out var first)) break;
                foreach (var line in branch.Lines)
                {
                    if (first.Said.TryGetValue(line.Source, out var said)) talk.Said[line.N] = said;
                    if (first.Heard.TryGetValue(line.Source, out var heard)) talk.Heard[line.N] = heard;
                }
                break;
            case SessionFact.Entered { Entry: var entry }:
                Brings(talk, entry);
                if (entry.Kind == Entry.Said)
                    talk.Said[entry.N] = new(fact.Session, entry.N, row.Seq, row.At, SessionPrefix + fact.Session, entry.Text) { Companion = talk.Start.Companion, Named = talk.Called };
                // Work writes the brief of a task. What the person says to its writer afterwards is their own.
                else if (entry is { Kind: Entry.Message, From: Person } || entry.Kind == Entry.Brief && talk.Start is { From: Person, Lease: null })
                    talk.Said[entry.N] = new(fact.Session, entry.N, row.Seq, row.At, Person, Material.Read(entry.Text, entry.Files).Words) { Round = entry.Round };
                break;
            // Changed while it waited: nobody was given the first words.
            case SessionFact.Revised change when talk.Said.TryGetValue(change.Entry, out var was):
                talk.Said[change.Entry] = new(was.Session, was.Entry, row.Seq, row.At, was.Author, Material.Read(change.Text, null).Words) { Round = was.Round };
                break;
            case SessionFact.Unsaid gone:
                talk.Said.Remove(gone.Entry);
                talk.Heard.Remove(gone.Entry);
                break;
        }
    }

    void Brings(Talk talk, Entry entry)
    {
        if (entry.Heard is { } heard) talk.Heard[entry.N] = [.. heard.Lines.Select(l => At(l.Session, l.Entry)).OfType<Line>()];
    }

    Line? At(string session, int entry) => talks.GetValueOrDefault(session)?.Said.GetValueOrDefault(entry);

    /// <summary>Who works in a session, by the id the settings name them by.</summary>
    internal string? CompanionIn(string session) => talks.GetValueOrDefault(session)?.Start.Companion;

    /// <summary>What the agent of a session can speak of: what was said to it and by it, and what it was told that others said. An answer that has not reached it yet
    /// is not among them.</summary>
    internal IReadOnlyList<Line> KnownIn(string? session) => session is null || !talks.TryGetValue(session, out var talk) ? []
        : InOrder(talk.Said.Values.Concat(talk.Heard.Values.SelectMany(lines => lines)));

    /// <summary>All that was said in a chat, for the person, who has read every line of it.</summary>
    internal IReadOnlyList<Line> SaidIn(string? session)
    {
        if (session is null || !talks.TryGetValue(session, out var talk)) return [];
        var chat = talk.Start.Circle ?? session;
        return InOrder(talks.Values.Where(t => (t.Start.Circle ?? t.Start.Session) == chat).SelectMany(t => t.Said.Values));
    }

    /// <summary>These lines and the ones already quoted, wherever those were said. Whoever puts a lesson another way has read them in it.</summary>
    internal IReadOnlyList<Line> With(IReadOnlyList<Line> known, IReadOnlyList<Quote>? quotes) => quotes is null ? known
        : InOrder(known.Concat(quotes.Select(q => At(q.Session, q.Entry)).OfType<Line>()));

    static IReadOnlyList<Line> InOrder(IEnumerable<Line> lines) => [.. lines.DistinctBy(l => (l.Session, l.Entry)).OrderBy(l => l.Seq)];

    /// <summary>The quotations as the record has them: whose words each is, and when they were said. Words that nobody said there are refused, and so are words that
    /// were said more than once, with the lines to choose from.</summary>
    internal static IReadOnlyList<Quote> Cite(IReadOnlyList<Line> known, IEnumerable<Cited> asked) => [.. asked.Select(one =>
    {
        var (text, id) = one;
        if (text is null && id is null) throw new Refusal("Give a quotation its words in text, its line, or both.");
        // The same words to several are one thing the person said, though each of them has a line of it.
        var found = known.Where(l => (id is null || l.Id == id) && (text is null || l.Own.Contains(text, StringComparison.Ordinal)))
            .DistinctBy(l => l.Round is { } round ? (object)round : l.Id).ToArray();
        return found switch
        {
            [var line] => line.Quoted(text),
            [] => throw new Refusal(text is null ? $"{id} is no line that was heard here."
                : $"No line that was heard here{(id is null ? "" : $" as {id}")} says \u201c{text}\u201d. Quote the words exactly as they were said, and only words that reached you."),
            _ => throw new Refusal($"\u201c{text}\u201d was said more than once here. Give the line of the one you mean in line:"
                + string.Concat(found.Select(line => $"\n- {line.Id}: {Who(line)}, {line.At.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}{After(known, line)}"))),
        };
    }).DistinctBy(q => (q.Session, q.Entry, q.Text))];

    static string Who(Line line) => line.Author == Person ? "the person" : line.Named ?? line.Author;

    static string After(IReadOnlyList<Line> known, Line line)
    {
        const int room = 60;
        var before = known.LastOrDefault(l => l.Seq < line.Seq);
        if (before is null) return "";
        var words = before.Own.ReplaceLineEndings(" ");
        return $", after {Who(before)} said \u201c{(words.Length <= room ? words : words.Start(room) + "\u2026")}\u201d";
    }

    /// <summary>What stood around the lines a lesson came from when it was recorded, as whoever worked there had heard it. A correction that keeps where the first
    /// version came from is read back among the same lines.</summary>
    internal IReadOnlyList<LineSaid> Around(Lesson lesson, string? session)
    {
        const int near = 3;
        if (lesson.Quotes is not { Count: > 0 } quotes) return [];
        bool Named(Line line) => quotes.Any(q => (q.Session, q.Entry) == (line.Session, line.Entry));
        var known = With(KnownIn(session), quotes);
        var here = known.Where((_, at) => Enumerable.Range(at - near, near * 2 + 1).Any(i => i >= 0 && i < known.Count && Named(known[i])));
        var before = lesson.Replaces is { } old && around.TryGetValue(old, out var lines) && lines.Any(Named) ? lines : [];
        around[lesson.Id] = [.. InOrder(here.Concat(before))];
        return [.. around[lesson.Id].Select(l => new LineSaid(l.Session, l.Entry, l.At, l.Author, l.Companion, l.Named, l.Text, Named(l) ? true : null))];
    }
}
