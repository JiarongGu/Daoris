using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>One reader on the bus, and the one that appends through it (D26): an id the kernel issues from a durable counter, never chosen and never
/// reused, a parent (the consumer that opened it; none for the charter's), and attributes the rules compare (what they mean is their setter's). It lives one
/// run: each open ends every consumer of the last.</summary>
public sealed record Consumer(long Id, long? Parent, Attrs Attrs, DateTimeOffset Started, DateTimeOffset? Ended = null);

/// <summary>What the open hands the kernel (design 53, as seL4 hands its first task the initial capabilities): its members by their attributes, one consumer
/// made for each at every open, their ids in this order; its rules (firm: no rule change reaches them, and what they allow at a level no stored rule takes
/// away); and the address asked where nothing allows (none: a deny). Who these are is the opener's choice; the kernel names no one.</summary>
public sealed record Charter(ImmutableArray<Attrs> Members, ImmutableArray<Condition> Rules, string? Fallback = null);

/// <summary>What an observer reads: messages whose kind, address and subject match these globs.</summary>
public sealed record Watch(string Kind = "*", string To = "*", string Subject = "*");

/// <summary>A bound name: the consumer it is bound to reads it, and the next one bound reads what waits there. A sink is read by no one: an act sent there is
/// performed where it was caught, taken by the consumer bound to it as it is written, its verdict its permit; an observer reads, by its filter, every message
/// to an address the gate let through.</summary>
public sealed record Address(string Name, long Holder, bool Sink = false, Watch? Observes = null);
