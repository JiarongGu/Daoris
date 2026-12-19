using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>The seat a press came through (note 53). Root acts through either with the same authority.</summary>
public enum PressSeat { Desktop, Console }

/// <summary>Compile the host's ordered members into the kernel's charter and the queue reservations (note 39).</summary>
public sealed class Services(params Service[] members)
{
    // Identities used by the attribute, continuation and withdrawal rules below.
    public const string Attr = "service", Config = ConfigurationService.Requests, Runtime = RuntimeProtocol.Requests, Window = "window",
        SeatAttr = "seat";

    /// <summary>The attributed input stamp shared by messages, notes and corrections.</summary>
    public static string From(Consumer sender)
    {
        if (sender.Parent is null && sender.Attrs[Attr] is Value.Text service)
            return service.V == Window ? RuntimeProtocol.Person : RuntimeProtocol.ServicePrefix + service.V;
        return sender.Attrs["session"] is Value.Text { V.Length: > 0 } session ? RuntimeProtocol.SessionPrefix + session.V
            : FormattableString.Invariant($"consumer:{sender.Id}");
    }

    /// <summary>The seat a root window-service request came through (note 53), or null. The host names it from its
    /// channel. Any other sender's attribute, or a value naming no seat, claims nothing.</summary>
    public static string? Seat(Read read) => read.Sender is { Parent: null } sender && sender.Attrs[Attr] is Value.Text { V: Window }
        && read.Message.Message.Attrs[SeatAttr] is Value.Text { V: "desktop" or "console" } seat ? seat.V : null;

    /// <summary>The author stamp and, beside it, the seat, on a fact written for a request.</summary>
    public static Attrs Authored(Attrs attrs, Read read) => Seat(read) is { } seat
        ? attrs.With("author", From(read.Sender!)).With(SeatAttr, seat) : attrs.With("author", From(read.Sender!));

    public static string Name(PressSeat seat) => seat == PressSeat.Console ? "console" : "desktop";

    readonly HashSet<string> direct = [.. members.SelectMany(m => m.Direct)];
    readonly string[] reserved = [
        Kinds.Ask, Kinds.ConsumerEnded, Kinds.Opened, Kinds.RequestClosed, Kinds.RequestLate,
        // A refusal names the first match, even when a module supplied an unordered set.
        .. members.SelectMany(m => m.Publications.Concat(m.Served)).Order(StringComparer.Ordinal),
    ];

    // A direct notice never competes with a group. An exact queue kind also
    // becomes a role question's publication, which the charter reserves.
    internal string? Conflict(string pattern) => direct.Contains(pattern)
        ? pattern : reserved.FirstOrDefault(kind => Glob.Overlap(pattern, kind));

    internal Conditions Firm => field ??= new(Charter.NumberedRules());

    public IReadOnlyDictionary<string, Handle> Attach(Microkernel kernel) =>
        Charter.Members.Zip(kernel.Members).ToDictionary(pair => ((Value.Text)pair.First[Attr]!).V, pair => kernel.Attach(pair.Second));

    public Charter Charter { get; } = new([.. members.Select(m => Attrs.None.With(Attr, m.Name))], [
        .. members.Select(m => new Condition(0, Effect.Allow, new Match("*",
            [new("consumer.charter", Op.Eq, Value.Of("true")), new($"consumer.{Attr}", Op.Eq, Value.Of(m.Name))]))),
        .. from service in members
           from kind in service.Publications.Concat(service.Direct)
           from test in NotService("consumer", service.Name)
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
    ]) { RequestScope = "place", RequestRevision = "revision" };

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
