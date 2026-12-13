using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>One reader on the bus, and the one that appends through it (D26): an id the kernel issues from a durable counter, never chosen and never
/// reused, a parent (the consumer that opened it; none for the charter's), and attributes the rules compare (what they mean is their setter's). It lives one
/// run: each open ends every consumer of the last.</summary>
public sealed record Consumer(long Id, long? Parent, Attrs Attrs, DateTimeOffset Started, DateTimeOffset? Ended = null);

/// <summary>What the open hands the kernel (design 53, as seL4 hands its first task the initial capabilities): its members by their attributes, one consumer
/// made for each at every open, their ids in this order; and its rules (firm: no rule change reaches them, and what they allow at a level no stored rule
/// takes away). Who these are is the opener's choice; the kernel names no one.</summary>
public sealed record Charter(ImmutableArray<Attrs> Members, ImmutableArray<Condition> Rules);

/// <summary>A durable, named reading its members share (D26): the kinds it reads (each a kind or a glob), and whether it watches (a cursor and nothing more:
/// it never takes) or takes, under its limit (how many of its messages may be taken and not yet acknowledged at once) and its lease length; and its cursor,
/// the last read position it passed. A watch from the start resets its cursor at each declaration. Its members live in memory; it outlives them.</summary>
public sealed record Group(string Name, ImmutableArray<string> Kinds, bool Watches, bool FromStart, int Limit, TimeSpan Lease, long Cursor)
{
    public bool Reads(string kind) => Kinds.Any(k => Glob.Word(k, kind));
}

/// <summary>Where a message waits to be read: a group's reading, by the group's name, or else what is about one consumer.</summary>
public readonly record struct Reading(string? Group, long About = 0);
