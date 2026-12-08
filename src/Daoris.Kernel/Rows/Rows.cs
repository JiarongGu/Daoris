using System.Text.Json;

namespace Daoris.Kernel.Rows;

// The row contract the window shares with every unit that has something to show (docs/rebuild/09-rows.md). No domain word lives here.

/// <summary>A catalogue key and its arguments; Parts are arguments that are themselves words (an actor in a sentence), each said in the reader's language in its place, in one pass
/// with the arguments. A part carries parts one level down (an actor its role) and those carry none, checked at construction. Times are instants an argument names, said as the reader's local time in the reader's language where the sentence has its place (a time is never formatted into Args).</summary>
public sealed record Words(string Key, IReadOnlyDictionary<string, string>? Args = null, IReadOnlyDictionary<string, Words>? Parts = null, IReadOnlyDictionary<string, DateTimeOffset>? Times = null)
{
    /// <summary>The mark a list's items are joined with in an argument: each reader's language puts its own separator in its place (the catalogue's `list.separator`), so a unit never writes one.</summary>
    public const char Separator = '\u001F';

    /// <summary>A list as one argument, said as the reader's language says a list.</summary>
    public static string List(IEnumerable<string> items) => string.Join(Separator, items);

    public IReadOnlyDictionary<string, Words>? Parts { get; init; } = Parts is null || Parts.Values.All(p => p.Parts is null || p.Parts.Values.All(q => q.Parts is null)) ? Parts : throw new ArgumentException("a part of words carries parts one level down and no further", nameof(Parts));
}

/// <summary>Exactly one is set, checked at construction: chrome is translated (Words), authored content passes as written.</summary>
public sealed record Text
{
    public Text(Words? words, string? authored)
    {
        if ((words is null) == (authored is null)) throw new ArgumentException("a text holds exactly one of its words and its authored content");
        Words = words;
        Authored = authored;
    }

    public Words? Words { get; }
    public string? Authored { get; }

    public static Text Of(string key, IReadOnlyDictionary<string, string>? args = null) => new(new Words(key, args), null);
    public static Text Written(string authored) => new(null, authored);
}

/// <summary>Stopped is a session root stopped (one Daoris gave up on is Failed); Todo is a step not yet done and not yet its turn; Idle an actor or a place with nothing to do.</summary>
public enum RowState { Idle, Working, Waiting, NeedsYou, Done, Failed, Off, Todo, Stopped }

/// <summary>A press the row offers; the page shows only these. `Needs` marks an act that cannot be taken without root's words in its payload (a hand-over names
/// the agent, an account added from a composer names it and the account), which a press that carries none, the palette's, is refused. `Label` is the short word on the press and `Tip`, where there is one, the sentence that says what it does.
/// `Menu` draws the act as an item of one menu button so labelled, which every act of the row with that menu shares;
/// choosing it from the opened menu is its press. `Opens`, where the act is a link, is the place it shows instead of a press.</summary>
public sealed record RowAction(string Verb, Words Label, bool Confirm, bool Needs = false, Words? Tip = null, Words? Menu = null, string? Opens = null);

/// <summary>How is one of read, said, measured, guessed. Tier is the model tier that ran, where a model ran.</summary>
public sealed record Evidence(string How, DateTimeOffset AsOf, string? Tier);

/// <summary>How a row takes root's words (a Form row, a session row that listens, a decision card whose answers all read its field): `Send` is the act that sends
/// them (on a card the first answer that does; elsewhere it is not among the row's Acts, so a window draws
/// the others where it likes), `Field` the payload key the words fill with its label and the lines the box grows to, `Pick` the payload key naming one of the row's
/// children to choose among (the child's id is the pick) with its label, and `Folder` the payload key a folder chosen in the system's dialog fills. `Urgent` is a second send with a verb of its own (one that acts at once), and `Initial` what the
/// form holds now, which the field starts from (a queued word being edited, a setting's words) or, for a form of no lines (`Lines` 0, no field: its pick alone), the id of its picked child. `Confidential` marks its field as one whose words are shown back to nobody: drawn masked (one line, never echoed), emptied however the send ends, and never its `Initial`. `Titled` draws the row's title over the field, where the title is the one name of what the field is for. `Required` marks the field as one the send cannot do without.</summary>
public sealed record FormSpec(RowAction Send, string Field, Words FieldLabel, int Lines = 1, string? Pick = null, Words? PickLabel = null, string? Folder = null, RowAction? Urgent = null, string? Initial = null, bool Confidential = false, bool Titled = false, bool Required = false, IReadOnlyList<FormField>? Fields = null);

/// <summary>An additional input in a composer's form, before its main field. Choices, when present, name child rows by id and give the value the field sends.</summary>
public sealed record FormField(string Field, Words Label, bool Required = false, IReadOnlyList<string>? Choices = null);

/// <summary>Subject is the key of what the row is about, set by the unit that publishes it (a session row's own key is its session's id; a landing and a question name the same
/// key), so the window joins rows by it and never by their words. Class is the unit's own name for what a row is among its kind (a story entry's: root, turn, part, effect, failure, close), which a place counts by and never words. Opens is the place the window shows when the row is opened, set by Views where the row can be. Figures are the numbers a unit states about its row (a file's lines added and removed) which a place sums and never reads back out of words.</summary>
public sealed record Row(
    string Id, string Kind, long Version,
    Text Title, Text? Detail,
    RowState State, Text? WaitsOn, DateTimeOffset? Since, DateTimeOffset? Deadline,
    IReadOnlyList<RowAction> Acts, Evidence Evidence, IReadOnlyList<string> Children, Shape Shape = Shape.Inline, string? Subject = null, string? Opens = null, FormSpec? Form = null, string? Class = null, IReadOnlyDictionary<string, long>? Figures = null)
{
    /// <summary>Whether a press of this verb is one the row offers: one of its acts, or a send of its form.</summary>
    public bool Offers(string verb) => Acts.Any(a => a.Verb == verb) || Form?.Send.Verb == verb || Form?.Urgent?.Verb == verb;
}

public abstract record RowChange;
public sealed record Upserted(Row Row) : RowChange;
/// <summary>Its version is above every version the row had, so a row that comes back is newer than its removal.</summary>
public sealed record Removed(string Id, long Version) : RowChange;
/// <summary>A watch's snapshot is whole: what came before it is the source as it stands, and its first build did not fail. Sent once, after the snapshot.</summary>
public sealed record Settled : RowChange;

/// <summary>Version is the one the presser saw: a source that judges it refuses a press on a row that has moved since. By is the actor of the channel the press came
/// through, which Views sets from the seat (D380); the page never names it, and a press no channel stood behind has none.</summary>
public sealed record Press(string RowId, string Verb, JsonElement? Payload, long? Version = null, Actor? By = null);

/// <summary>What an accepted press came to, including whether the operation itself failed.</summary>
public sealed record PressNotice(Words Words, bool Failed = false);

/// <summary>Exactly one is set, checked at construction: the new row, or the refusal's words.</summary>
public sealed record Answer
{
    public Answer(Row? row, Words? refusal)
    {
        if ((row is null) == (refusal is null)) throw new ArgumentException("an answer holds exactly one of a row and a refusal");
        Row = row;
        Refusal = refusal;
    }

    public Row? Row { get; }
    public Words? Refusal { get; }

    /// <summary>The id of the row the act just made (the account a provider's press added, the repository an add made), which the window brings into view; none where it made nothing.</summary>
    public string? Made { get; init; }

    /// <summary>The words of an accepted press's outcome, where it has something to tell the owner.</summary>
    public PressNotice? Notice { get; init; }
}

public interface IRowSource
{
    string Kind { get; }
    /// <summary>A snapshot as Upserted rows, then changes. A press on a row goes to the source that published it.</summary>
    IAsyncEnumerable<RowChange> Watch(CancellationToken ct);
    Task<Answer> PressAsync(Press press, CancellationToken ct);
}
