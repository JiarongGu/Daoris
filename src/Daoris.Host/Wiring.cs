using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Runtime.Protocol;

namespace Daoris.Host;

/// <summary>The desktop's charter in attachment order. Service tests use the same wiring over stand-ins.</summary>
public static class Wiring
{
    public static Services Core { get; } = Compose();

    public static Services Compose(params Service[] additional) => new([
        new(HalService.Acts, [HalProtocol.ProcEnded, HalProtocol.GroupReached, HalProtocol.LeaseEnded, HalProtocol.WatchEnded],
            [.. HalProtocol.FileActs, .. HalProtocol.ProgramActs, .. HalProtocol.LeaseAndWatchActs], []),
        ConfigurationService.Member,
        new(RuntimeProtocol.Requests, RuntimeProtocol.Facts, RuntimeProtocol.Served, RuntimeProtocol.DirectNotices),
        new(Services.Window, [], [], []),
        .. additional,
    ]);
}
