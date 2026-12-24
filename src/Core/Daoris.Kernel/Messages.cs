namespace Daoris.Kernel;

/// <summary>Everything on the bus is a message (design 52): its kind (`name@version`), which each group that reads it reads unless it is about one consumer,
/// which alone reads it (an answer names none: the kernel makes it about its request's maker, `re` the request); the subject it concerns; the attributes the
/// gate reads, the text search reads and the body the reader reads, which the kernel never parses. The sender is never in it: the kernel stamps it from the
/// handle.</summary>
public sealed record Message(string Kind, string Subject)
{
    /// <summary>The consumer it is about, which alone reads it; none for a broadcast.</summary>
    public long? About { get; init; }
    public Attrs Attrs { get; init; } = Attrs.None;
    /// <summary>What search may find.</summary>
    public string? Text { get; init; }
    public string Body { get; init; } = "";
    /// <summary>The message this one follows from (the request an answer or a notice is about).</summary>
    public long? Re { get; init; }
    /// <summary>A request: it ends once, by its taker's answer, withdrawn, with its maker or the consumer it is about, interrupted, unread where nobody
    /// can take it, or untaken at its deadline, which it must carry.</summary>
    public bool Request { get; init; }
    /// <summary>A request's take-by time: one no one has taken by then ends; one taken outlives it.</summary>
    public DateTimeOffset? Deadline { get; init; }
    /// <summary>A timer: read no earlier than this.</summary>
    public DateTimeOffset? Due { get; init; }
    /// <summary>A record-wide key. A permitted resend returns the first send, even from another consumer or run.</summary>
    public string? Key { get; init; }
}

/// <summary>A message as the record holds it: its sequence (its one id and its place in the one order), its sender as the kernel stamped it from the handle (none
/// where the kernel itself wrote it: a notice or an ask, whose Re names what it follows from), and when.</summary>
public sealed record Stored(long Seq, long? From, DateTimeOffset At, Message Message)
{
    internal bool KeyPending { get; init; } = Message.Key is not null;
    internal Message? Original { get; init; }

    /// <summary>What its sender wrote. An interceptor may have changed that before it was admitted, and Message is then the changed content. Whoever tells a
    /// resend from another message under the same key compares with this. <see cref="IStore.Get"/> brings it.</summary>
    public Message Written => Original ?? Message;
}

/// <summary>Admitted (given its read position, carried out where it is a kernel verb, or accepted: an acknowledgement, an answer), scheduled (a timer, judged
/// again when it fires), held (asked through `gate.ask`), denied, unread (about a consumer that ended, or a request nobody can take),
/// or undone because another member refused the unit.</summary>
public enum Verdict { Admitted, Scheduled, Held, Denied, Unread, Undone }

/// <summary>What a send or an acknowledgement came to: its sequence, its verdict, why where it was not admitted, and what a kernel verb made (a consumer's or a
/// condition's id, or the read position at a watch's reset).</summary>
public sealed record Sent(long Seq, Verdict Verdict, string? Reason = null, long? Made = null);

/// <summary>A message, its position in admission order, the take's unique receipt and its attempt number (D26).
/// Started says whether work started at take. A watch takes nothing, so its receipt is zero and Started and Request are false.
/// Only a request's take has an Ended token. It fires if the take is lost or the request ends without this reader's answer.
/// The reader owns the attachment unless it gives the take back. In a group that starts at commit the reader only borrows it
/// until start or acknowledgement commits. On loss before start the next reader gets it and the stale reader must never dispose it.</summary>
public sealed record Read(Stored Message, long Pos, long Receipt, int Attempt, IDisposable? Attachment, bool Request, CancellationToken Ended, bool Started,
    string? Group = null)
{
    /// <summary>Only a take has the sender with its attributes at this read. A watch or kernel notice has none.</summary>
    public Consumer? Sender { get; internal init; }
    /// <summary>The request's revision at admission, including after a wait or a restart.</summary>
    public string? Revision { get; internal init; }
    /// <summary>The message is not on the bus yet and has no read position. It waits for this reader, an interceptor, to acknowledge it as it is, change it,
    /// refuse it or, where it is a request, answer it. Ended fires if it stops waiting first.</summary>
    public bool Intercepted { get; internal init; }
    /// <summary>Whether this is the one answer that ended the request it names, whoever gave it.</summary>
    public bool IsAnswer { get; internal init; }
    internal DateTimeOffset RenewAt { get; init; }

    /// <summary>Time left to the midpoint of this take's lease, including a resumed take.
    /// If commit or delivery used that much, renew at once.</summary>
    public TimeSpan RenewAfter(DateTimeOffset now) => RenewAt > now ? RenewAt - now : TimeSpan.Zero;
}

/// <summary>What a call came to: its send's seq, and the answer with what its taker attached, or else the kernel's word (a notice's kind; none where a
/// message that is no request went at once) and why where the kernel said; and what a kernel verb made, carried out at once or released by its ask. A call
/// on a message that asks nothing and is scheduled for later (a timer) answers at once, and a later refusal of it is the caller's to read.</summary>
public sealed record Answer(long Seq, Stored? Reply, string? Word, string? Reason, IDisposable? Attachment, long? Made = null)
{
    public Read? Resumed { get; init; }
}

/// <summary>The kernel's own kinds: its verbs (its acts, which it carries out), its notices (about one consumer), its ask and its broadcasts.</summary>
public static class Kinds
{
    public const string ConsumerOpen = "kernel.consumer.open", ConsumerEnd = "kernel.consumer.end", ConsumerAttrs = "kernel.consumer.attrs",
        ConsumerAway = "kernel.consumer.away", ConditionRegister = "kernel.condition.register", ConditionRetire = "kernel.condition.retire", GroupCreate = "kernel.group.create",
        GroupJoin = "kernel.group.join", GroupLeave = "kernel.group.leave", GroupEnd = "kernel.group.end", Withdraw = "kernel.withdraw", TakeResume = "kernel.take.resume";
    public const string RequestRehome = "kernel.request.rehome", WithdrawFor = "kernel.withdraw.for";
    /// <summary>An ask: the kernel's request for a held message, read by a taking group that reads its kind, whose taker acknowledges it with an answer whose
    /// `answer` attribute is `refuse`, `once` or `always`.</summary>
    public const string Ask = "gate.ask", Released = "kernel.released", Refused = "kernel.refused", TimedOut = "kernel.timed_out",
        Ended = "kernel.ended";
    /// <summary>The kernel's word to the maker of a request interrupted by loss of its taker.</summary>
    public const string Interrupted = "kernel.interrupted";
    /// <summary>The kernel's broadcast, the first thing each open writes: where a run began.</summary>
    public const string Opened = "kernel.opened";
    /// <summary>The kernel's broadcast that a consumer ended (`consumer`, `reason`): a service that holds things for consumers lets that one's go. The open's
    /// end of the last run's consumers is marked by <see cref="Opened"/> alone.</summary>
    public const string ConsumerEnded = "kernel.consumer.ended";
    /// <summary>Gate asks and requests carrying watchEnd=true publish their ending in read order.</summary>
    public const string RequestClosed = "kernel.request.closed", RequestLate = "kernel.request.late";

    public static readonly IReadOnlySet<string> Verbs = new HashSet<string>(StringComparer.Ordinal)
        {
            ConsumerOpen, ConsumerEnd, ConsumerAttrs, ConsumerAway, ConditionRegister, ConditionRetire, GroupCreate, GroupJoin, GroupLeave, GroupEnd,
            Withdraw, TakeResume,
        };
}
