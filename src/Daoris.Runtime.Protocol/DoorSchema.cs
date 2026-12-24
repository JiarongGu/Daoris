using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kind = System.Text.Json.JsonValueKind;

namespace Daoris.Configuration;

/// <summary>Keep the provider's schema and its local validator together across a settings read or prepare reply. A schema not checked here
/// may hold any keyword: only that the arguments are an object is checked.</summary>
sealed record DoorSchema
{
    readonly bool check;
    public JsonElement Source { get; }

    // JsonElement equality includes the document that owns it. A door can be read again from a fresh document.
    public bool Equals(DoorSchema? other) => other is not null && Source.GetRawText() == other.Source.GetRawText();
    public override int GetHashCode() => Source.GetRawText().GetHashCode(StringComparison.Ordinal);

    public DoorSchema(JsonElement source, bool check)
    {
        this.check = check;
        // Decode even annotations and enum literals, reject repeated keys and outlive the settings document.
        try
        {
            Source = JsonElement.Parse(JsonSerializer.SerializeToUtf8Bytes(source), new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (InvalidOperationException e) { throw new JsonException("the schema needs valid Unicode", e); }
        if (check) Check(Source, "input");
        else if (Source.ValueKind != Kind.Object) throw new JsonException("input must be a schema object");
        if (!Source.TryGetProperty("type", out var type))
        {
            var input = JsonObject.Create(Source)!;
            input["type"] = "object";
            Source = JsonSerializer.SerializeToElement(input);
        }
        else if (type.ValueKind != Kind.String || !type.ValueEquals("object")) throw new JsonException("a tool takes an object");
    }

    /// <summary>A schema for a hash. The order of an object's keys is immaterial. Arrays keep theirs.</summary>
    internal static object Ordered(JsonElement value) => value.ValueKind switch
    {
        Kind.Object => value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).ToDictionary(p => p.Name, p => Ordered(p.Value)),
        Kind.Array => value.EnumerateArray().Select(Ordered),
        _ => value,
    };

    static void Check(JsonElement schema, string at)
    {
        if (schema.ValueKind != Kind.Object) throw new JsonException($"{at} must be a schema object");
        foreach (var word in schema.EnumerateObject())
        {
            var v = word.Value;
            var path = $"{at}.{word.Name}";
            if (word.Name == "items") { Check(v, path); continue; }
            if (word.Name == "properties" && v.ValueKind == Kind.Object)
            {
                foreach (var p in v.EnumerateObject()) Check(p.Value, $"{path}.{p.Name}");
                continue;
            }
            var valid = word.Name switch
            {
                "type" => v.ValueKind == Kind.String && v.GetString() is "object" or "array" or "string" or "integer" or "number" or "boolean" or "null",
                "properties" => false,
                "required" => v.ValueKind == Kind.Array && v.EnumerateArray().All(e => e.ValueKind == Kind.String)
                    && v.EnumerateArray().Select(e => e.GetString()).Distinct().Count() == v.GetArrayLength(),
                "additionalProperties" => v.ValueKind is Kind.True or Kind.False,
                "enum" => v.ValueKind == Kind.Array && v.GetArrayLength() > 0,
                "minLength" or "maxLength" => v.ValueKind == Kind.Number && Exact.Of(v) is { Sign: >= 0, Integer: true },
                "minimum" or "maximum" => v.ValueKind == Kind.Number,
                "description" => v.ValueKind == Kind.String,
                _ => throw new JsonException($"{path} is not a supported schema keyword"),
            };
            if (!valid) throw new JsonException($"{path} has an invalid value");
        }
    }

    public void Validate(JsonElement arguments)
    {
        if (!check)
        {
            if (arguments.ValueKind != Kind.Object) throw new JsonException("arguments must have type object");
            return;
        }
        // JsonElement defers decoding escaped names and strings until they are read.
        try { Validate(Source, arguments, "arguments"); }
        catch (InvalidOperationException e) { throw new JsonException("the arguments need valid Unicode", e); }
    }

    static void Validate(JsonElement schema, JsonElement value, string at)
    {
        bool Has(string name, out JsonElement rule)
        {
            rule = default;
            return schema.ValueKind == Kind.Object && schema.TryGetProperty(name, out rule);
        }
        var kind = value.ValueKind;
        if (Has("type", out var type) && !(type.GetString() switch
        {
            "object" => kind == Kind.Object, "array" => kind == Kind.Array, "string" => kind == Kind.String,
            "integer" => kind == Kind.Number && Exact.Of(value).Integer, "number" => kind == Kind.Number,
            "boolean" => kind is Kind.True or Kind.False, "null" => kind == Kind.Null, _ => false,
        })) throw new JsonException($"{at} must have type {type}");
        if (Has("enum", out var choices) && !choices.EnumerateArray().Any(e => Equal(e, value)))
            throw new JsonException($"{at} must be one of {choices}");
        if (kind == Kind.Object)
        {
            if (Has("required", out var names))
            {
                var missing = names.EnumerateArray().Select(n => n.GetString()!).Where(n => !value.TryGetProperty(n, out _)).ToArray();
                if (missing.Length != 0) throw new JsonException($"{at} requires {string.Join(", ", missing)}");
            }
            var closed = Has("additionalProperties", out var extra) && !extra.GetBoolean();
            Has("properties", out var fields);
            foreach (var p in value.EnumerateObject())
            {
                var name = p.Name;
                JsonElement field = default;
                if ((fields.ValueKind != Kind.Object || !fields.TryGetProperty(name, out field)) && closed)
                    throw new JsonException($"{at}.{name} is not allowed");
                Validate(field, p.Value, $"{at}.{name}");
            }
        }
        if (kind == Kind.Array)
        {
            Has("items", out var items);
            var i = 0;
            foreach (var item in value.EnumerateArray()) Validate(items, item, $"{at}[{i++}]");
        }
        if (kind is Kind.String or Kind.Number)
        {
            var length = kind == Kind.String;
            var text = length ? value.GetString() : null;
            Has(length ? "minLength" : "minimum", out var min);
            Has(length ? "maxLength" : "maximum", out var max);
            if (min.ValueKind == Kind.Undefined && max.ValueKind == Kind.Undefined) return;
            var n = length ? Exact.Parse(text!.EnumerateRunes().Count().ToString(CultureInfo.InvariantCulture)) : Exact.Of(value);
            var what = length ? $"{at} length" : at;
            if (min.ValueKind == Kind.Number && n.CompareTo(Exact.Of(min)) < 0)
                throw new JsonException($"{what} must be at least {min}");
            if (max.ValueKind == Kind.Number && n.CompareTo(Exact.Of(max)) > 0)
                throw new JsonException($"{what} must be at most {max}");
        }
    }

    static bool Equal(JsonElement a, JsonElement b) => a.ValueKind == b.ValueKind && a.ValueKind switch
    {
        Kind.Number => Exact.Of(a) == Exact.Of(b),
        Kind.Object => a.GetPropertyCount() == b.GetPropertyCount() && a.EnumerateObject().All(p => b.TryGetProperty(p.Name, out var v) && Equal(p.Value, v)),
        Kind.Array => a.GetArrayLength() == b.GetArrayLength() && a.EnumerateArray().Zip(b.EnumerateArray()).All(p => Equal(p.First, p.Second)),
        _ => JsonElement.DeepEquals(a, b),
    };

    // Significant digits and the position of the decimal point relative to their start. Never expand an exponent into zeros.
    readonly record struct Exact(int Sign, BigInteger Point, string Digits)
    {
        public bool Integer => Point >= Digits.Length;
        public static Exact Of(JsonElement value) => Parse(value.GetRawText());
        public static Exact Parse(string text)
        {
            var e = text.AsSpan().IndexOfAny('e', 'E');
            var power = e < 0 ? BigInteger.Zero : BigInteger.Parse(text.AsSpan(e + 1), CultureInfo.InvariantCulture);
            var mantissa = (e < 0 ? text : text[..e]).TrimStart('-');
            var dot = mantissa.IndexOf('.');
            if (dot >= 0) power -= mantissa.Length - dot - 1;
            var digits = mantissa.Replace(".", "").TrimStart('0');
            return digits.Length == 0 ? new(0, 0, "") : new(text[0] == '-' ? -1 : 1, power + digits.Length, digits.TrimEnd('0'));
        }

        public int CompareTo(Exact other) => Sign != other.Sign ? Sign.CompareTo(other.Sign)
            : Sign * (Point != other.Point ? Point.CompareTo(other.Point) : string.CompareOrdinal(Digits, other.Digits));
    }
}
