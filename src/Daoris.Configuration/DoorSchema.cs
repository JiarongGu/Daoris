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
        // Decode even annotations before accepting the file and keep the schema after the document closes.
        try
        {
            Source = JsonElement.Parse(JsonSerializer.SerializeToUtf8Bytes(source), new JsonDocumentOptions { AllowDuplicateProperties = false });
            schema = JsonSchema.Build(Source, new() { Dialect = Dialect.Draft202012, SchemaRegistry = new() });
            CheckReferences(schema.Root, []);
        }
        catch (Exception e) when (e is JsonSchemaException or RefResolutionException or InvalidOperationException or ArgumentException or FormatException)
        {
            throw new JsonException(e.Message, e);
        }
    }

    // The library permits a missing target to be registered later. Each tool must stand alone.
    static void CheckReferences(JsonSchemaNode node, HashSet<JsonSchemaNode> seen)
    {
        if (!seen.Add(node)) return;
        foreach (var keyword in node.Keywords)
        {
            if (keyword.Handler.Name == "$ref" && keyword.Subschemas.Length == 0)
                throw new JsonException($"cannot resolve $ref {keyword.RawValue} within this door");
            foreach (var child in keyword.Subschemas) CheckReferences(child, seen);
        }
    }

    public void Validate(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object) throw new JsonException("the arguments must be an object");
        EvaluationResults result;
        try { result = schema.Evaluate(arguments, new() { OutputFormat = OutputFormat.List }); }
        catch (RefResolutionException e) { throw new JsonException($"the argument schema cannot resolve a reference: {e.Message}", e); }
        if (result.IsValid) return;
        var reasons = (result.Details ?? []).Prepend(result).Where(r => !r.IsValid && r.Errors != null)
            .SelectMany(r => r.Errors!.Values.Select(why => $"{r.InstanceLocation} {why}".TrimStart()));
        throw new JsonException($"the arguments do not match the schema: {string.Join(", ", reasons)}");
    }
}
