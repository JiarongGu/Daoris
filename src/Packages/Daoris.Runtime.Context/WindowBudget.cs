using System.Collections.Immutable;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>What a host decides about every window: the tokens kept for the answer, how full it may get in percent before room is made by itself, how many of
/// the last turns stay whole then, and how much of a long result stays where it is cut to its beginning.</summary>
public sealed record WindowRules(int Reserve = 4096, int Threshold = 80, int Retain = 2, int Head = 256)
{
    public static readonly WindowRules Default = new();
}

/// <summary>What making room goes by: the line, the input that comes next, and the maker's count, where one stands.</summary>
public sealed record ContextState(ContextLine Line, Entry? Next = null, Report.Fill? Count = null)
{
    /// <summary>Entries something still open depends on. They stay as they are.</summary>
    public IReadOnlySet<int> Held { get; init; } = ImmutableHashSet<int>.Empty;
    /// <summary>Entries with the words of whoever the agent works for, where that is not the person. They stay in place as the person's own do.</summary>
    public IReadOnlySet<int> Directing { get; init; } = ImmutableHashSet<int>.Empty;
    /// <summary>A person wants room now, however full it is.</summary>
    public bool Asked { get; init; }
    /// <summary>How often in a row the maker refused this very context as too long.</summary>
    public int Refused { get; init; }

    // A refused context is judged by the refusal, which asks for more than the person does.
    internal bool OnlyAsked => Asked && Refused == 0;
}

/// <summary>One change that shortens the line: results cut to their beginning ("heads"), thoughts left out ("thoughts"), or older entries behind a summary
/// ("summary"). <paramref name="Failed"/> says why it changed nothing.</summary>
public sealed record ContextTrim(string Step, Pressure Why, ImmutableArray<EntrySpan> Dropped, int? Head = null, string? Failed = null);

/// <summary>The older entries an agent should sum up, since cutting alone does not free enough.</summary>
public sealed record SummaryPlan(Pressure Why, ImmutableArray<EntrySpan> Source)
{
    public static Entry Request(int number) => new(number, Entry.Summarise,
        "Summarise this part of the session briefly for the next turn. Keep goals, decisions, evidence, references and unfinished work. "
        + "Where that rests on something cut short, say which file has the whole of it. Return only the summary.");

    /// <summary>What the agent that writes the summary reads ahead of the request: as much of the source, from its beginning, as fits it.</summary>
    public static Window Reads(IReadOnlyList<Entry> entries, ImmutableArray<EntrySpan> source, Entry request, Seeding seeding, int? limit)
    {
        var window = Window.Assemble(entries, source.SelectMany(s => s.Numbers()), seeding);
        return limit is { } known ? window.Fitting(known - Window.Native(request).Size, seeding) : window;
    }
}

public sealed record RoomPlan(ImmutableArray<ContextTrim> Trims, SummaryPlan? Summary = null)
{
    public static readonly RoomPlan None = new([]);
    public bool IsEmpty => Trims.IsEmpty && Summary is null;
}

/// <summary>How much one agent's context may hold, and what gives way where it holds more. The task and the instructions never do, nor does an act nobody knows
/// the outcome of. Results shrink first, then thoughts go, then a summary takes the place of older turns, beside the person's own words.</summary>
public sealed record WindowBudget(int Limit, Seeding Seeding, int Threshold, int Retain, int Head)
{
    /// <summary>The whole window, where its size is known.</summary>
    public int? Whole { get; init; }
    /// <summary>Nobody has told the size of the window, so what it holds now stands in for the limit. Nothing is ever refused by that.</summary>
    public bool Unmeasured { get; init; }
    /// <summary>The next to read is a program that has read nothing yet. A count of what another one held is not about it.</summary>
    public bool Anew { get; init; }

    /// <summary>The next to read starts from nothing and finds in its folder all of whatever is cut short (<see cref="Original"/>). It pays for the whole past
    /// again, so only the last turns that worked on files keep them whole, in a quarter of a full window at most, and the same text only once.</summary>
    public bool LooksUp { get; init; }

    /// <summary>None where nobody told the size of the window. A window of unknown size is never shortened by itself. For what a person asks give
    /// <paramref name="holding"/>, what it holds now, and that is measured against instead.</summary>
    public static WindowBudget? Of(WindowSize size, Seeding seeding, WindowRules rules, long? holding = null) =>
        (size.Limit ?? (int?)(holding > int.MaxValue ? int.MaxValue : holding)) is not { } limit ? null
            : new(limit, seeding, rules.Threshold, rules.Retain, rules.Head) { Whole = size.Whole, Unmeasured = size.Whole is null };

    /// <summary>How full it may get before room is made by itself.</summary>
    public long CompactAt => (long)Limit * Threshold / 100;

    Report.Fill? Count(ContextState state) => Anew ? null : state.Count;

    Pressure? Measure(ContextState state, Window window) =>
        window.Against(CompactAt, state.Next, Count(state)) is var load && (state.OnlyAsked || load.Over) ? load : null;

    /// <summary>Why the agent cannot take its next input at all, rather than only being short of room.</summary>
    public string? Excess(ContextState state) => Unmeasured ? null : state.Line.Assemble(Seeding).Excess(state.Next, Limit, Count(state));

    bool Past(Pressure why) => !Unmeasured && (why with { Threshold = Limit }).Over;

    // An agent's account of the person's words can drop or bend them, while the request they changed stands whole above it. A summary
    // reads them in their place and leaves them there: the newest that fit in a quarter of a full window, and in the room left over
    // what each of them answered, the agent's last words before a turn they opened.
    HashSet<int> Words(ContextState state, Window window)
    {
        var (items, inputs, room) = (window.Items, state.Line.Inputs.ToHashSet(), CompactAt / 4);
        var kept = new HashSet<int>();
        bool Directs(Entry entry) => entry.Directs || state.Directing.Contains(entry.N);
        void Keep(Window.Item item)
        {
            if (item.Size <= room && kept.Add(item.Entry.N)) room -= item.Size;
        }
        // Between turns the person's next words answer the agent's last ones, which can be a question. Where no turn stays whole, neither would they.
        if (state.OnlyAsked || Retain == 0)
        {
            var end = items.Length - 1;
            while (end > 0 && items[end].Entry.Kind == Entry.Thought) end--;
            if (end > 0 && items[end].Entry.Kind == Entry.Said) Keep(items[end]);
        }
        for (var at = items.Length - 1; at >= 0; at--)
            if (Directs(items[at].Entry)) Keep(items[at]);
        for (var at = items.Length - 1; at > 0; at--)
        {
            if (!Directs(items[at].Entry) || !kept.Contains(items[at].Entry.N) || !inputs.Contains(items[at].Entry.N)) continue;
            var before = at - 1;
            while (before > 0 && items[before].Entry.Kind == Entry.Thought) before--;
            if (items[before].Entry.Kind == Entry.Said) Keep(items[before]);
        }
        return kept;
    }

    // An earlier summary alone is nothing new to summarise.
    static bool HasWork(IEnumerable<Window.Item> range, HashSet<int> kept) =>
        range.Any(i => i.Entry.Kind != Entry.Summary && !kept.Contains(i.Entry.N));

    /// <summary>What to do for the next input to fit, nothing where it does. Apply the trims in their order with <see cref="ContextLine.Trim"/>. A summary
    /// still has to be written: an agent reads its source, and <see cref="Finish"/> judges what it wrote.</summary>
    public RoomPlan Plan(ContextState state)
    {
        if (LooksUp && state is { Asked: false, Refused: 0 } && state.Line.Assemble(Seeding) is var all && Behind(state, all) is { IsEmpty: false } behind)
        {
            var cut = new ContextTrim("heads", all.Against(CompactAt, state.Next, Count(state)), behind, Head);
            var rest = Plan(state with { Line = state.Line.Trim(behind, Head), Count = null });
            return rest with { Trims = [cut, .. rest.Trims] };
        }
        if (state.OnlyAsked)
        {
            // No threshold decides. The recent turns stay whole while what came before them is the larger part, and give way where it is not.
            var (older, most) = Plan(state, Retain);
            return most ? older : Plan(state, 0).Plan;
        }
        if (state.Refused == 0) return Plan(state, Retain).Plan;
        // The provider refused this window, so it holds no more than this, whatever the card and the estimate say. The recent turns give way
        // last: where the older ones free too little, or freed too little the time before.
        var refused = this with { Limit = (int)Math.Min(Limit, state.Line.Assemble(Seeding).Fill) };
        var (plan, enough) = refused.Plan(state, Retain);
        return enough && state.Refused < 2 ? plan : refused.Plan(state, 0).Plan;
    }

    // The next words are about the last answer, so what that rests on stays: the acts of the last turns that read or wrote anything long, the newest first. What
    // nobody confirmed reading stays too, and so does an act something open depends on. A short one is not worth opening a file for.
    ImmutableArray<EntrySpan> Behind(ContextState state, Window window)
    {
        var (line, room, turns, read) = (state.Line, CompactAt / 4, Math.Max(Retain, 1), false);
        var (inputs, unread) = (line.Inputs.ToHashSet(), line.Covered.IsEmpty ? [] : line.Delivered.Skip(line.Covered.Count).ToHashSet());
        var (once, behind) = (new HashSet<(string, string?)>(), new HashSet<int>());
        foreach (var item in window.Items.Reverse())
        {
            var entry = item.Entry;
            if (read && inputs.Contains(entry.N)) (turns, read) = (turns - 1, false);
            if (entry.Kind != Entry.ActResult || entry.Reference is not null || item.Size <= Head) continue;
            read = true;
            var same = (entry.Blob ?? entry.Text, entry.Call is { Input: var input } && input.Length > Head ? input : null);
            if (turns > 0 && once.Add(same) && item.Size <= room || state.Held.Contains(entry.N) || unread.Contains(entry.N)) room -= item.Size;
            else behind.Add(entry.N);
        }
        return Cut(window, window.Items.Where(i => behind.Contains(i.Entry.N)), line);
    }

    ImmutableArray<EntrySpan> Cut(Window window, IEnumerable<Window.Item> items, ContextLine line) =>
        [.. window.ShorterHeads(items, Head).Select((n, i) => new EntrySpan(n, n, line.NextNumber + i))];

    (RoomPlan Plan, bool Enough) Plan(ContextState state, int retain)
    {
        var line = state.Line;
        if (line.Inputs.Count <= retain) return (RoomPlan.None, false);
        var window = line.Assemble(Seeding);
        var pressure = Measure(state, window);
        if (pressure is null) return (RoomPlan.None, true);
        int? recent = retain == 0 ? null : line.Inputs[^retain];
        int? uncovered = retain == 0 ? null : line.Delivered.ElementAtOrDefault(line.Covered.Count);
        // A summary's provider can count higher too. Half of a refused window is safe to send it.
        long? readable = state.Refused > 0 ? Limit / 2 : null;
        bool Eligible(Entry e) => !e.Pinned && e.Kind != Entry.CutOff && !state.Held.Contains(e.N);

        var (asked, before) = (state.OnlyAsked, window.Fill);
        var trims = ImmutableArray.CreateBuilder<ContextTrim>();
        IEnumerable<Window.Item> Older() => window.Items.TakeWhile(i => i.Entry.N != recent && i.Entry.N != uncovered);

        void Apply(ContextTrim trim)
        {
            trims.Add(trim);
            // What was refused and what was counted is no longer what stands there.
            state = state with { Line = state.Line.Trim(trim.Dropped, trim.Head), Count = null, Refused = 0 };
            window = state.Line.Assemble(Seeding);
            pressure = Measure(state, window);
        }

        var heads = Cut(window, Older().Where(i => Eligible(i.Entry)), state.Line);
        if (!heads.IsEmpty) Apply(new("heads", pressure, heads, Head));
        if (pressure is not null)
        {
            var thoughts = Window.SpansOf([.. Older().Where(i => i.Entry.Kind == Entry.Thought && Eligible(i.Entry))]);
            if (!thoughts.IsEmpty) Apply(new("thoughts", pressure, thoughts));
        }
        if (pressure is null) return (new(trims.ToImmutable()), true);
        // Words give way last, and only where the session would otherwise fail.
        var words = Words(state, window);
        var source = Source(words) ?? (Past(pressure) ? Source(words = []) : null);
        long Sum(IEnumerable<Window.Item>? items) => items?.Where(i => !words.Contains(i.Entry.N)).Sum(i => i.Size) ?? 0;
        // No summary is shorter than a few lines. The person would wait for one that frees nothing.
        if (asked && Sum(source) <= Head) source = null;
        var left = window.Fill - Sum(source);
        var enough = asked ? before - left >= Sum(window.Items.Where(i => Eligible(i.Entry))) - Sum(source) : left <= CompactAt - pressure.Next;
        return (new(trims.ToImmutable(), source is null ? null : new(pressure, Window.SpansOf([.. source]))), enough);

        List<Window.Item>? Source(HashSet<int> kept)
        {
            var source = new List<Window.Item>();
            foreach (var item in Older())
            {
                if (HasWork(source, kept) && source.Sum(i => i.Size) + item.Size > readable) break;
                if (Eligible(item.Entry)) source.Add(item);
                else if (HasWork(source, kept)) break;
                else source.Clear();
            }
            return HasWork(source, kept) ? source : null;
        }
    }

    /// <summary>The change a summary makes once it is written, or why it makes none. The summary is on the record of <paramref name="state"/> by then, and
    /// <paramref name="read"/> is what its agent had of the source. <paramref name="failed"/> is what went wrong while it was written.</summary>
    public ContextTrim Finish(ContextState state, Pressure why, ImmutableArray<EntrySpan> read, Entry? summary, string? failed = null)
    {
        if (string.IsNullOrWhiteSpace(summary?.Text)) failed ??= "no confirmed summary";
        var window = state.Line.Assemble(Seeding);
        var had = read.SelectMany(span => span.Numbers()).ToHashSet();
        Window.Item[] range = [.. window.Items.Where(i => had.Contains(i.Entry.N))];
        var kept = Words(state, window);
        if (!HasWork(range, kept) && Past(why)) kept.Clear();
        ImmutableArray<EntrySpan> replaced = [.. Window.SpansOf([.. range.Where(i => !kept.Contains(i.Entry.N))])
            .Select(span => span with { Replacement = summary?.N })];
        if (failed is null && state.Line.Trim(replaced).Assemble(Seeding).Fill >= window.Fill)
            failed = "the summary did not shorten the window";
        return new("summary", why, failed is null ? replaced : [], Failed: failed);
    }
}
