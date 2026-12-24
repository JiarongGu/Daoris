using System.Collections.Immutable;
using System.Text;

namespace Daoris.Runtime;

/// <summary>The entries one agent reads, in the order it reads them, each with its size. A native window hands them over one by one, a plain one as a single
/// text. A size is Daoris's own estimate wherever no maker counted that entry, and says which.</summary>
public sealed class Window
{
    public static ImmutableArray<EntrySpan> SpansOf(ReadOnlySpan<Item> items)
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

    const string Separator = "\n\n";
    readonly long plainBytes;

    /// <summary>One entry and its size in tokens. <paramref name="Block"/> is its part of the text where the window is a plain one.</summary>
    public readonly record struct Item(Entry Entry, long Size, string? Block = null)
    {
        public SizeSource SizedBy => Block is not null || Entry.Tokens is null ? SizeSource.Estimate
            : Entry.Call is null ? SizeSource.Provider : SizeSource.Both;
    }

    Window(IEnumerable<Entry> entries, Seeding seeding, string? sourceDoor = null)
    {
        SourceDoor = seeding == Seeding.Plain ? sourceDoor : null;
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

            var block = Render(entry, sourceDoor);
            if (items.Count > 0) plainBytes += Separator.Length;
            plainBytes += Encoding.UTF8.GetByteCount(block);
            var total = Tokens(plainBytes);
            items.Add(new(entry, total - Fill, block));
            Fill = total;
        }
        Items = items.ToImmutable();
        Spans = SpansOf(Items.AsSpan());
    }

    /// <summary>Where the agent asks for originals. Without a door it opens the files in its own folder.</summary>
    public string? SourceDoor { get; }
    public ImmutableArray<Item> Items { get; }
    public IEnumerable<Entry> Entries => Items.Select(item => item.Entry);
    public ImmutableArray<EntrySpan> Spans { get; }
    /// <summary>What the entries come to together, by the sizes they have here.</summary>
    public long Fill { get; }

    /// <summary>How full this is with the input that comes next, against a line it is held to. <paramref name="count"/> is the maker's own count of the same
    /// conversation, where one stands.</summary>
    public Pressure Against(long line, Entry? next, Report.Fill? count = null) =>
        new(Fill, next is null ? 0 : Native(next).Size, line, count?.Held());

    /// <summary>Why an agent cannot take this with its next input, none where it can or nobody has told the limit.</summary>
    public string? Excess(Entry? next, int? limit, Report.Fill? count = null)
    {
        if (limit is not { } most) return null;
        var load = Against(most, next, count);
        return load.Full > most ? $"the window needs {load.Full} tokens, past the limit of {most}"
            : load.Over ? $"the window with its next input is past the limit of {most} tokens" : null;
    }

    /// <summary>The first entries that fit in the room given, or all of them where not even the first one does.</summary>
    public Window Fitting(long available, Seeding seeding)
    {
        if (Fill <= available) return this;
        var count = 0;
        foreach (var item in Items)
        {
            if ((available -= item.Size) < 0) break;
            count++;
        }
        return count == 0 ? this : new(Entries.Take(count), seeding, SourceDoor);
    }

    /// <summary>The entries of these numbers, the instructions and the brief ahead of everything said since.</summary>
    public static Window Assemble(IReadOnlyList<Entry> entries, IEnumerable<int> delivered, Seeding seeding = Seeding.Native, string? sourceDoor = null) =>
        new(delivered.Select(n => n <= entries.Count && entries[n - 1].N == n ? entries[n - 1] : entries.First(e => e.N == n)).OrderBy(e => e.Kind switch { Entry.Instructions => 0, Entry.Brief => 1, _ => 2 }), seeding, sourceDoor);

    // What a provider charges for one picture varies with its size and stays near this for the size the window sends.
    const long ImageTokens = 1600;

    /// <summary>One entry as a native window holds it, with its size.</summary>
    public static Item Native(Entry entry) => new(entry, (entry.Tokens ?? Estimate(Text(entry))) + Estimate(entry.Call?.Input)
        + ImageTokens * (entry.Files?.Count(f => (f.Shown ?? f.Type) is not null) ?? 0));

    static long Estimate(string? text) => text is null ? 0 : Tokens(Encoding.UTF8.GetByteCount(text));

    static long Tokens(long bytes) => (bytes + 3) / 4;

    // The acts among these that take less room as their beginnings alone.
    internal IEnumerable<int> ShorterHeads(IEnumerable<Item> candidates, int length)
    {
        var bytes = plainBytes;
        foreach (var item in candidates)
        {
            var e = item.Entry;
            if (e.Kind != Entry.ActResult || e.Reference.HasValue) continue;
            var head = Heads.Of(e, length);
            if (item.Block is { } block)
            {
                var after = bytes - Encoding.UTF8.GetByteCount(block) + Encoding.UTF8.GetByteCount(Render(head, SourceDoor));
                if (Tokens(after) >= Tokens(bytes)) continue;
                bytes = after;
            }
            else if (Native(head).Size >= item.Size) continue;
            yield return e.N;
        }
    }

    /// <summary>How many entries this begins with that are exactly the ones given, none where it begins otherwise. An agent that had those can go on from
    /// there.</summary>
    public int? PrefixLength(IEnumerable<int> covered)
    {
        var length = 0;
        foreach (var number in covered)
        {
            if (length == Items.Length || Items[length].Entry.N != number) return null;
            length++;
        }
        return length;
    }

    public ImmutableArray<EntrySpan> SpansAfter(int skip) => skip == 0 ? Spans : SpansOf(Items.AsSpan(skip..));

    /// <summary>The one text a plain window hands over.</summary>
    public string Plain(int skip = 0) => string.Join(Separator, Items.Skip(skip).Select(item => item.Block ?? Render(item.Entry)));

    const string InFolder = $"[What is under {KeptFile.Placed} is in your own folder, as it was given. Daoris puts a changed one back, so copy a file elsewhere there before you change it.]";

    /// <summary>Where the files accompanying some words can be opened. A batch gives the common directory once and the paths
    /// below it in order. Keep the giver's name wherever it differs, even for two names of one file (note 178).</summary>
    public static string WithFiles(string words, IReadOnlyList<KeptFile>? files)
    {
        if (files is not { Count: > 0 }) return words;
        var (body, batch) = files.Count > 1 ? NamedFile.Separate(words, files) : (words, null);
        return body + FileList(body, files, batch);
    }

    static string FileList(string words, IReadOnlyList<KeptFile> files, IReadOnlyList<NamedFile>? batch)
    {
        const string root = KeptFile.Placed + "/";
        var named = KeptFile.NamedIn(words);

        var given = batch is not null ? files : files.Where(f => !named.Contains(f.Place) || !Natural(f) || f.Reading is { } text && !named.Contains(KeptFile.PlaceOf(text))).ToArray();
        if (given.Count == 0) return "";
        if (given is [var one])
        {
            var line = named.Contains(one.Place) && Natural(one) ? "" : $"\n[file {one.Name}] {one.Place}";
            if (one.Reading is { } reading && !named.Contains(KeptFile.PlaceOf(reading)))
                line += $"\n[Extracted text of {one.Name}, may be incomplete] {KeptFile.PlaceOf(reading)}";
            return line;
        }

        var folder = given[0].Path;
        foreach (var file in given)
        {
            Common(file.Path);
            if (file.Reading is { } reading) Common(reading);
        }
        folder = folder[..(folder.LastIndexOf('/') + 1)];
        var list = new StringBuilder($"\n[Files under {root}{folder}]");
        for (var i = 0; i < given.Count; i++)
        {
            var file = given[i];
            list.Append('\n');
            if (batch?[i] is { } material) list.Append("[version ").Append(material.Revision).Append(material.Origin).Append("] ");
            var path = file.Path[folder.Length..];
            if (path != file.Name && !path.EndsWith("/" + file.Name, StringComparison.Ordinal)) list.Append("[file ").Append(file.Name).Append("] ");
            list.Append(path);
            if (file.Reading is { } reading && !named.Contains(KeptFile.PlaceOf(reading))) list.Append("\n  [Extracted text, may be incomplete] ").Append(reading.AsSpan(folder.Length));
        }
        return list.ToString();

        static bool Natural(KeptFile file) => file.Path.EndsWith("/" + file.Name, StringComparison.Ordinal);
        void Common(string path) => folder = folder[..folder.AsSpan().CommonPrefixLength(path)];
    }

    /// <summary>What every agent reads of an entry: the words, who passed them on, and what goes with them.</summary>
    public static string Text(Entry entry) => Text(entry, null);

    static string Text(Entry entry, string? sourceDoor)
    {
        var shown = entry.Files is { Count: > 0 } ? entry with { Text = WithFiles(entry.Text, entry.Files) } : entry;
        var text = shown.ForAgent().Text;
        if (entry.Heard is { } heard) text = heard.Around(text);
        if (entry.Files is { Count: > 0 }) text += $"\n{InFolder}";
        if (entry.Lessons is { } lessons) text += Lesson.Now(lessons);
        if (entry.Whole is { } whole) text += Heads.Note(whole, sourceDoor);
        if (entry.Call?.Whole is { } input) text += Heads.Note(input, sourceDoor, "call ");
        if (entry.NotKept is { } why) text += $"\n[not kept] {why}";
        return text;
    }

    static string Render(Entry entry, string? sourceDoor = null)
    {
        var text = Text(entry, sourceDoor);
        if (entry.Act is not { } act || entry.Call is not { } call) return $"[{entry.Kind}]\n{text}";
        var id = $"{act.Run}/{act.Turn}/{act.Id}";
        var name = call.Door ?? call.Class.ToString().ToLowerInvariant();
        var outcome = call.End is { } end ? $"result {id} {end.ToString().ToLowerInvariant()}" : $"cutoff {id}";
        return $"[call {id} {name}]\n{call.Input}\n[{outcome}]\n{text}";
    }
}
