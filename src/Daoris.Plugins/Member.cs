using Daoris.Kernel;

namespace Daoris.Plugins;

public sealed partial class PluginService
{
    public static Service Member { get; } = new("plugins", [], ["act.plugin.*@1"], []);
}
