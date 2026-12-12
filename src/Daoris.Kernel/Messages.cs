namespace Daoris.Kernel;

/// <summary>Everything on the bus is a message (design 52): its kind (`name@version`); the address it is read at or the one consumer it is about, one of
/// them (an answer names neither: the kernel makes it about its request's maker, `re` the request); the subject it concerns; the attributes the gate reads,
/// the text search reads and the body the reader reads, which the kernel never parses. The sender is never in it: the kernel stamps it from the handle.</summary>
public sealed record Message(string Kind, string? To, string Subject)
{
    /// <summary>The consumer it is about, which alone reads it.</summary>
    public long? About { get; init; }
    public Attrs Attrs { get; init; } = Attrs.None;
    /// <summary>What search may find.</summary>
    public string? Text { get; init; }
    public string Body { get; init; } = "";
    /// <summary>The message this one follows from (the request an answer or a notice is about).</summary>
    public long? Re { get; init; }
    /// <summary>A request: it ends once, by its taker's answer, withdrawn, with its sender or the consumer it is about, interrupted, or untaken at its
    /// deadline, which it must carry.</summary>
    public bool Request { get; init; }
    /// <summary>A request's take-by time: one no one has taken by then ends; one taken outlives it.</summary>
    public DateTimeOffset? Deadline { get; init; }
    /// <summary>A timer: read no earlier than this.</summary>
    public DateTimeOffset? Due { get; init; }
    /// <summary>The sender's key for this send: a resend with the same key is the first send, not a second.</summary>
    public string? Key { get; init; }
}

/// <summary>A message as the record holds it: its sequence (its one id and its place in the one order), its sender as the kernel stamped it from the handle (none
/// where the kernel itself wrote it: a notice or an ask, whose Re names what it follows from), and when.</summary>
public sealed record Stored(long Seq, long? From, DateTimeOffset At, Message Message);

/// <summary>Delivered (to where it is read, carried out where it is a kernel verb, or accepted: an acknowledgement, an answer), scheduled (a timer, judged
/// again when it fires), held (asked of its holders), denied, or unread: about a consumer that ended, or to no address there is.</summary>
public enum Verdict { Delivered, Scheduled, Held, Denied, Unread }

/// <summary>What a send or an acknowledgement came to: its sequence, its verdict, why where it was not delivered, and what a kernel verb made (a consumer's
/// or a condition's id; the take's receipt where the sender of an act caught in place holds its sink).</summary>
public sealed record Sent(long Seq, Verdict Verdict, string? Reason = null, long? Made = null);

/// <summary>A message a read took (D26): its receipt, a take id unique to the take, which acknowledging, giving back or renewing names; the how-many-th read
/// of it this is; what its sender attached, the reader's from now on unless it gives the take back; whether it is the take of a request where it waits, the
/// act itself, which only this reader's answer ends (an observer's copy, or anything else, is not); and for such a take, a token that fires when the take
/// ends without this reader's answer (the request withdrawn or its maker ended, the take interrupted, the handle detached or the kernel stopped).</summary>
public sealed record Read(Stored Message, long Receipt, int Attempt, IDisposable? Attachment, bool Request, CancellationToken Ended);

/// <summary>What a call came to: its send's seq, and the answer with what its taker attached, or else the kernel's word (a notice's kind; none where a
/// message that is no request went at once) and why where the kernel said. A call on a message that asks nothing and is scheduled for later (a timer)
/// answers at once, and a later refusal of it is the caller's to read.</summary>
public sealed record Answer(long Seq, Stored? Reply, string? Word, string? Reason, IDisposable? Attachment);

/// <summary>The kernel's own kinds: its verbs (messages to `kernel`), its notices (about one consumer) and its notes (to `record`).</summary>
public static class Kinds
{
    public const string Kernel = "kernel";
    /// <summary>Where a note goes: it reports what already happened, is written and read by observers, and is decided by no rule.</summary>
    public const string Record = "record";
    public const string ConsumerOpen = "kernel.consumer.open", ConsumerEnd = "kernel.consumer.end", ConsumerAttrs = "kernel.consumer.attrs",
        ConditionRegister = "kernel.condition.register", ConditionRetire = "kernel.condition.retire", AddressBind = "kernel.address.bind",
        Withdraw = "kernel.withdraw";
    /// <summary>An ask: a request whose taker acknowledges it with an answer whose `answer` attribute is `refuse`, `once` or `always`.</summary>
    public const string Ask = "kernel.ask", Released = "kernel.released", Refused = "kernel.refused", TimedOut = "kernel.timed_out",
        Ended = "kernel.ended", Interrupted = "kernel.interrupted";
    /// <summary>The kernel's note to `record`, the first thing each open writes: where a run began.</summary>
    public const string Opened = "kernel.opened";
    /// <summary>The kernel's note to `record` that a consumer ended (`consumer`, `reason`): a service that holds things for consumers lets that one's go.
    /// The open's end of the last run's consumers is marked by <see cref="Opened"/> alone.</summary>
    public const string ConsumerEnded = "kernel.consumer.ended";

    public static readonly IReadOnlySet<string> Verbs = new HashSet<string>(StringComparer.Ordinal)
        { ConsumerOpen, ConsumerEnd, ConsumerAttrs, ConditionRegister, ConditionRetire, AddressBind, Withdraw };
}
