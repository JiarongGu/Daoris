using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Daoris's own services and the kernel's charter (note 39), fixed and built from no file: its members are the services, each given by its
/// attributes, in this order. Only configuration replaces consumer attributes.</summary>
public static class Services
{
    /// <summary>The attribute a service is given by, and the services in the charter's order.</summary>
    public const string Attr = "service", Hal = "hal", Config = "config", Runtime = "runtime", Window = "window";

    public static Charter Charter { get; } = Of([Hal, Config, Runtime, Window]);

    static Charter Of(string[] services) => new([.. services.Select(name => Attrs.None.With(Attr, name))], [
        .. services.Select(name => new Condition(0, Effect.Allow, new Match("*", [new Test($"consumer.{Attr}", Op.Eq, Value.Of(name))]))),
        new(0, Effect.Deny, new(Kinds.ConsumerAttrs, [new($"consumer.{Attr}", Op.Ne, Value.Of(Config))])),
        .. NotRuntime("consumer").Select(test => new Condition(0, Effect.Deny,
            new(ConfigurationService.Prepare, [new("msg.reuse", Op.Exists), test]))),
        .. Continuation(Effect.Deny, new("consumer.session", Op.Missing), new("msg.previous.session", Op.Missing),
            new("consumer.session", Op.Ne, Other: "msg.previous.session")),
        new(0, Effect.Allow, new(Kinds.Withdraw, [])),   // A sender can withdraw only its own waits, even when stopping.
        .. NotRuntime("consumer").Concat([
            new("msg.previous.session", Op.Missing), new("msg.previous.session", Op.Ne, Other: "msg.subject"),
        ]).Select(test => new Condition(0, Effect.Deny, new(Kinds.WithdrawFor, [test]))),
    ]);

    static Test[] NotRuntime(string who) => [new($"{who}.{Attr}", Op.Missing), new($"{who}.{Attr}", Op.Ne, Value.Of(Runtime))];

    internal static IEnumerable<Condition> Continuation(Effect effect, params Test[] tests)
    {
        foreach (var test in tests)
        {
            Test sender = new("consumer.id", Op.Eq, Other: "msg.sender");
            yield return new(0, effect, new(Kinds.RequestRehome, [sender, test]));
            if (effect == Effect.Allow) yield return new(0, effect, new(Kinds.TakeResume, [sender, test]));
            else foreach (var other in NotRuntime("consumer").Concat(NotRuntime("msg.previous")))
                yield return new(0, effect, new(Kinds.TakeResume, [sender, test, other]));
        }
    }
}
