using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Views;

public static class Messages
{
    /// <summary>The page and its type generator use this same wire format.</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    static Messages() => Json.MakeReadOnly(populateMissingResolver: true);
}
