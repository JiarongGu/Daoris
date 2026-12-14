using System.Text.Json;
using Daoris.Configuration;

namespace Daoris.Runtime;

public sealed record Parent(string Session, ActId Act);

internal sealed record Helper(string Brief, Cast? Cast)
{
    internal static readonly JsonElement Schema = JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new
        {
            brief = new { type = "string" }, provider = new { type = "string" },
            model = new { type = "string" }, effort = new { type = "string" }, account = new { type = "string" },
        },
        required = new[] { "brief" },
        dependentRequired = new { model = new[] { "provider" }, effort = new[] { "provider" }, account = new[] { "provider" } },
        additionalProperties = false,
    });

    internal static Helper Read(string body) => Read(JsonSerializer.Deserialize<JsonElement>(body));

    internal static Helper Read(JsonElement args)
    {
        string? Text(string key) => args.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (args.ValueKind == JsonValueKind.Object && Text("brief") is { } brief)
        {
            if (args.GetPropertyCount() == 1) return new(brief, null);
            var cast = new Cast(Text("provider"), Text("model"), Text("effort"), Text("account"));
            var fields = 2 + (cast.Model is null ? 0 : 1) + (cast.Effort is null ? 0 : 1) + (cast.Account is null ? 0 : 1);
            if (cast.Provider is not null && args.GetPropertyCount() == fields) return new(brief, cast);
        }
        throw new JsonException("helper.start needs a brief and optionally a provider with model, effort and account");
    }
}
