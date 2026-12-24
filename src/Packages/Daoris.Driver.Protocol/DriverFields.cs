using System.Text.Json;

namespace Daoris.Driver;

/// <summary>JSON fields on driver messages. Text may be empty, identifiers must have a value.</summary>
public static class DriverFields
{
    public static JsonElement Field(this JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) ? field : default;
    public static bool Has(this JsonElement value, string key) => value.Field(key).ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
    public static bool Flag(this JsonElement value, string key) => value.Has(key) && value.GetProperty(key).GetBoolean();
    public static string Identifier(this JsonElement value) => value.GetString() is { Length: > 0 } text ? text : throw new JsonException();
    public static string Name(this JsonElement value, string key) => value.GetProperty(key).Identifier();
    public static string Text(this JsonElement value, string key) => value.GetProperty(key).GetString() ?? throw new JsonException();
    public static string? Optional(this JsonElement value, string key) => value.Has(key) ? value.Name(key) : null;
    /// <summary>The first of these that holds words. A model writes a tool's input, so another shape is passed over, never refused.</summary>
    public static string? Said(this JsonElement value, params ReadOnlySpan<string> keys)
    {
        foreach (var key in keys)
            if (value.Field(key) is { ValueKind: JsonValueKind.String } field && field.GetString() is { Length: > 0 } words) return words;
        return null;
    }
    /// <summary>The first words of an input whose fields nobody here knows.</summary>
    public static string? Said(this JsonElement value) => value.ValueKind != JsonValueKind.Object ? null : value.EnumerateObject()
        .Select(p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null).FirstOrDefault(words => !string.IsNullOrWhiteSpace(words));
    /// <summary>A list of words, in its order. None where it is no list or holds anything else, so half a list never passes for all of it.</summary>
    public static IReadOnlyList<string>? Words(this JsonElement value, string key) =>
        value.Field(key) is { ValueKind: JsonValueKind.Array } list && list.EnumerateArray().All(word => word.ValueKind == JsonValueKind.String && word.GetString() is { Length: > 0 })
            ? [.. list.EnumerateArray().Select(word => word.GetString()!)] : null;
    public static long? ReadCount(this JsonElement value, string key) =>
        value.Field(key) is { ValueKind: JsonValueKind.Number } field && field.TryGetInt64(out var count) && count >= 0 ? count : null;
    public static long Count(this JsonElement value, string key) => value.ReadCount(key) ?? throw new JsonException();
}
