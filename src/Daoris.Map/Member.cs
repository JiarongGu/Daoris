using Daoris.Kernel;

namespace Daoris.Map;

public sealed partial class MapService
{
    public static Service Member { get; } = new("map", [MapProtocol.Scanned, MapProtocol.Corrected], [MapProtocol.Query, MapProtocol.Correct, MapProtocol.Refresh], []);
}
