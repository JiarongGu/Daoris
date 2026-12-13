using System.Collections.Immutable;
using System.Text;

namespace Daoris.Runtime;

/// <summary>Consecutive entry numbers, inclusive. Spans follow delivery order, so a later span can have earlier numbers.</summary>
public readonly record struct EntrySpan(int First, int Last)
{
    public IEnumerable<int> Numbers() => Enumerable.Range(First, Last - First + 1);

    internal static ImmutableArray<EntrySpan> Of(ImmutableArray<Entry> entries)
    {
        var spans = ImmutableArray.CreateBuilder<EntrySpan>();
        for (var i = 0; i < entries.Length; i++)
        {
            var first = entries[i].N;
            while (i + 1 < entries.Length && entries[i + 1].N == entries[i].N + 1) i++;
            spans.Add(new(first, entries[i].N));
        }
        return spans.ToImmutable();
    }
}

public sealed class Window
{
    Window(ImmutableArray<Entry> entries)
    {
        Entries = entries;
        Spans = EntrySpan.Of(entries);
        Fill = entries.Sum(Size);
    }

    public ImmutableArray<Entry> Entries { get; }
    public ImmutableArray<EntrySpan> Spans { get; }
    public long Fill { get; }

    public static Window Assemble(IReadOnlyList<Entry> entries, IEnumerable<int> delivered) =>
        new([.. delivered.Select(n => entries[n - 1]).OrderBy(e => e.Kind switch { Entry.Instructions => 0, Entry.Brief => 1, _ => 2 })]);

    internal static long Size(Entry entry) => (entry.Tokens ?? Estimate(entry.Text)) + Estimate(entry.Call?.Input)
        + Estimate(entry.Kept) + Estimate(entry.NotKept);

    static long Estimate(string? text) => text is null ? 0 : (Encoding.UTF8.GetByteCount(text) + 3L) / 4;

    internal int? PrefixLength(IEnumerable<int> covered)
    {
        var length = 0;
        foreach (var number in covered)
        {
            if (length == Entries.Length || Entries[length].N != number) return null;
            length++;
        }
        return length;
    }

    public string Plain(int skip = 0) => string.Join("\n\n", Entries.Skip(skip).Select(Render));

    static string Render(Entry entry)
    {
        var text = entry.Text;
        if (entry.Kept is { } path) text += $"\n[kept] {path}";
        if (entry.NotKept is { } why) text += $"\n[not kept] {why}";
        if (entry.Act is not { } act || entry.Call is not { } call) return $"[{entry.Kind}]\n{text}";
        var id = $"{act.Run}/{act.Turn}/{act.Id}";
        var name = call.Door ?? call.Class.ToString().ToLowerInvariant();
        var outcome = call.End is { } end ? $"result {id} {end.ToString().ToLowerInvariant()}" : $"cutoff {id}";
        return $"[call {id} {name}]\n{call.Input}\n[{outcome}]\n{text}";
    }
}
