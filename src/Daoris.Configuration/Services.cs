using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Daoris's own services and the kernel's charter (note 39), fixed and built from no file: its members are the services, each given by its
/// attributes, in this order, and a rule for each lets whatever a consumer holding those attributes sends pass. It names no actor and denies nothing: Daoris
/// guards nothing against itself.</summary>
public static class Services
{
    /// <summary>The attribute a service is given by, and the services in the charter's order: the Hal service, configuration, then the runtime.</summary>
    public const string Attr = "service", Hal = "hal", Config = "config", Runtime = "runtime";

    public static Charter Charter { get; } = Of([Attrs.None.With(Attr, Hal), Attrs.None.With(Attr, Config), Attrs.None.With(Attr, Runtime)]);

    static Charter Of(Attrs[] members) =>
        new([.. members], [.. members.Select(m => new Condition(0, Effect.Allow, new Match("*", [.. m.All.Select(a => new Test($"consumer.{a.Key}", Op.Eq, a.Value))])))]);
}
