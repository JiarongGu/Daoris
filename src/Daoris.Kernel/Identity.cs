using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>The box every consumer has without being bound: `consumer/&lt;id&gt;`.</summary>
public static class Boxes
{
    public static string Of(long id) => $"consumer/{id}";

    /// <summary>The consumer whose box it is, written exactly as <see cref="Of"/> writes it (no other spelling of the same number).</summary>
    public static long? IdOf(string box) =>
        box.StartsWith("consumer/", StringComparison.Ordinal) && long.TryParse(box[9..], out var id) && box == Of(id) ? id : null;
}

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

/// <summary>A bound name: the consumer it is bound to (`consumer/&lt;id&gt;`) reads it, and a new binding hands what waits there to the next. A sink is recorded and delivered to no one (an act
/// performed where it was caught: its verdict is the answer); an observer reads, by its filter, every message the gate let through.</summary>
public sealed record Address(string Name, string Holder, bool Sink = false, Watch? Observes = null);
