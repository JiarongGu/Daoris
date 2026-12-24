using Daoris.Kernel;

namespace Daoris.Plugins;

public sealed partial class PluginService
{
    /// <summary>What became of an installed plugin (the subject). Without a `connector` it tells how its files were found: `ready`, `changed` since they were
    /// last read, or `failed`. With one it tells of the connector beside a `session`: `running`, `changed`, `stopped` or `failed`. The text is why.</summary>
    public const string State = "plugin.state@1";
    /// <summary>The window's requests, their bodies JSON. A look and an install name a `folder`, an install also the plugin's `id`; a refresh and a removal
    /// name the plugin as their subject. Only a look runs nothing.</summary>
    public const string Look = "plugin.look@1", Install = "plugin.install@1", Refresh = "plugin.refresh@1", Remove = "plugin.remove@1";
    const string Calls = "act.plugin.*@1";
    public static Service Member { get; } = new("plugins", [State], [Calls, Look, Install, Refresh, Remove], []);
}
