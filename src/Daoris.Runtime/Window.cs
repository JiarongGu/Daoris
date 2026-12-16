using System.Collections.Immutable;
using System.Text;

namespace Daoris.Runtime;

/// <summary>Consecutive entry numbers, inclusive. Spans follow delivery order, so a later span can have earlier numbers.</summary>
public readonly record struct EntrySpan(int First, int Last, int? Replacement = null)
{
    public IEnumerable<int> Numbers() => Enumerable.Range(First, Last - First + 1);

    internal static ImmutableArray<EntrySpan> Of(ReadOnlySpan<Window.Item> items)
    {
        var spans = ImmutableArray.CreateBuilder<EntrySpan>();
        for (var i = 0; i < items.Length; i++)
        {
            var first = items[i].Entry.N;
            while (i + 1 < items.Length && items[i + 1].Entry.N == items[i].Entry.N + 1) i++;
            spans.Add(new(first, items[i].Entry.N));
        }
        return spans.ToImmutable();
    }
}

public sealed class Window
{
    const string Separator = "\n\n";
    readonly long plainBytes;

    internal readonly record struct Item(Entry Entry, long Size, string? Block = null)
    {
        public string SizeSource => Block is not null || Entry.Tokens is null ? "estimate"
            : Entry.Call is null ? "provider" : "provider and estimate";
    }

    Window(IEnumerable<Entry> entries, Seeding seeding)
    {
        var items = ImmutableArray.CreateBuilder<Item>();
        foreach (var entry in entries)
        {
            if (seeding == Seeding.Native)
            {
                var item = Native(entry);
                items.Add(item);
                Fill += item.Size;
                continue;
            }

            var block = Render(entry);
            if (items.Count > 0) plainBytes += Separator.Length;
            plainBytes += Encoding.UTF8.GetByteCount(block);
            var total = Tokens(plainBytes);
            items.Add(new(entry, total - Fill, block));
            Fill = total;
        }
        Items = items.ToImmutable();
        Spans = EntrySpan.Of(Items.AsSpan());
    }

    internal ImmutableArray<Item> Items { get; }
    public IEnumerable<Entry> Entries => Items.Select(item => item.Entry);
    public ImmutableArray<EntrySpan> Spans { get; }
    public long Fill { get; }

    internal (long Fill, long Next) Cost(Entry? input, Report.Fill? live) =>
        (Math.Max(Fill, live?.Tokens ?? 0), input is null ? 0 : Native(input).Size);

    internal Window Fitting(long available, Seeding seeding)
    {
        if (Fill <= available) return this;
        var count = 0;
        foreach (var item in Items)
        {
            if ((available -= item.Size) < 0) break;
            count++;
        }
        return count == 0 ? this : new(Entries.Take(count), seeding);
    }

    public static Window Assemble(IReadOnlyList<Entry> entries, IEnumerable<int> delivered, Seeding seeding = Seeding.Native) =>
        new(delivered.Select(n => entries[n - 1]).OrderBy(e => e.Kind switch { Entry.Instructions => 0, Entry.Brief => 1, _ => 2 }), seeding);

    internal static Item Native(Entry entry) => new(entry, (entry.Tokens ?? Estimate(Text(entry))) + Estimate(entry.Call?.Input));

    static long Estimate(string? text) => text is null ? 0 : Tokens(Encoding.UTF8.GetByteCount(text));

    static long Tokens(long bytes) => (bytes + 3) / 4;

    internal IEnumerable<int> ShorterHeads(IEnumerable<Item> candidates, int length)
    {
        var bytes = plainBytes;
        foreach (var item in candidates)
        {
            var e = item.Entry;
            if (e.Kind != Entry.ActResult || e.Reference.HasValue || e.Text.Length <= length) continue;
            var head = e.Head(length) with { Reference = e.N };
            if (item.Block is { } block)
            {
                var after = bytes - Encoding.UTF8.GetByteCount(block) + Encoding.UTF8.GetByteCount(Render(head));
                if (Tokens(after) >= Tokens(bytes)) continue;
                bytes = after;
            }
            else if (Native(head).Size >= item.Size) continue;
            yield return e.N;
        }
    }

    internal int? PrefixLength(IEnumerable<int> covered)
    {
        var length = 0;
        foreach (var number in covered)
        {
            if (length == Items.Length || Items[length].Entry.N != number) return null;
            length++;
        }
        return length;
    }

    internal ImmutableArray<EntrySpan> SpansAfter(int skip) => skip == 0 ? Spans : EntrySpan.Of(Items.AsSpan(skip..));

    public string Plain(int skip = 0) => string.Join(Separator, Items.Skip(skip).Select(item => item.Block ?? Render(item.Entry)));

    internal static string Text(Entry entry)
    {
        var text = entry.ForAgent().Text;
        if (entry.Reference is { } number) text += $"\n[entry] {number}";
        if (entry.Kept is { } path) text += $"\n[kept] {path}";
        if (entry.NotKept is { } why) text += $"\n[not kept] {why}";
        return text;
    }

    static string Render(Entry entry)
    {
        var text = Text(entry);
        if (entry.Act is not { } act || entry.Call is not { } call) return $"[{entry.Kind}]\n{text}";
        var id = $"{act.Run}/{act.Turn}/{act.Id}";
        var name = call.Door ?? call.Class.ToString().ToLowerInvariant();
        var outcome = call.End is { } end ? $"result {id} {end.ToString().ToLowerInvariant()}" : $"cutoff {id}";
        return $"[call {id} {name}]\n{call.Input}\n[{outcome}]\n{text}";
    }
}
