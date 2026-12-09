using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>What an attribute holds: a text, a number or a list of texts (Cedar's primitives and sets, flattened). Nothing nested, so every test the gate makes
/// over attributes is linear.</summary>
public abstract record Value
{
    public static Value Of(string text) => new Text(text);
    public static Value Of(double number) => new Number(number);
    public static Value List(params IEnumerable<string> items) => new Texts([.. items]);

    public sealed record Text(string V) : Value;
    public sealed record Number(double V) : Value;

    /// <summary>A list of texts, equal to another with the same items in the same order.</summary>
    public sealed record Texts(ImmutableArray<string> V) : Value
    {
        public bool Equals(Texts? other) => other is not null && V.SequenceEqual(other.V);
        public override int GetHashCode() => V.Aggregate(17, (h, s) => h * 31 + s.GetHashCode(StringComparison.Ordinal));
    }

    internal JsonNode? ToJson() => this switch
    {
        Text t => JsonValue.Create(t.V),
        Number n => JsonValue.Create(n.V),
        Texts l => new JsonArray([.. l.V.Select(s => (JsonNode?)JsonValue.Create(s))]),
        _ => null,
    };

    internal static Value FromJson(JsonNode? node) => node switch
    {
        JsonArray a => new Texts([.. a.Select(x => x?.GetValue<string>() ?? throw new FormatException("a list holds texts"))]),
        JsonValue v when v.GetValueKind() == JsonValueKind.Number =>
            v.TryGetValue<double>(out var n) && double.IsFinite(n) ? new Number(n) : throw new FormatException("a number is finite"),
        JsonValue v => new Text(v.GetValue<string>()),
        _ => throw new FormatException("an attribute's value is a text, a number or a list of texts"),
    };
}

/// <summary>A message's or a principal's attributes: flat names to values, immutable, in name order.</summary>
public sealed class Attrs : IEquatable<Attrs>
{
    public static readonly Attrs None = new(ImmutableSortedDictionary.Create<string, Value>(StringComparer.Ordinal));

    readonly ImmutableSortedDictionary<string, Value> items;

    Attrs(ImmutableSortedDictionary<string, Value> items) => this.items = items;

    public Value? this[string name] => items.TryGetValue(name, out var v) ? v : null;
    public Attrs With(string name, Value value) => new(items.SetItem(name, value));
    public Attrs With(string name, string text) => With(name, Value.Of(text));
    public Attrs With(string name, double number) => With(name, Value.Of(number));
    public IEnumerable<KeyValuePair<string, Value>> All => items;
    public int Count => items.Count;

    public string ToJson()
    {
        var o = new JsonObject();
        foreach (var (name, value) in items) o[name] = value.ToJson();
        return o.ToJsonString();
    }

    public static Attrs FromJson(string json)
    {
        var b = ImmutableSortedDictionary.CreateBuilder<string, Value>(StringComparer.Ordinal);
        foreach (var (name, node) in JsonNode.Parse(json)!.AsObject()) b[name] = Value.FromJson(node);
        return new(b.ToImmutable());
    }

    public bool Equals(Attrs? other) => other is not null && items.Count == other.items.Count
        && items.All(p => other.items.TryGetValue(p.Key, out var v) && v.Equals(p.Value));
    public override bool Equals(object? obj) => Equals(obj as Attrs);
    public override int GetHashCode() => items.Count;
    public override string ToString() => ToJson();
}
