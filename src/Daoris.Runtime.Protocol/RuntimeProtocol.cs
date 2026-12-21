using System.Collections.Immutable;

namespace Daoris.Runtime.Protocol;

/// <summary>Evidence on a reader's session close. An earlier interruption or unclean run still counts after a retry.
/// A fall-back is a reader on a maker its start asked to avoid, because no ready cast avoided them all.</summary>
public sealed record ReaderCompletion(string? Revision, bool Fallback, int Run = 0, int Turn = 0,
    bool HandedBack = false, bool Interrupted = false, bool Unclean = false, int? Exit = null,
    string? Provider = null, string? Model = null, string? Effort = null, string? Family = null);

/// <summary>The vocabulary shared by the charter and its runtime member.
/// Configuration owns the charter before any runtime can open (notes 39 and 41).</summary>
public static class RuntimeProtocol
{
    public const string Requests = "runtime";
    /// <summary>A start carries the role and the place (`role`, `workspace`, and `repository` or `room`, as configuration's prepare takes them),
    /// the chosen `folder` in Hal's printed form and the brief as its body. An optional cast names `provider`, `model`, `effort` and `account`.
    /// The started reply gives the session's id in `session`.
    /// A request the runtime's group takes and does not serve yet is answered refused, its text the sentence.</summary>
    public const string Start = "session.start@1", Started = "session.started@1", Refused = "runtime.refused@1";
    /// <summary>Why Runtime ends, on its start, a leased session that was running when it stopped: the one failure a restart caused.</summary>
    public const string LeaseEnded = "the folder lease ended at restart";
    public const string Context = "session.context@1", ContextShown = "session.window@1";
    /// <summary>Say carries the words alone. The runtime attributes them to the window's person, a service or a session.</summary>
    public const string Person = "person", ServicePrefix = "service:", SessionPrefix = "session:";
    /// <summary>Each verb names the session as subject. The reply is done or a refusal with a reason.
    /// A competing Start or Resume names the writing session in holder. A Resume waiting for its own tree names it in settling.</summary>
    public const string Say = "session.say@1", Interrupt = "session.interrupt@1", Stop = "session.stop@1", Resume = "session.resume@1",
        CarriedOut = "runtime.done@1";
    /// <summary>The person's hand-over, an empty body: the session's unfinished work goes on, where it is, with the next different cast
    /// its role's `next` allows that can run now. Refused with the reason when none can, and the session goes on as it was.</summary>
    public const string Move = "session.move@1";
    public const string Requested = "session.requested@1", Opened = "session.opened@1", Entered = "context.entry@1",
        RunWaiting = "run.waiting@1", RunOpening = "run.opening@1", RunOpened = "run.opened@1", TurnStarted = "turn.started@1",
        ActIntent = "act.intent@1", ActOutcome = "act.outcome@1", ActCutOff = "act.cutoff@1", TurnEnded = "turn.ended@1", Closed = "session.closed@1", RunClosed = "run.closed@1",
        Became = "session.state@1", Streamed = "session.stream@1", TurnRan = "turn.ran@1";
    public const string Taken = "context.taken@1", Deferred = "context.deferred@1", Used = "turn.usage@1", Filled = "context.fill@1",
        Compacted = "context.compacted@1", Limited = "account.limited@1", Malformed = "run.malformed@1";
    public const string Trimmed = "context.trimmed@1", Unconfirmed = "context.unconfirmed@1";
    public const string AccountUsed = "account.usage@1";
    public const string Reported = "turn.reported@1";
    public const string Moved = "session.moved@1";
    public const string Waiting = "session.waiting@1", ChangeLimit = "session.limit@1", LimitChanged = "session.limit.changed@1";
    /// <summary>A door's service answers its act done.</summary>
    public const string Done = "act.done@1";
    public const string Park = "runtime.park@1", WorkReady = "work.ready@1", Reset = "work.reset@1";
    public const string WorkAsk = "work.ask@1", WorkAnswer = "work.answer@1", WorkInterrupted = "work.interrupted@1", Answered = "session.answered@1";
    public const string QuestionSent = "session.asked@1";

    /// <summary>The request a session's consumer publishes for an act on one of Daoris's doors, by the door's name.</summary>
    public static string Act(string door) => $"act.{door}@1";

    public const string HandBackDoor = "hand_back", AskDoor = "ask", HelperDoor = "helper.start", HandOverDoor = "hand_over";
    public static readonly string HandBack = Act(HandBackDoor);
    public static readonly string Ask = Act(AskDoor);
    public static readonly string HelperStart = Act(HelperDoor);
    /// <summary>An agent's own hand-over of its unfinished work to another cast its role allows (note 41).</summary>
    public static readonly string HandOver = Act(HandOverDoor);

    /// <summary>The runtime's taking group and the kinds a role queue must leave to it.</summary>
    public static ImmutableArray<string> Served { get; } =
        [Start, Resume, Stop, Interrupt, Say, ChangeLimit, Move, Context, "runtime.drain@1", HandBack, Ask, HelperStart, HandOver];

    /// <summary>Broadcasts with a session decoder. A mismatch prevents runtime replay.</summary>
    public static ImmutableArray<string> Facts { get; } = [
        Requested, Opened, Closed, Became, Streamed, QuestionSent, Answered, Waiting, Moved, LimitChanged,
        RunOpening, RunOpened, RunClosed, RunWaiting, Malformed, TurnStarted, TurnRan, Used, TurnEnded, AccountUsed, Limited,
        ActIntent, ActOutcome, ActCutOff, Entered, Taken, Deferred, Unconfirmed, Filled, Compacted, Trimmed, Reported,
    ];

    /// <summary>Only the runtime can publish these notices. About addresses them outside every taking group.</summary>
    public static ImmutableArray<string> DirectNotices { get; } = [Park, WorkReady, Reset];
}
