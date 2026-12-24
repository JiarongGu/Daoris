using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Views.Display;

/// <summary>Writes the blocks every window draws. Each is an ordinary <see cref="DisplayBlock"/>, so they nest in one another and
/// stand beside a kind of the author's own. A place to open is written `To`: `home`, `settings`, `task/…` and `session/…` go
/// through the window's navigation, an https address to the browser.</summary>
public static class Show
{
    /// <summary>Markdown: headings, lists, quotes, code, tables and links.</summary>
    public static DisplayBlock Text(Phrase markdown) => DisplayBlock.Of("text", new { text = markdown }, markdown);

    /// <summary>A file's text in the inspector's own renderer, chosen by the file's name.</summary>
    public static DisplayBlock Document(string text, string file) => DisplayBlock.Of("document", new { text, file }, text);

    public static DisplayBlock Code(string text, string? language = null, Phrase? title = null) =>
        DisplayBlock.Of("code", new { text, language, title }, text);

    /// <summary>A unified patch of any number of files, with the words that differ picked out. File names it where the patch does not.</summary>
    public static DisplayBlock Diff(string patch, string? file = null) => DisplayBlock.Of("diff", new { text = patch, file }, patch);

    /// <summary>What a program wrote, in its own colours. Follow keeps its end in view while it grows.</summary>
    public static DisplayBlock Log(string text, Phrase? title = null, bool follow = false) => DisplayBlock.Of("log", new { text, title, follow }, text);

    /// <summary>Amounts step by step, stacked by series. Every series has one value for each step, and null where nothing was read.</summary>
    public static DisplayBlock Chart(Phrase title, IReadOnlyList<Phrase> steps, IReadOnlyList<Series> series, IReadOnlyList<Level>? levels = null) =>
        DisplayBlock.Of("chart", new { title, steps, series, levels }, title);

    /// <summary>Readings over time. Every series has one value for each instant, and null where nothing was read.</summary>
    public static DisplayBlock Trend(Phrase title, IReadOnlyList<DateTimeOffset> at, IReadOnlyList<Series> series, IReadOnlyList<Level>? levels = null) =>
        DisplayBlock.Of("trend", new { title, at, series, levels }, title);

    /// <summary>One share of a whole as a ring, from 0 to 1.</summary>
    public static DisplayBlock Share(Phrase label, double value, Phrase? note = null) => DisplayBlock.Of("share", new { label, value, note }, label);

    public static DisplayBlock Fields(params IReadOnlyList<Field> fields) => DisplayBlock.Of("fields", new { fields });

    public static DisplayBlock Stats(params IReadOnlyList<Stat> stats) => DisplayBlock.Of("stats", new { stats });

    /// <summary>Rows of as many cells as there are columns. The person can sort by a column. Empty is what a table without rows says.</summary>
    public static DisplayBlock Table(IReadOnlyList<Column> columns, IReadOnlyList<Line> rows, Phrase? caption = null, Phrase? empty = null) =>
        DisplayBlock.Of("table", new { columns, rows, caption, empty });

    public static DisplayBlock List(params IReadOnlyList<Item> items) => DisplayBlock.Of("list", new { items });

    public static DisplayBlock Progress(params IReadOnlyList<Gauge> gauges) => DisplayBlock.Of("progress", new { gauges });

    /// <summary>Quantities beside one another, drawn against the largest.</summary>
    public static DisplayBlock Bars(params IReadOnlyList<Bar> bars) => DisplayBlock.Of("bars", new { bars });

    public static DisplayBlock Tree(params IReadOnlyList<Node> nodes) => DisplayBlock.Of("tree", new { nodes });

    /// <summary>What happened, in the order given.</summary>
    public static DisplayBlock Timeline(params IReadOnlyList<Moment> moments) => DisplayBlock.Of("timeline", new { moments });

    /// <summary>A picture from a data or https address. Alt says what it shows. The blocks beside it make it an illustrated text.</summary>
    public static DisplayBlock Figure(string image, Phrase alt, Phrase? caption = null, params IReadOnlyList<DisplayBlock> beside) =>
        DisplayBlock.Of("figure", new { image, alt, caption }, caption ?? alt, beside);

    public static DisplayBlock Actions(params IReadOnlyList<Link> links) => DisplayBlock.Of("actions", new { links });

    public static DisplayBlock Notice(Tone tone, Phrase title, Phrase? text = null) => DisplayBlock.Of("notice", new { tone, title, text }, text ?? title);

    /// <summary>Blocks under one title. Folded starts it closed.</summary>
    public static DisplayBlock Section(Phrase title, bool folded = false, params IReadOnlyList<DisplayBlock> blocks) =>
        DisplayBlock.Of("section", new { title, folded }, items: blocks);

    public static DisplayBlock Stack(params IReadOnlyList<DisplayBlock> blocks) => DisplayBlock.Of("stack", items: blocks);

    /// <summary>Blocks side by side while there is room for them.</summary>
    public static DisplayBlock Columns(params IReadOnlyList<DisplayBlock> blocks) => DisplayBlock.Of("columns", items: blocks);

    /// <summary>One block shown at a time, each under its title.</summary>
    public static DisplayBlock Tabs(params IReadOnlyList<(Phrase Title, DisplayBlock Block)> tabs) =>
        DisplayBlock.Of("tabs", new { titles = tabs.Select(tab => tab.Title) }, items: [.. tabs.Select(tab => tab.Block)]);

    /// <summary>An instant as the reader's language writes it. It fits a cell.</summary>
    public static DisplayBlock Time(DateTimeOffset at) => DisplayBlock.Of("time", new { at });

    public static DisplayBlock Duration(TimeSpan length) => DisplayBlock.Of("duration", new { seconds = Math.Max(0, (long)length.TotalSeconds) });

    /// <summary>A short word with the shape and colour of how it stands. It fits a cell.</summary>
    public static DisplayBlock Tag(Phrase text, Tone tone = Tone.Plain) => DisplayBlock.Of("tag", new { text, tone }, text);

    /// <summary>One link inside a line or a cell.</summary>
    public static DisplayBlock Link(Phrase label, string to) => DisplayBlock.Of("link", new { label, to }, label);
}

/// <summary>A value beside a label or in a table: words, a number, an instant, a length of time, or a block that fits a line.</summary>
[JsonConverter(typeof(CellConverter))]
public sealed record Cell
{
    Cell(object value) => Value = value;
    internal object Value { get; }

    // Given its own type, a value would convert to a cell once more to reach the record's copy constructor, without end.
    static Cell Of(object value) => new(value);

    public static implicit operator Cell(string text) => Of(text);
    public static implicit operator Cell(Phrase words) => Of(words);
    public static implicit operator Cell(int number) => Of(number);
    public static implicit operator Cell(long number) => Of(number);
    public static implicit operator Cell(double number) => Of(number);
    public static implicit operator Cell(decimal number) => Of(number);
    public static implicit operator Cell(DateTimeOffset at) => Of(Show.Time(at));
    public static implicit operator Cell(TimeSpan length) => Of(Show.Duration(length));
    public static implicit operator Cell(DisplayBlock block) => Of(block);
}

sealed class CellConverter : JsonConverter<Cell>
{
    public override Cell Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        throw new NotSupportedException("A cell is written for the window and never read back.");
    public override void Write(Utf8JsonWriter writer, Cell value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Value, value.Value.GetType(), options);
}

public enum Align { Start, End }

public sealed record Field(Phrase Label, Cell Value, Phrase? Note = null);

/// <summary>A figure that stands on its own. Trend is its earlier values, oldest first.</summary>
public sealed record Stat(Phrase Label, Cell Value, Phrase? Note = null, Tone Tone = Tone.Plain)
{
    public IReadOnlyList<double>? Trend { get; init; }
}

public sealed record Column(Phrase Title, Align Align = Align.Start);

public sealed record Line(params IReadOnlyList<Cell> Cells)
{
    public string? To { get; init; }
}

public sealed record Item(Phrase Title, Phrase? Text = null, Tone Tone = Tone.Plain)
{
    /// <summary>A short value at the end of the line.</summary>
    public Cell? Aside { get; init; }
    public string? To { get; init; }
}

/// <summary>How far something has come: Done of Of, or a share of one without it. No Done means it is under way and nobody
/// can say how far.</summary>
public sealed record Gauge(Phrase Label, double? Done = null, double? Of = null, Tone Tone = Tone.Live)
{
    public Phrase? Note { get; init; }
    public string? To { get; init; }
}

/// <summary>Reads is the value in the author's own words, where the number alone would not say its unit.</summary>
public sealed record Bar(Phrase Label, double Value, Phrase? Reads = null, Tone Tone = Tone.Live);

/// <summary>One line or one colour of a chart. A null says there was no reading, which is not a nought.</summary>
public sealed record Series(Phrase Label, params IReadOnlyList<double?> Values);

/// <summary>A value the readings are held against, such as a limit.</summary>
public sealed record Level(Phrase Label, double Value);

public sealed record Node(Phrase Label, params IReadOnlyList<Node> Children)
{
    public Phrase? Note { get; init; }
    public Tone Tone { get; init; }
    public string? To { get; init; }
    public bool Folded { get; init; }
}

public sealed record Moment(DateTimeOffset At, Phrase Title, Phrase? Text = null, Tone Tone = Tone.Plain)
{
    public string? To { get; init; }
}

/// <summary>Something to open. Main is the one the person most likely wants.</summary>
public sealed record Link(Phrase Label, string To, bool Main = false);
