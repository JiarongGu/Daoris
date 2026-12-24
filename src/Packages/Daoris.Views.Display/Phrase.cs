using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Views;

/// <summary>Words an extension writes itself, which the window's catalogue cannot translate. Text is what every reader sees
/// unless the author also said it in theirs. A plain string is a phrase.</summary>
[JsonConverter(typeof(PhraseConverter))]
public sealed record Phrase(string Text)
{
    /// <summary>The same words by the language the window can be set to, such as zh-Hans.</summary>
    public ImmutableSortedDictionary<string, string> Also { get; init; } = ImmutableSortedDictionary<string, string>.Empty;

    public Phrase In(string language, string text) => this with { Also = Also.SetItem(language, text) };

    public static implicit operator Phrase(string text) => new(text);

    public bool Equals(Phrase? other) => other is not null && Text == other.Text && Also.SequenceEqual(other.Also);
    public override int GetHashCode() => HashCode.Combine(Text, Also.Count);
    public override string ToString() => Text;
}

/// <summary>One language travels as a string, several as a map whose star is for everyone else.</summary>
sealed class PhraseConverter : JsonConverter<Phrase>
{
    const string Everyone = "*";

    public override Phrase Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return new(reader.GetString()!);
        var said = JsonSerializer.Deserialize<Dictionary<string, string>>(ref reader, options);
        if (said is null || !said.Remove(Everyone, out var text)) throw new JsonException("A phrase needs words for every reader.");
        return new(text) { Also = said.ToImmutableSortedDictionary() };
    }

    public override void Write(Utf8JsonWriter writer, Phrase value, JsonSerializerOptions options)
    {
        if (value.Also.IsEmpty) { writer.WriteStringValue(value.Text); return; }
        writer.WriteStartObject();
        writer.WriteString(Everyone, value.Text);
        foreach (var (language, text) in value.Also) writer.WriteString(language, text);
        writer.WriteEndObject();
    }
}
