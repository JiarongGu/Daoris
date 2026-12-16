using System.Text.Json;
using Json.Schema;

namespace Daoris.Configuration;

/// <summary>Keep the provider's schema and its local validator together across a settings read or prepare reply.</summary>
sealed class DoorSchema
{
    public JsonElement Source { get; }
    readonly JsonSchema schema;

    public DoorSchema(JsonElement source)
    {
        if (source.ValueKind != JsonValueKind.Object || source.TryGetProperty("type", out var type)
            && (type.ValueKind != JsonValueKind.String || !type.ValueEquals("object")))
            throw new JsonException("a tool takes an object");
        // Own the element after the settings document closes. A door resolves its own references only.
        Source = JsonElement.Parse(source.GetRawText(), new JsonDocumentOptions { AllowDuplicateProperties = false });
        try { schema = JsonSchema.Build(Source, new() { Dialect = Dialect.Draft202012, SchemaRegistry = new() }); }
        catch (Exception e) when (e is JsonSchemaException or InvalidOperationException or ArgumentException or FormatException)
        {
            throw new JsonException(e.Message, e);
        }
    }

    public void Validate(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object) throw new JsonException("the arguments must be an object");
        var result = schema.Evaluate(arguments, new() { OutputFormat = OutputFormat.List });
        if (result.IsValid) return;
        var reasons = (result.Details ?? []).Prepend(result).Where(r => !r.IsValid && r.Errors != null)
            .SelectMany(r => r.Errors!.Select(e => $"{r.InstanceLocation} {e.Key}: {e.Value}"));
        throw new JsonException($"the arguments do not match the schema: {string.Join(", ", reasons)}");
    }
}
