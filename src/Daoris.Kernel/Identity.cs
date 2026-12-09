using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>The box every principal has without being bound: `principal/&lt;id&gt;`.</summary>
public static class Boxes
{
    public static string Of(long id) => $"principal/{id}";

    /// <summary>The principal whose box it is, written exactly as <see cref="Of"/> writes it (no other spelling of the same number).</summary>
    public static long? IdOf(string box) =>
        box.StartsWith("principal/", StringComparison.Ordinal) && long.TryParse(box[10..], out var id) && box == Of(id) ? id : null;
}

/// <summary>Who acts: whoever sends through a seat, a durable row the kernel mints, with no logic of its own (only rules decide), and attributes the rules
/// compare (what they mean is their setter's). A named one is the same principal across runs; an unnamed one lives one run of the kernel and is ended at the next
/// open (rebuild 1's epoch rule). Every principal but the charter's was started by another, which is its parent.</summary>
public sealed record Principal(long Id, long? Parent, long? StartedBy, string? Name, Attrs Attrs, DateTimeOffset Started, DateTimeOffset? Ended = null);

/// <summary>What the open hands the kernel (design 53, as seL4 hands its first task the initial capabilities): the principals it ensures by name (live after each
/// open, revived if ended, never ended by a verb), its rules (firm: no rule change reaches them, and what they allow at a level no stored rule takes away),
/// and who is asked where nothing allows (a member's name or an address; none: a deny). Who these are is the opener's choice; the kernel names no one.</summary>
public sealed record Charter(ImmutableArray<Charter.Member> Members, ImmutableArray<Condition> Rules, string? Fallback = null)
{
    public sealed record Member(string Name, Attrs? Attrs = null);
}

/// <summary>What an observer reads: messages whose kind, address and subject match these globs.</summary>
public sealed record Watch(string Kind = "*", string To = "*", string Subject = "*");

/// <summary>A bound name: the principal it is bound to (`principal/&lt;id&gt;`) reads it, and a new binding hands what waits there to the next. A sink is recorded and delivered to no one (an act
/// performed where it was caught: its verdict is the answer); an observer reads, by its filter, every message the gate let through.</summary>
public sealed record Address(string Name, string Holder, bool Sink = false, Watch? Observes = null);
