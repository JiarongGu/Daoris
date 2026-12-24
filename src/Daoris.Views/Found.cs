using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>Where some words are in a whole session, loaded or not, in the order it reads. Asked for nothing, it lists what the person asked.</summary>
public sealed record Found(IReadOnlyList<FoundAt> Places, int Total)
{
    const int Most = 200, Before = 40, After = 160;

    /// <summary>Every line is searched and counted. A long list keeps its latest places.</summary>
    internal static Found Of(IEnumerable<(Row Line, Act? Act)> lines, string words)
    {
        string[] phrase = words.Trim() is { Length: > 0 } query ? [query] : [];
        return Of(lines, phrase);
    }

    /// <summary>The same over lines that hold every one of several words, in any order.</summary>
    internal static Found Of(IEnumerable<(Row Line, Act? Act)> lines, IReadOnlyList<string> terms)
    {
        var places = new Queue<FoundAt>();
        var total = 0;
        foreach (var (line, act) in lines)
        {
            if ((terms.Count == 0 ? Asked(line) : At(line, act, terms)) is not { } place) continue;
            total++;
            places.Enqueue(place);
            if (places.Count > Most) places.Dequeue();
        }
        return new([.. places], total);
    }

    internal static bool Asks(Row row) => row.Voice == Voice.Person || row.Evidence.Entry is { Kind: Entry.Brief };

    static FoundAt? Asked(Row line) => Asks(line) && Passage.OneLine(line.Text, After) is { } text ? new(line.Id, line.Words, line.Since, "", "", text) : null;

    // A line of a request's story also brings the files that were handed over with it.
    static IEnumerable<(string? Text, bool Inside)> Said(Row line) =>
        [(line.Text, false), .. line.Step?.Materials?.SelectMany(m => new (string?, bool)[] { (m.Name, false), (m.Text, true) }) ?? []];

    static FoundAt? At(Row line, Act? act, IReadOnlyList<string> terms)
    {
        foreach (var (text, inside) in act?.Said(line) ?? Said(line))
        {
            if (text is null || !terms.All(term => text.Contains(term, StringComparison.OrdinalIgnoreCase))) continue;
            // The passage opens at whichever of the words comes first.
            var (at, length) = terms.Select(term => (text.IndexOf(term, StringComparison.OrdinalIgnoreCase), term.Length)).Min();
            var start = Math.Max(0, at - Before);
            if (start > 0 && char.IsLowSurrogate(text[start])) start++;
            var end = at + length;
            return new(line.Id, line.Words, line.Since, Flat(text[start..at]), text[at..end], Flat(Passage.Head(text[end..], After))) { Inside = inside };
        }
        return null;
    }

    static string Flat(string text) => string.Join(' ', text.Split((char[]?)null)).Replace("  ", " ", StringComparison.Ordinal);
}

/// <summary>One line to go to, with the words around what matched.</summary>
public sealed record FoundAt(string Row, Words Words, DateTimeOffset At, string Before, string Match, string After)
{
    /// <summary>The match is in what the line opens to, not on the line.</summary>
    public bool Inside { get; init; }
}

/// <summary>One task or conversation that holds the words: how many of its lines do, and the few to go to, the latest first.
/// What was said on a line comes before what the line only opens to.</summary>
public sealed record FoundIn(string Place, int Total, IReadOnlyList<FoundAt> Lines)
{
    const int Most = 3;

    internal static FoundIn? Of(string place, IEnumerable<(Row Line, Act? Act)> lines, IReadOnlyList<string> terms) =>
        Found.Of(lines, terms) is { Total: > 0 } found
            ? new(place, found.Total, [.. found.Places.Reverse().OrderBy(line => line.Inside).Take(Most)]) : null;

    /// <summary>The runtime's own requests to a model were never said to anyone. A task's story already tells what its conversations were given.</summary>
    internal static bool Said(Row line, bool assigned) =>
        line.Evidence.Entry?.Kind is not (Entry.Instructions or Entry.Summarise) && !(assigned && line.Evidence.Entry?.Kind == Entry.Brief);
}

/// <summary>One page of a search through everything on record, the newest conversations first. Next is where the following page goes on,
/// absent once the oldest was read. Left is how many conversations are older than this page.</summary>
public sealed record Recalled(IReadOnlyList<FoundIn> Places, int Left, long? Next)
{
    /// <summary>A page ends after this many places or facts, so one answer stays quick however long the record is.</summary>
    internal const int Page = 20, Facts = 20_000;
}
