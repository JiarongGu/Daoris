using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Plugins;
using Daoris.Records;
using Daoris.Runtime;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>The desktop's charter in attachment order. Service tests use the same wiring over stand-ins.</summary>
public static class Wiring
{
    public static Services Core { get; } = Compose();

    public static Services Compose(params Service[] additional) => new([
        HalService.Member, ConfigurationService.Member, RuntimeService.Member, WindowAsks.Member, AdmissionService.Member,
        CopiesService.Member, WorkService.Member, DeliveryService.Member, RecordService.Member, PluginService.Member, MapService.Member, .. additional,
    ]);
}
