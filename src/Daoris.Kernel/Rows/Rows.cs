using System.Text.Json;

namespace Daoris.Kernel.Rows;

// The row contract the window shares with every unit that has something to show (docs/rebuild/09-rows.md). No domain word lives here.

/// <summary>A catalogue key and its arguments.</summary>
public sealed record Words(string Key, IReadOnlyDictionary<string, string>? Args = null);

/// <summary>Exactly one is set: chrome is translated (Words), authored content passes as written.</summary>
public sealed record Text(Words? Words, string? Authored)
{
    public static Text Of(string key, IReadOnlyDictionary<string, string>? args = null) => new(new Words(key, args), null);
    public static Text Written(string authored) => new(null, authored);
}

public enum RowState { Idle, Working, Waiting, NeedsYou, Done, Failed, Off }

/// <summary>A press the row offers; the page shows only these.</summary>
public sealed record Act(string Verb, Words Label, bool Confirm);

/// <summary>How is one of read, said, measured, guessed. Tier is the model tier that ran, where a model ran.</summary>
public sealed record Evidence(string How, DateTimeOffset AsOf, string? Tier);

public sealed record Row(
    string Id, string Kind, long Version,
    Text Title, Text? Detail,
    RowState State, Text? WaitsOn, DateTimeOffset? Since, DateTimeOffset? Deadline,
    IReadOnlyList<Act> Acts, Evidence Evidence, IReadOnlyList<string> Children);

public abstract record RowChange;
public sealed record Upserted(Row Row) : RowChange;
public sealed record Removed(string Id) : RowChange;

public sealed record Press(string RowId, string Verb, JsonElement? Payload);

/// <summary>Exactly one is set: the new row, or the refusal's words.</summary>
public sealed record Answer(Row? Row, Words? Refusal);

public interface IRowSource
{
    string Kind { get; }
    /// <summary>A snapshot as Upserted rows, then changes.</summary>
    IAsyncEnumerable<RowChange> Watch(CancellationToken ct);
    Task<Answer> PressAsync(Press press, CancellationToken ct);
}
