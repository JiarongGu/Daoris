using Daoris.Driver.Claude;
using Daoris.Driver.Codex;
using Daoris.Driver.Grok;
using Daoris.Hal;
using Daoris.Hal.Windows;
using Daoris.Host;
using Daoris.Runtime;

namespace Daoris.Drivers;

/// <summary>Both entry points use this build's drivers.</summary>
public static class Installed
{
    public static IPlatform Platform { get; } = new WindowsPlatform();

    public static IDriver[] Models(TimeProvider clock) => [new CodexDriver([], clock), new ClaudeDriver("", [], clock), new GrokDriver(clock)];

    public static HostRuntime Start(Home home) =>
        HostRuntime.Create(home, Models(TimeProvider.System), TimeProvider.System);

    static Task<int> Main(string[] args) => ConsoleSeat.RunAsync(args, () => Start(Home.Resolve(Platform)));
}
