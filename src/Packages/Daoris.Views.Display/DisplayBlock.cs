using System.Text.Json;

namespace Daoris.Views;

/// <summary>How something stands. The window gives each its own shape as well as a colour.</summary>
public enum Tone { Plain, Live, Good, Warn, Bad }

/// <summary>One piece of a panel. Kind names the renderer that draws it and Data is that renderer's own, so the set is open: a
/// window without the renderer shows Text, then the Items, then the data itself. Items are the pieces a block arranges.
/// `Daoris.Views.Display.Show` writes the kinds every window draws.</summary>
public sealed record DisplayBlock(string Kind, JsonElement? Data = null)
{
    public Phrase? Text { get; init; }
    public IReadOnlyList<DisplayBlock>? Items { get; init; }

    /// <summary>A block of any kind. Data is serialized as the window reads it. Otherwise says the same in plain words.</summary>
    public static DisplayBlock Of(string kind, object? data = null, Phrase? otherwise = null, IReadOnlyList<DisplayBlock>? items = null) =>
        new(kind, data is null ? null : JsonSerializer.SerializeToElement(data, data.GetType(), Messages.Json)) { Text = otherwise, Items = items };

    // A fold composes its panel anew for every record, so equal content has to compare equal or each would repaint it.
    public bool Equals(DisplayBlock? other) => other is not null && Kind == other.Kind && Text == other.Text &&
        (Data is { } data ? other.Data is { } theirs && JsonElement.DeepEquals(data, theirs) : other.Data is null) &&
        (Items ?? []).SequenceEqual(other.Items ?? []);
    public override int GetHashCode() => HashCode.Combine(Kind, Text, Items?.Count);
}
