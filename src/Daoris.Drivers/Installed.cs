using Daoris.Driver.Acp;
using Daoris.Driver.Claude;
using Daoris.Driver.Codex;
using Daoris.Driver.Grok;
using Daoris.Extension;
using Daoris.Hal;
using Daoris.Hal.Windows;
using Daoris.Host;
using Daoris.Plugins.Packages;

namespace Daoris.Drivers;

/// <summary>What this build brings, the same for both entry points: the system that finds the home, its drivers and the folders it can
/// read, each an extension like the ones a person installs beside or over it.</summary>
public static class Installed
{
    public static IPlatform Platform { get; } = new WindowsPlatform([Driver.Claude.Launch.GitBash]);

    public static int? Enter(string[] args) => Driver.SignIn.Enter(args,
        Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "daoris-host.exe" : "daoris-host"))
        ?? Platform.Enter(args) ?? AcpTools.Enter(args);

    public static IExtension[] Extensions => [new Codex(), new Claude(), new Grok(), new AcpPrograms(), new PackageDriver()];

    public static HostRuntime Start(Home home) => HostRuntime.Create(home, Extensions, TimeProvider.System);

    // An import names both its homes, and leaves the one a start would open alone.
    static async Task<int> Main(string[] args) =>
        Enter(args) ?? await ConsoleSeat.RunAsync(args, () => Start(args is ["import", ..] ? Home.Resolve(Platform)
            : Home.OpeningAsync(Platform).GetAwaiter().GetResult().Home)).ConfigureAwait(false);
}
