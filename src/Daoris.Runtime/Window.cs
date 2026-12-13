using System.Collections.Immutable;
using System.Text;

namespace Daoris.Runtime;

/// <summary>Inclusive entry numbers. Waiting inputs go to Turn separately and can leave gaps among later reports.</summary>
public readonly record struct EntrySpan(int First, int Last)
{
    internal static IEnumerable<EntrySpan> BeforeTurn(int count, IEnumerable<int> waiting, IEnumerable<EntrySpan>? marked)
    {
        var first = 1;
        var omitted = waiting.Select(n => new EntrySpan(n, n)).Concat(marked ?? []);
        foreach (var span in omitted.OrderBy(s => s.First))
        {
            if (first < span.First) yield return new(first, span.First - 1);
            first = Math.Max(first, span.Last + 1);
        }
        if (first <= count) yield return new(first, count);
    }
}

public sealed class Window
{
    Window(ImmutableArray<Entry> entries, ImmutableArray<EntrySpan> spans, int? limit)
    {
        Entries = entries;
        Spans = spans;
        Limit = limit;
        Fill = entries.Sum(Size);
    }

    public ImmutableArray<Entry> Entries { get; }
    public ImmutableArray<EntrySpan> Spans { get; }
    public int? Limit { get; }
    public long Fill { get; }
    public bool Over => Fill > Limit;

    public static Window Assemble(IReadOnlyList<Entry> entries, ImmutableArray<EntrySpan> spans, int? limit)
    {
        IEnumerable<Entry> Selected()
        {
            foreach (var span in spans)
                for (var n = span.First; n <= span.Last; n++) yield return entries[n - 1];
        }

        return new([.. Selected().OrderBy(e => e.Kind switch { Entry.Instructions => 0, Entry.Brief => 1, _ => 2 })], spans, limit);
    }

    internal static long Size(Entry entry) => (entry.Tokens ?? Estimate(entry.Text)) + Estimate(entry.Call?.Input)
        + Estimate(entry.Kept) + Estimate(entry.NotKept);

    static long Estimate(string? text) => text is null ? 0 : (Encoding.UTF8.GetByteCount(text) + 3L) / 4;

    public string Plain() => string.Join("\n\n", Entries.Select(Render));

    static string Render(Entry entry)
    {
        var text = entry.Text;
        if (entry.Kept is { } path) text += $"\n[kept] {path}";
        if (entry.NotKept is { } why) text += $"\n[not kept] {why}";
        if (entry.Act is not { } act || entry.Call is not { } call) return $"[{entry.Kind}]\n{text}";
        var id = $"{act.Run}/{act.Turn}/{act.Id}";
        var name = call.Door ?? call.Class.ToString().ToLowerInvariant();
        return $"[call {id} {name}]\n{call.Input}\n[result {id} {call.End.ToString().ToLowerInvariant()}]\n{text}";
    }
}
