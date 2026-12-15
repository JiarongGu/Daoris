using System.Text.Json;

namespace Daoris.Runtime;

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
    public static long? ReadCount(this JsonElement value, string key) =>
        value.Field(key) is { ValueKind: JsonValueKind.Number } field && field.TryGetInt64(out var count) && count >= 0 ? count : null;
    public static long Count(this JsonElement value, string key) => value.ReadCount(key) ?? throw new JsonException();
}
