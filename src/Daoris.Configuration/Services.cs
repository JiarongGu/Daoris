using Daoris.Kernel;
using Protocol = Daoris.Hal.Protocol.HalProtocol;

namespace Daoris.Configuration;

/// <summary>Daoris's own services and the kernel's charter (note 39), fixed and built from no file: its members are the services, each given by its
/// attributes, in this order. Only configuration replaces consumer attributes.</summary>
public static class Services
{
    /// <summary>The attribute a service is given by, and the services in the charter's order.</summary>
    public const string Attr = "service", Hal = "hal", Config = "config", Runtime = "runtime", Window = "window";

    // The charter owns the wire names. A caller may ask a service to do work,
    // but only the service publishes its facts, notices and private requests.
    static readonly Dictionary<string, string[]> Publications = new()
    {
        [Config] = [ConfigurationService.Ask, ConfigurationService.Loaded, ConfigurationService.Changed, ConfigurationService.Rejected],
        [Hal] = [Protocol.ProcEnded, Protocol.GroupReached, Protocol.LeaseEnded, Protocol.WatchEnded],
        [Runtime] = [
            "session.requested@1", "session.opened@1", "session.closed@1", "session.state@1", "session.stream@1",
            "session.asked@1", "session.answered@1", "session.waiting@1", "session.moved@1", "session.limit.changed@1",
            "run.opening@1", "run.opened@1", "run.closed@1", "run.waiting@1", "run.malformed@1",
            "turn.started@1", "turn.ran@1", "turn.usage@1", "turn.ended@1", "account.usage@1", "account.limited@1",
            "act.intent@1", "act.outcome@1", "act.cutoff@1", "context.entry@1", "context.taken@1", "context.deferred@1",
            "context.fill@1", "context.compacted@1", "context.trimmed@1", "runtime.park@1", "work.ready@1", "work.reset@1",
        ],
    };

    static readonly string[] Reserved = [
        .. Publications.Values.SelectMany(kinds => kinds), Kinds.Ask, Kinds.ConsumerEnded, Kinds.Opened,
        ConfigurationService.Prepare, ConfigurationService.Release, ConfigurationService.Write, ConfigurationService.Explain,
        Protocol.Stat, Protocol.Write, Protocol.Folder, Protocol.Move, Protocol.Delete, Protocol.OpenGroup, Protocol.CapGroup,
        Protocol.StopGroup, Protocol.KillGroup, Protocol.EndGroup, Protocol.Start, Protocol.StopTree, Protocol.KillTree,
        Protocol.Environment, Protocol.OpenLease, Protocol.OpenWatch, "session.start@1", "session.resume@1", "session.stop@1", "session.interrupt@1",
        "session.say@1", "session.limit@1", "session.move@1", "session.context@1", "runtime.drain@1",
        "act.hand_back@1", "act.ask@1", "act.helper.start@1",
    ];

    internal static string? Conflict(string pattern) => Reserved.FirstOrDefault(kind => Glob.Word(pattern, kind));

    public static Charter Charter { get; } = Of([Hal, Config, Runtime, Window]);

    static Charter Of(string[] services) => new([.. services.Select(name => Attrs.None.With(Attr, name))], [
        .. services.Select(name => new Condition(0, Effect.Allow, new Match("*",
            [new("consumer.charter", Op.Eq, Value.Of("true")), new($"consumer.{Attr}", Op.Eq, Value.Of(name))]))),
        .. from service in Publications
           from kind in service.Value
           from test in NotService("consumer", service.Key)
           select new Condition(0, Effect.Deny, new(kind, [test])),
        .. NotService("consumer", Config).Select(test => new Condition(0, Effect.Deny, new(Kinds.ConsumerAttrs, [test]))),
        .. NotService("consumer", Runtime).Select(test => new Condition(0, Effect.Deny,
            new(ConfigurationService.Prepare, [new("msg.reuse", Op.Exists), test]))),
        .. Continuation(Effect.Deny, new("consumer.session", Op.Missing), new("msg.previous.session", Op.Missing),
            new("consumer.session", Op.Ne, Other: "msg.previous.session")),
        new(0, Effect.Allow, new(Kinds.Withdraw, [])),   // A sender can withdraw only its own waits, even when stopping.
        .. NotService("consumer", Runtime).Concat([
            new("msg.previous.session", Op.Missing), new("msg.previous.session", Op.Ne, Other: "msg.subject"),
        ]).Select(test => new Condition(0, Effect.Deny, new(Kinds.WithdrawFor, [test]))),
    ]);

    // Gate.Read and Core.Previous both supply charter from parentage. Service is optional.
    static Test[] NotService(string who, string service) => [
        new($"{who}.charter", Op.Ne, Value.Of("true")),
        new($"{who}.{Attr}", Op.Missing),
        new($"{who}.{Attr}", Op.Ne, Value.Of(service)),
    ];

    internal static IEnumerable<Condition> Continuation(Effect effect, params Test[] tests)
    {
        Test sender = new("consumer.id", Op.Eq, Other: "msg.sender");
        foreach (var (kind, service) in new[] { (Kinds.RequestRehome, Window), (Kinds.TakeResume, Runtime) })
        foreach (var test in tests)
        {
            if (effect == Effect.Allow) yield return new(0, effect, new(kind, [sender, test]));
            else foreach (var other in NotService("consumer", service).Concat(NotService("msg.previous", service)))
                yield return new(0, effect, new(kind, [sender, test, other]));
        }
    }
}
