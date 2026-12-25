using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>The seat a press came through (note 53). Root acts through either with the same authority.</summary>
public enum PressSeat { Desktop, Console }

/// <summary>Compile the host's ordered members into the kernel's charter, with the product's own rules after it, and the queue reservations (note 39).</summary>
public sealed class Services(params Service[] members)
{
    // Identities used by the attribute, continuation and withdrawal rules below.
    public const string Attr = Service.Attr, Config = ConfigurationService.Requests, Runtime = RuntimeProtocol.Requests, Window = "window",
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

    /// <summary>These services and one more, attached after them. The kernel refuses one that claims what is taken (<see cref="Service.After"/>).</summary>
    public Services With(Service member) => new([.. member.After(members)]);

    internal Conditions Firm => field ??= new(Charter.NumberedRules());

    public IReadOnlyDictionary<string, Handle> Attach(Microkernel kernel) =>
        Charter.Members.Zip(kernel.Members).ToDictionary(pair => ((Value.Text)pair.First[Attr]!).V, pair => kernel.Attach(pair.Second));

    // Gate.Read and Core.Previous both supply charter from parentage.
    public Charter Charter { get; } = Charter.Of(members, [
        .. Service.Not(Config).Select(test => new Condition(0, Effect.Deny, new(Kinds.ConsumerAttrs, [test]))),
        .. Service.Not(Runtime).Select(test => new Condition(0, Effect.Deny,
            new(ConfigurationService.Prepare, [new("msg.reuse", Op.Exists), test]))),
        .. Continuation(Effect.Deny, new("consumer.session", Op.Missing), new("msg.previous.session", Op.Missing),
            new("consumer.session", Op.Ne, Other: "msg.previous.session")),
        .. Service.Not(Runtime).Concat([
            new("msg.previous.session", Op.Missing), new("msg.previous.session", Op.Ne, Other: "msg.subject"),
        ]).Select(test => new Condition(0, Effect.Deny, new(Kinds.WithdrawFor, [test]))),
    ]) with { RequestScope = "place", RequestRevision = "revision" };

    internal static IEnumerable<Condition> Continuation(Effect effect, params Test[] tests)
    {
        Test sender = new("consumer.id", Op.Eq, Other: "msg.sender");
        foreach (var (kind, services) in new (string, string[])[] { (Kinds.RequestRehome, [Window, Runtime]), (Kinds.TakeResume, [Runtime]) })
        foreach (var test in tests)
        {
            if (effect == Effect.Allow) yield return new(0, effect, new(kind, [sender, test]));
            // One of these holds unless a service named here goes on with what the same service left.
            else foreach (var other in (Test[][])[
                [new("consumer.charter", Op.Ne, Value.Of("true"))], [new($"consumer.{Attr}", Op.Missing)],
                [.. services.Select(service => new Test($"consumer.{Attr}", Op.Ne, Value.Of(service)))],
                [new("msg.previous.charter", Op.Ne, Value.Of("true"))], [new($"msg.previous.{Attr}", Op.Missing)],
                [new($"consumer.{Attr}", Op.Ne, Other: $"msg.previous.{Attr}")]])
                yield return new(0, effect, new(kind, [sender, test, .. other]));
        }
    }
}
