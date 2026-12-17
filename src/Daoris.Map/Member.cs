using Daoris.Kernel;

namespace Daoris.Map;

public sealed partial class MapService
{
    public const string Scanned = "map.scanned@1", Corrected = "map.corrected@1";
    public const string Query = "act.read_dependencies@1", Correct = "act.correct_dependency@1", Refresh = "act.refresh_dependencies@1";
    public static Service Member { get; } = new("map", [Scanned, Corrected], [Query, Correct, Refresh], []);
}
