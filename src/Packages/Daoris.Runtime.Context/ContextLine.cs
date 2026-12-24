using System.Collections.Immutable;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Room that was made in a conversation: which entries gave way, to their first <paramref name="Head"/> characters, to the
/// <paramref name="Summary"/>, or to nothing.</summary>
public sealed record Shortening(ImmutableArray<EntrySpan> Dropped, int? Head = null, Entry? Summary = null)
{
    /// <summary>The last entry the agent had by then. Whoever goes on from an earlier one finds everything as it stood there.</summary>
    public int After { get; init; }
}

/// <summary>One conversation as its record holds it. An agent reads some of the entries, and another agent reads the same ones. <paramref name="Delivered"/>
/// names those, in their order. <paramref name="Inputs"/> are the ones that opened a turn, and <paramref name="Covered"/> are the first of the delivered
/// ones, as far as the agent at work confirmed that it had them.</summary>
public sealed record ContextLine(ImmutableList<Entry> Entries, ImmutableList<int> Delivered, ImmutableList<int> Inputs, ImmutableList<int> Covered)
{
    public static readonly ContextLine Empty = new([], [], [], []);

    /// <summary>All the room made in it so far, in its order.</summary>
    public ImmutableList<Shortening> Shortened { get; init; } = [];

    public int NextNumber => Entries.IsEmpty ? 1 : Entries[^1].N + 1;

    /// <summary>An entry the agent has before it from now on.</summary>
    public ContextLine Add(Entry entry, bool opensTurn = false) => Record(entry).Give(entry.N, opensTurn);

    /// <summary>An entry of the record that no agent has yet: an input that waits, or a summary before it takes the place of what it sums up.</summary>
    public ContextLine Record(Entry entry) => this with { Entries = Entries.Add(entry) };

    /// <summary>The agent gets an entry that is on the record.</summary>
    public ContextLine Give(int number, bool opensTurn = false) => this with
    {
        Delivered = Delivered.Add(number), Inputs = opensTurn ? Inputs.Add(number) : Inputs,
    };

    /// <summary>The agent at work confirmed that it had everything so far.</summary>
    public ContextLine Read() => this with { Covered = Delivered };

    public Window Assemble(Seeding seeding = Seeding.Native) => Window.Assemble(Entries, Delivered, seeding);

    /// <summary>All of what is cut short in what the agent has, or named by a summary there. Whoever opens an agent on this puts these files into its folder
    /// first.</summary>
    public IEnumerable<Original> Originals => ToPlace(false);

    /// <summary>A door can read directly from the record. Keep any paths a summary already told the agent to open.</summary>
    public IEnumerable<Original> ToPlace(bool byDoor)
    {
        static IEnumerable<Original> Of(Entry entry)
        {
            if (entry.Whole is { } result) yield return result;
            if (entry.Call?.Whole is { } input) yield return input;
        }
        var has = Delivered.Select(At);
        string[] summaries = [.. has.Where(e => e.Kind == Entry.Summary).Select(e => e.Text)];
        IEnumerable<Original> placed = byDoor ? [] : has.SelectMany(Of);
        return placed.Concat(summaries is [] ? [] : Entries.SelectMany(Of).Where(o => summaries.Any(s => s.Contains(o.Place, StringComparison.Ordinal))))
            .DistinctBy(o => o.Path);
    }

    // A copy has no first entry until its instructions come.
    Entry At(int number) => number <= Entries.Count && Entries[number - 1].N == number ? Entries[number - 1] : Entries.First(e => e.N == number);

    /// <summary>The line once entries gave way: to nothing, to the entry named as their replacement, or to their own first characters where
    /// <paramref name="head"/> gives a length. The record keeps every one of them.</summary>
    public ContextLine Trim(ImmutableArray<EntrySpan> dropped, int? head = null)
    {
        if (dropped.IsDefaultOrEmpty) return this;
        var last = Delivered.Select(At).Where(e => e.Kind != Entry.Summary).Select(e => e.Reference ?? e.N).DefaultIfEmpty().Max();
        return Make(new(dropped, head, head is null ? Entries.Find(e => e.N == dropped[0].Replacement) : null) { After = last });
    }

    /// <summary>The same room again, in a copy of the conversation it was made in (<see cref="ShortenedIn"/>).</summary>
    public ContextLine Repeat(Shortening made) => (made.Summary is { } summary ? Record(summary) : this).Make(made);

    /// <summary>What a copy of this line up to the entry <paramref name="last"/> begins with instead of making the same room anew.
    /// <paramref name="copied"/> gives each entry taken along its number in the copy. Room made only after that entry stays out, so nothing in the copy
    /// tells of what came later, and what gave way to it is whole there.</summary>
    public ImmutableArray<Shortening> ShortenedIn(IReadOnlyDictionary<int, int> copied, int last)
    {
        var numbers = copied.ToDictionary();
        var next = copied.Values.Max() + 1;
        var again = ImmutableArray.CreateBuilder<Shortening>();
        foreach (var made in Shortened.TakeWhile(s => s.After <= last))
        {
            var dropped = ImmutableArray.CreateBuilder<EntrySpan>();
            foreach (var span in made.Dropped)
                foreach (var number in span.Numbers())
                {
                    if (!numbers.TryGetValue(number, out var there)) continue;
                    int? stands = made.Head is null && made.Summary is null ? null : next;
                    if (made.Head is not null) numbers[span.Replacement!.Value] = next++;
                    if (made.Head is null && dropped.Count > 0 && dropped[^1].Last == there - 1) dropped[^1] = dropped[^1] with { Last = there };
                    else dropped.Add(new(there, there, stands));
                }
            if (dropped.Count == 0) continue;
            if (made.Summary is { } summary) numbers[summary.N] = next++;
            again.Add(made with
            {
                Dropped = dropped.ToImmutable(), Summary = made.Summary is { } own ? own with { N = numbers[own.N] } : null,
                After = copied.Where(c => c.Key <= made.After).Max(c => c.Value),
            });
        }
        return again.ToImmutable();
    }

    ContextLine Make(Shortening made)
    {
        var dropped = made.Dropped;
        var entries = Entries.ToBuilder();
        if (made.Head is { } length)
            foreach (var span in dropped)
                entries.Add(Heads.Of(At(span.First), length) with { N = span.Replacement!.Value });
        var renumbered = Renumbered(dropped);
        // A summary stands where the last entry it replaces stood, after the words kept from among them.
        ImmutableList<int> Rewrite(ImmutableList<int> numbers) => [.. numbers.Select(renumbered).OfType<int>().Reverse().Distinct().Reverse()];
        var delivered = Rewrite(Delivered);
        return new(entries.ToImmutable(), delivered, [.. Inputs.Select(n => renumbered(n) ?? n)], Covered == Delivered ? delivered : Rewrite(Covered))
            { Shortened = Shortened.Add(made) };
    }

    /// <summary>Where a number points once these gave way: the same, the entry that stands for it now, or none.</summary>
    public static Func<int, int?> Renumbered(ImmutableArray<EntrySpan> dropped)
    {
        var replaced = new Dictionary<int, int?>();
        foreach (var span in dropped)
            foreach (var n in span.Numbers()) replaced[n] = span.Replacement;
        return n => replaced.GetValueOrDefault(n, n);
    }
}
