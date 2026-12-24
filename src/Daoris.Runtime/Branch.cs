using System.Collections.Immutable;
using System.Globalization;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>A conversation opened from a line of another one (note 92). It starts from its own copy of what was said and done up to that line,
/// with the words, files and results as they stood, so any maker can take it on and the first conversation goes on or ends without it. Room made there
/// by that line is made here too (note 172), so nobody sums up the same past twice.
/// The instructions stay behind: the new one gets its role's own, as they are today. One that is opened alone takes nothing along (note 167): it begins as
/// any start does, and only the way back is kept.</summary>
sealed record Branch(Session From, int At, int? Instead, bool Alone = false)
{
    public BranchPoint Origin => new(From.Id, At, Instead) { Alone = Alone };

    /// <summary>The folder it goes on in where the start names none. A task's checkout is Work's to give, so one opened from there needs its own.</summary>
    public string? Folder => From.Leased ? null : From.Folder;

    /// <summary>What a start asks to open from, none where it names no session, or why it cannot be opened from there.</summary>
    internal static (Branch? Branch, string? Why) Read(Message start, IReadOnlyDictionary<string, Session> sessions)
    {
        if (start.Attrs["from"] is not Value.Text { V: var id }) return default;
        if (!sessions.TryGetValue(id, out var from)) return (null, $"there is no session {id} to open it from");
        if (start.Attrs["alone"] is Value.Text { V: "true" })
            return (new(from, from.Entries.FindLast(e => e.Kind is Entry.Brief or Entry.Message or Entry.Said or Entry.Partial && Stands(from, e))?.N ?? 0, null, Alone: true), null);
        if (start.Attrs["at"] is not Value.Text { V: var at } || !int.TryParse(at, NumberStyles.None, CultureInfo.InvariantCulture, out var entry))
            return (null, "it needs the entry to open it from in at");
        if (from.Entries.Find(e => e.N == entry) is not { } line) return (null, $"session {id} has no entry {entry}");
        // Said another way, a message stays behind with everything after it. Its own words are still in the first conversation.
        if (start.Attrs["instead"] is not Value.Text { V: "true" }) return (new(from, entry, null), null);
        return line.Kind is Entry.Message or Entry.Brief ? (new(from, entry - 1, entry), null) : (null, $"entry {entry} is not something the person said");
    }

    // The person's and the agent's words, and each act with its result. A head or a summary stands for lines that are still here whole, and comes along
    // as the room that was made.
    // The runtime's own prompts to a model, and words nobody took up yet, were never part of what was said.
    bool Taken(Entry entry) => entry.N <= At && Stands(From, entry)
        && entry.Kind is not (Entry.Instructions or Entry.Summarise or Entry.Summary or Entry.Continue or Entry.Reset);

    static bool Stands(Session from, Entry entry) => entry.Reference is null && !from.Waiting.Contains(entry.N) && !from.OpenOffers.Contains(entry.N)
        && !from.TakenBack.Contains(entry.N);

    // The same summary, which the first conversation has under a number of its own.
    TakenLine Summary(Entry summary) => new(summary.N, From.Entries.First(e => e.Kind == Entry.Summary && e.Recorded == summary.Recorded).N, summary.Recorded);

    /// <summary>The start with the lines it takes along and the words that open the new direction. With nothing to take along the words are its
    /// brief, as in any start.</summary>
    internal Machine.Step Open(Machine.Step start, string id, string words, string author, string? seat, IReadOnlyList<KeptFile>? files = null)
    {
        var taken = From.Entries.Where(Taken).ToArray();
        if (taken.Length == 0) return start;
        // One and two are the instructions' and the brief's. A session that began from a brief keeps it there.
        var next = 3;
        var lines = taken.Select(e => new TakenLine(e.Kind == Entry.Brief ? 2 : next++, e.N, e.Recorded)).ToImmutableArray();
        // A branch of a branch may begin with the first one's brief or, past it, with a message.
        if (lines[0].N != 2) lines = [.. lines.Select(l => l with { N = l.N - 1 })];
        var made = From.Line.ShortenedIn(lines.ToDictionary(l => l.Source, l => l.N), At);
        var last = made.SelectMany(s => s.Dropped).Max(d => d.Replacement) ?? lines[^1].N;
        return start with
        {
            Written =
            [
                .. start.Written,
                new SessionFact.Branched(id, lines) { Shortened = [.. made.Select(m => new TakenRoom(m.Dropped, m.After, m.Head, m.Summary is { } s ? Summary(s) : null))] },
                new SessionFact.Entered(id, new(last + 1, Entry.Message, words, From: author) { Seat = seat, Files = files }),
            ],
        };
    }
}
