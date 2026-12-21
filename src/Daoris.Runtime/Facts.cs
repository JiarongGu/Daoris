using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>A full seed, a resume with additions, or a full seed after the driver refused the mark.</summary>
public enum Opening { Cold, Warm, Refused }

public enum InterruptSource { Person, Withdrawal }

/// <summary>Who initiated a run's end. The driver's reason and exit are evidence only.</summary>
public enum RunCause { Death, Lost, Runtime }

public sealed record WorkItem(long Seq, string? Group);

public sealed record AttemptHashes(string ProfileHash, string GivenHash, string Revision);

/// <summary>What the runtime writes about a session (note 41), each a broadcast whose subject is the session's id and whose body is the fact: the kinds the
/// window watches and the runtime folds into its table.</summary>
public abstract record SessionFact(string Session)
{
    /// <summary>What the start asked, committed with its answer so the first prepare can be made after a restart.</summary>
    public sealed record Requested(string Session, string Role, Place Place, [property: JsonRequired] string Folder,
        string Brief, Cast? Asked, Parent? Parent = null, ImmutableArray<LimitStep>? OnLimit = null) : SessionFact(Session)
    {
        public ImmutableArray<Lesson> Lessons { get; init; } = [];
        /// <summary>Work's copy id. A stop ends access. Only a writer quietly waiting for input keeps it across kernel restarts.</summary>
        public string? Lease { get; init; }
        /// <summary>The writer whose accepted handover continues in this replacement session.</summary>
        public string? Previous { get; init; }
        public string? FolderIdentity { get; init; }
        public string? Task { get; init; }
        public bool ReadOnly { get; init; }
        public ImmutableArray<string> ReaderDoors { get; init; } = [];
        /// <summary>Doors a reader keeps where its role offers them, and goes on without where it does not.</summary>
        public ImmutableArray<string> ReaderMay { get; init; } = [];
        /// <summary>The sessions whose makers a reader avoids, in order: the family of the model each last ran (D35).</summary>
        public ImmutableArray<string> Avoid { get; init; } = [];
    }
    /// <summary>The session opened at an attempt, with the consumer configuration or its parent opened for it.</summary>
    public sealed record Opened(string Session, int Attempt, string Role, Place Place, Cast? Asked, long Consumer, bool Serves = false) : SessionFact(Session)
    {
        public AttemptHashes? Hashes { get; init; }
        public Cast? Resolved { get; init; }
        public bool Fallback { get; init; }
        /// <summary>The role's reviseOnce as this attempt resolved it: Work lets the session that ran take a read fix back once.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ReviseOnce { get; init; }
    }
    /// <summary>A mid-turn message names the turn it was offered to.</summary>
    public sealed record Entered(string Session, Entry Entry, int? Turn = null, WorkItem? Work = null) : SessionFact(Session);
    public abstract record SteerReceipt(string Session, int Entry) : SessionFact(Session)
    {
        internal OfferOutcome Outcome => this is Taken ? OfferOutcome.Taken : OfferOutcome.Deferred;
    }
    public sealed record Taken(string Session, int Entry) : SteerReceipt(Session, Entry);
    /// <summary>A message offered mid-turn that the driver could not deliver. Its entry number stays the same.</summary>
    public sealed record Deferred(string Session, int Entry) : SteerReceipt(Session, Entry);
    public sealed record Unconfirmed(string Session, int Entry) : SessionFact(Session);
    /// <summary>The group to end even if the start's answer or the driver's Ready never arrives.</summary>
    public sealed record RunOpening(string Session, int Run, int Attempt, string Launch) : SessionFact(Session);
    public sealed record RunOpened(string Session, int Run, Cast Cast, string? Mark, Opening How, Seeding Seeding,
        ImmutableArray<EntrySpan> Window, int? Limit, long Fill) : SessionFact(Session)
    {
        public ImmutableArray<EntrySpan> Sent { get; init; } = Window;
        public bool Seeded { get; init; }
        public bool Pinned { get; init; }
        public string? AccountId { get; init; }
        public string? IdFor(string? account) => account == Cast.Account ? AccountId : null;
        public string? Tree { get; init; }
        public int? Next { get; init; }
        public Pressure? Summary { get; init; }
        public string Provider => Cast.Provider!;
    }
    /// <summary>A turn of the run started, its input the entry of that number.</summary>
    public sealed record TurnStarted(string Session, int Run, int Turn, int Input) : SessionFact(Session);
    public sealed record Reported(string Session, int Run, int Turn, IReadOnlyList<PlanStep>? Steps = null,
        string? Patch = null) : SessionFact(Session);
    public sealed record TurnRan(string Session, int Run, int Turn, Report.Ran Ran) : SessionFact(Session)
    {
        // Replay has the observation, without the driver's card.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool FullTier { get; init; }
    }
    public sealed record Used(string Session, int Run, int Turn, Report.Usage Usage) : SessionFact(Session);
    public sealed record AccountUsed(string Session, int Run, string? Account, Report.Quota Quota) : SessionFact(Session);
    public sealed record Filled(string Session, int Run, Report.Fill Live) : SessionFact(Session);
    public sealed record Compacted(string Session, int Run, int Turn) : SessionFact(Session);
    public sealed record Trimmed(string Session, int? Run, int Turn, string Step, Pressure Why, ImmutableArray<EntrySpan> Dropped,
        int? Head = null, Cast? Cast = null, Report.Ran? Ran = null, string? Failed = null) : SessionFact(Session);
    public sealed record Limited(string Session, int Run, string? Account, DateTimeOffset? Resets) : SessionFact(Session);
    public sealed record Waiting(string Session, string? Account, DateTimeOffset? Until, bool Probe, int Attempt, DateTimeOffset Next) : SessionFact(Session)
    {
        public string? AccountId { get; init; }
        /// <summary>The provider whose limit we observed, including before this session's first run.</summary>
        public string? Provider { get; init; }
        public string Reason => "limit";
        public Moved? OnReset { get; init; }
    }
    /// <summary>The session's work goes on with another cast at a limit or by the person's or agent's request (note 41).
    /// A hand-over whose new cast could not be prepared goes back to the cast it left, saying why.</summary>
    public sealed record Moved(string Session, Cast From, Cast To, LimitStep Why, bool Pinned, ImmutableArray<string> Except) : SessionFact(Session)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ByPerson { get; init; }
        /// <summary>The agent at work asked for it with hand_over (note 41): neither the person nor a limit.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ByAgent { get; init; }
        public string? Back { get; init; }
    }
    public sealed record LimitChanged(string Session, ImmutableArray<LimitStep> OnLimit) : SessionFact(Session);
    public sealed record Malformed(string Session, int Run, int Turn, string Raw) : SessionFact(Session);
    /// <summary>An act's intent: the act the run proposed, by its own id, of its class, on a door where it is a door's, with its input, and whether Daoris
    /// decides it or only saw it.</summary>
    public sealed record ActIntended(string Session, ActId Act, ActClass Class, string? Door, string Input, Catch Caught)
        : SessionFact(Session)
    {
        public IReadOnlyList<FileLocation>? Files { get; init; }
    }
    /// <summary>An act's outcome: how it ended, and its result, the entry it becomes.</summary>
    public sealed record ActEnded(string Session, ActId Act, ActEnd End, Entry Result, long? Question = null) : SessionFact(Session)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool HandedBack { get; init; }
    }
    public sealed record QuestionSent(string Session, long Question, string Key) : SessionFact(Session);
    public sealed record Answered(string Session, long Question, string End, Entry Input) : SessionFact(Session);
    /// <summary>An act settled without an outcome, with the note it leaves as an entry.</summary>
    public sealed record CutOff(string Session, ActId Act, Entry Note) : SessionFact(Session);
    public sealed record TurnEnded(string Session, int Run, int Turn, Report.Ran? Ran, string Reason) : SessionFact(Session)
    {
        internal bool SuccessfulYield => Reason == "yielded" && Ran is not null && InterruptedBy is null;
        public string? Detail { get; init; }
        public DateTimeOffset? LimitedAt { get; init; }
        public InterruptSource? InterruptedBy { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool QuestionEnded { get; init; }
    }
    /// <summary>The session ended: it handed back its result, or it failed, saying why.</summary>
    public sealed record Closed(string Session, string? Result = null, string? Failed = null, ReaderCompletion? Reader = null) : SessionFact(Session);
    public sealed record RunWaiting(string Session, int Run) : SessionFact(Session);
    public sealed record RunClosed(string Session, int Run, string Reason, [property: JsonRequired] RunCause Cause) : SessionFact(Session)
    {
        // Cause identifies the initiator. A driver can still report a reason
        // during a close the runtime requested, even the same literal text.
        [JsonRequired]
        public bool RuntimeReason { get; init; }
        public int? Exit { get; init; }
        public ImmutableArray<string>? LastLines { get; init; }
    }
    /// <summary>A stop requested by a verb links to the request by Re and keeps its key in the body.
    /// The envelope key belongs to the original request alone.</summary>
    public sealed record Became(string Session, SessionState State, string? Why = null, string? StopKey = null) : SessionFact(Session);
    /// <summary>Live text, kept in the fold until the text completes or the turn ends.</summary>
    public sealed record Streamed(string Session, string Text) : SessionFact(Session);

    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    static readonly Dictionary<Type, string> Kinds = new()
    {
        [typeof(Requested)] = RuntimeProtocol.Requested,
        [typeof(Opened)] = RuntimeProtocol.Opened,
        [typeof(Entered)] = RuntimeProtocol.Entered,
        [typeof(Taken)] = RuntimeProtocol.Taken,
        [typeof(Deferred)] = RuntimeProtocol.Deferred,
        [typeof(Unconfirmed)] = RuntimeProtocol.Unconfirmed,
        [typeof(RunOpening)] = RuntimeProtocol.RunOpening,
        [typeof(RunOpened)] = RuntimeProtocol.RunOpened,
        [typeof(TurnStarted)] = RuntimeProtocol.TurnStarted,
        [typeof(Reported)] = RuntimeProtocol.Reported,
        [typeof(TurnRan)] = RuntimeProtocol.TurnRan,
        [typeof(Used)] = RuntimeProtocol.Used,
        [typeof(AccountUsed)] = RuntimeProtocol.AccountUsed,
        [typeof(Filled)] = RuntimeProtocol.Filled,
        [typeof(Compacted)] = RuntimeProtocol.Compacted,
        [typeof(Trimmed)] = RuntimeProtocol.Trimmed,
        [typeof(Limited)] = RuntimeProtocol.Limited,
        [typeof(Waiting)] = RuntimeProtocol.Waiting,
        [typeof(Moved)] = RuntimeProtocol.Moved,
        [typeof(LimitChanged)] = RuntimeProtocol.LimitChanged,
        [typeof(Malformed)] = RuntimeProtocol.Malformed,
        [typeof(ActIntended)] = RuntimeProtocol.ActIntent,
        [typeof(ActEnded)] = RuntimeProtocol.ActOutcome,
        [typeof(QuestionSent)] = RuntimeProtocol.QuestionSent,
        [typeof(Answered)] = RuntimeProtocol.Answered,
        [typeof(CutOff)] = RuntimeProtocol.ActCutOff,
        [typeof(TurnEnded)] = RuntimeProtocol.TurnEnded,
        [typeof(Closed)] = RuntimeProtocol.Closed,
        [typeof(RunWaiting)] = RuntimeProtocol.RunWaiting,
        [typeof(RunClosed)] = RuntimeProtocol.RunClosed,
        [typeof(Became)] = RuntimeProtocol.Became,
        [typeof(Streamed)] = RuntimeProtocol.Streamed,
    };

    static readonly Dictionary<string, Type> Kept = Kinds.ToDictionary(k => k.Value, k => k.Key);

    static SessionFact()
    {
        if (!Kept.Keys.ToHashSet().SetEquals(RuntimeProtocol.Facts))
            throw new InvalidOperationException("The charter and the session decoders disagree on runtime facts.");
    }

    public static IEnumerable<string> Watched => Kept.Keys;

    public static SessionFact Read(Message m) => ((SessionFact)JsonSerializer.Deserialize(m.Body, Kept[m.Kind], Wire)!) with { Re = m.Re };

    [JsonIgnore]
    public string Kind => Kinds[GetType()];

    [JsonIgnore]
    internal long? Re { get; init; }

    public Message ToMessage() => new(Kind, Session) { Re = Re, Body = JsonSerializer.Serialize(this, GetType(), Wire) };
}
