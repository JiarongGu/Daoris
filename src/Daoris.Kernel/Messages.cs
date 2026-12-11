using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>Everything on the bus is a message (design 52): its kind (`name@version`), the address it goes to and the subject it is about; the attributes the gate
/// reads, the text search reads and the body the receiver reads, which the kernel never parses. The sender is never in it: the kernel stamps it from the seat.</summary>
public sealed record Message(string Kind, string To, string Subject)
{
    public Attrs Attrs { get; init; } = Attrs.None;
    /// <summary>What search may find; none where the message is confidential.</summary>
    public string? Text { get; init; }
    public string Body { get; init; } = "";
    /// <summary>The open request this answers: its holder alone may answer it, and once.</summary>
    public long? ReplyTo { get; init; }
    /// <summary>The message this one follows from.</summary>
    public long? Cause { get; init; }
    /// <summary>A request: it ends once, by its answer, at its deadline (which it must carry) or when its holder ends.</summary>
    public bool Request { get; init; }
    public DateTimeOffset? Deadline { get; init; }
    /// <summary>A timer: delivered no earlier than this.</summary>
    public DateTimeOffset? NotBefore { get; init; }
    /// <summary>Confidential: the readers (`principal/&lt;id&gt;` or an address) who may receive the body; none where any reader it reaches may.
    /// The scheme is the envelope's, the same for every kind of value.</summary>
    public ImmutableArray<string>? Access { get; init; }
    /// <summary>The sender's key for this send: a resend with the same key is the first send, not a second.</summary>
    public string? Key { get; init; }
}

/// <summary>A message as the record holds it: its sequence (its one id and its place in the one order), its sender as the kernel stamped it from the seat (none
/// where the kernel itself wrote it: a notice or an ask, which points at its Cause), and when.</summary>
public sealed record Stored(long Seq, long? From, DateTimeOffset At, Message Message);

/// <summary>Delivered (to its readers, or carried out where it is a kernel verb), scheduled (a timer, judged again when it fires), held (asked of its holders),
/// denied, or sent to no address there is.</summary>
public enum Verdict { Delivered, Scheduled, Held, Denied, NoAddress }

/// <summary>What a send came to: its sequence, its verdict, why where it was not delivered, and what a kernel verb made (a principal's or a condition's id).</summary>
public sealed record Sent(long Seq, Verdict Verdict, string? Reason = null, long? Made = null);

/// <summary>A message handed to a reader, and the how-many-th time it is handed to it.</summary>
public sealed record Delivery(string Reader, Stored Message, int Attempt);

/// <summary>What a call came to: its send's seq, and the reply with what its sender attached, or else the kernel's word (a notice's kind; none where a
/// message that is no request went at once) and why where the kernel said. A call on a message that asks nothing and is scheduled for later (a timer) answers at once,
/// and a later refusal of it reaches the inbox.</summary>
public sealed record Answer(long Seq, Stored? Reply, string? Word, string? Reason, IDisposable? Attachment);

/// <summary>A request its reader took: what its sender attached, the reader's from now on, and a token that fires when the request ends without this
/// reader's answer, the reader's seat leaves, its principal ends or the kernel stops.</summary>
public sealed record Taken(Stored Request, IDisposable? Attachment, CancellationToken Ended);

/// <summary>The kernel's own kinds: its verbs (sent to `kernel`) and its notices (sent by it).</summary>
public static class Kinds
{
    public const string Kernel = "kernel";
    /// <summary>Where a note goes: it reports what already happened, is written and read by observers, and is decided by no rule.</summary>
    public const string Record = "record";
    public const string PrincipalCreate = "kernel.principal.create", PrincipalEnd = "kernel.principal.end", PrincipalAttrs = "kernel.principal.attrs",
        ConditionRegister = "kernel.condition.register", ConditionRetire = "kernel.condition.retire", AddressBind = "kernel.address.bind",
        Cancel = "kernel.cancel";
    /// <summary>An answer to an ask: to `kernel`, replying to the ask, its `answer` attribute `refuse`, `once` or `always`.</summary>
    public const string Answer = "kernel.answer";
    public const string Ask = "kernel.ask", Released = "kernel.released", Refused = "kernel.refused", TimedOut = "kernel.timed_out",
        Ended = "kernel.ended", Interrupted = "kernel.interrupted";

    public static readonly IReadOnlySet<string> Verbs = new HashSet<string>(StringComparer.Ordinal)
        { PrincipalCreate, PrincipalEnd, PrincipalAttrs, ConditionRegister, ConditionRetire, AddressBind, Cancel };
}
