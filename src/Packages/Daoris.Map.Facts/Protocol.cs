using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Map;

/// <summary>What the record calls the Map's facts, and the requests it answers. The inner layers' wiring tests link this file on its own.</summary>
public static class MapProtocol
{
    /// <summary>What was read of some repositories, each whole, and one correction of a dependency.</summary>
    public const string Scanned = "map.scanned@1", Corrected = "map.corrected@1";
    /// <summary>What an agent, a person or a service asks for. The gate judges each for whoever asks.</summary>
    public const string Query = "act.read_dependencies@1", Correct = "act.correct_dependency@1", Refresh = "act.refresh_dependencies@1";

    /// <summary>How the facts and the answers are written.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
}
