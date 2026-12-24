using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Extension;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Plugins;
using Daoris.Records;
using Daoris.Runtime;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>Both seats' charter in attachment order. Service tests use the same wiring over stand-ins. A start adds the services
/// its extensions bring with <see cref="Services.With"/>.</summary>
public static class Wiring
{
    public static Services Core { get; } = new(
        HalService.Member, ConfigurationService.Member, RuntimeService.Member, WindowAsks.Member, AdmissionService.Member,
        CopiesService.Member, Team.Member, DeliveryService.Member, RecordService.Member, PluginService.Member, MapService.Member,
        ExtensionProtocol.Member);
}
