using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>One reader on the bus, and the one that appends through it (D26): an id the kernel issues from a durable counter, never chosen and never
/// reused, a parent (the consumer that opened it; none for the charter's), and attributes the rules compare (what they mean is their setter's). It lives one
/// run: each open ends every consumer of the last.</summary>
public sealed record Consumer(long Id, long? Parent, Attrs Attrs, DateTimeOffset Started, DateTimeOffset? Ended = null)
{
    // Only Open makes a consumer without a parent. This fact also survives the end of a run.
    internal string Charter => Parent is null ? "true" : "false";
}

/// <summary>What the open hands the kernel (design 53, as seL4 hands its first task the initial capabilities): its members by their attributes, one consumer
/// made for each at every open, their ids in this order; and its rules (firm: no rule change reaches them, and what they allow at a level no stored rule
/// takes away). Who these are is the opener's choice; the kernel names no one.</summary>
public sealed partial record Charter(ImmutableArray<Attrs> Members, ImmutableArray<Condition> Rules)
{
    public IEnumerable<Condition> NumberedRules() =>
        Rules.Select((c, i) => c with { Id = -1 - i, SetBy = null, Origin = "charter" });

    /// <summary>When set, a consumer's value of this attribute binds its request keys for life and passes to its children.</summary>
    public string? RequestScope { get; init; }
    /// <summary>The text attribute to capture from the outermost level carrying it when a request passes the gate.</summary>
    public string? RequestRevision { get; init; }
}

/// <summary>A durable, named reading (D26) of kinds or globs. A taking group sets its limit, lease length and when work starts (D29).
/// A watching group reads without taking. Its cursor is the last read position it passed. A watch from the start keeps that cursor in memory and
/// resets it at each declaration by its sole member. An intercepting group reads what is not on the bus yet and has no cursor (note 100).</summary>
public sealed record Group(string Name, ImmutableArray<string> Kinds, bool Watches, bool FromStart, int Limit, TimeSpan Lease, bool StartAtCommit, long Cursor)
{
    /// <summary>Its members stand between the gate and the bus: each message somebody waits on is theirs to let on, change, refuse or answer first.</summary>
    public bool Intercepts { get; init; }
    /// <summary>The consumer that declared it last, which may be one of an earlier run.</summary>
    public long Declarer { get; init; }
    /// <summary>Whether its members take what is on the bus, which alone makes it a reader a request can wait for.</summary>
    public bool Takes => !Watches && !Intercepts;
    public bool Reads(string kind) => Kinds.Any(k => Glob.Word(k, kind));
}

/// <summary>Where a message waits to be read: a group's reading, by the group's name, or else what is about one consumer.</summary>
public readonly record struct Reading(string? Group, long About = 0);
