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
    /// `from` and `at` open it from a line of another session: it takes that session's lines up to entry `at`, and its role, place and folder
    /// where the start names none (its place only while it stays in that folder). The body is then what the person says next, or with `instead` true what they say instead of that entry.
    /// `from` with `alone` true keeps only where the person came from (note 167): nothing of that session goes along, and the rest is as in any other start.
    /// Any other start that names no folder works in an empty one of its own, which Daoris makes and leaves in place (note 110).
    /// The started reply gives the session's id in `session`.
    /// A request the runtime's group takes and does not serve yet is answered refused, its text the sentence.</summary>
    public const string Start = "session.start@1", Started = "session.started@1", Refused = "runtime.refused@1";
    /// <summary>Why Runtime ends, on its start, a leased session that only reads: the one failure a restart causes.</summary>
    public const string LeaseEnded = "the folder lease ended at restart";
    /// <summary>Why a helper or a leased session stopped where onLimit has it stop: whoever waits on it can tell that from a person's stop.</summary>
    public const string AtLimit = "limited";
    public const string Context = "session.context@1", ContextShown = "session.window@1";
    /// <summary>Say carries the words alone. The runtime attributes them to the window's person, a service or a session.</summary>
    public const string Person = "person", ServicePrefix = "service:", SessionPrefix = "session:";
    /// <summary>Say replies Queued once the session has recorded the words. Re identifies the request.
    /// A turn taking the input and the agent returning a result are separate facts. Other verbs return CarriedOut on success.
    /// A competing Start or Resume names the writing session in holder. A Resume waiting for its own tree names it in settling.</summary>
    public const string Say = "session.say@1", Interrupt = "session.interrupt@1", Stop = "session.stop@1", Resume = "session.resume@1",
        Queued = "session.queued@1", CarriedOut = "runtime.done@1";
    /// <summary>One chat of several (note 152). A start can name `others`, a JSON list of companions and roles, who begin with the same words beside the one it
    /// starts. A say on the conversation a chat began with names in `to` whom of those there it is for, by session, and in `bring` a list like `others` of who joins
    /// with it. Each recipient accepts separately. A refusal can name a subset. Nobody else is told anything until they are next spoken to.</summary>
    public const string OthersAttr = "others", ToAttr = "to", BringAttr = "bring";
    /// <summary>What the runtime puts on the request it makes to itself for each of them. From anyone else these say nothing.</summary>
    internal const string CircleAttr = "circle", RoundAttr = "round", HeardAttr = "heard", OperationAttr = "operation", ThroughAttr = "through";
    /// <summary>What the person does with a message no turn has taken yet, named by its number in `entry`: other words in its place, as the body,
    /// taken back, or put ahead of the others that wait. Refused once an agent has it, since what was read cannot be unread.</summary>
    public const string Revise = "session.revise@1", Unsay = "session.unsay@1", Advance = "session.advance@1", EntryAttr = "entry";
    /// <summary>The files that go with a start's brief or a say's words, of any kind: a JSON list of the files Daoris keeps, each its name, its path
    /// from Daoris's home and its size. The runtime puts them in the session's folder before its agent reads the words (note 103).</summary>
    public const string FilesAttr = "files";
    /// <summary>The session to ask again. Its consumer belongs only to the attempt that answered.</summary>
    public const string AnsweredByAttr = "answeredBy";
    /// <summary>Keeps files the subject session hands on, for someone else to be given: the body lists them by name, each one the session was given or one
    /// in its own folder, which ./ before the path always means. The reply is done with the kept files as its body, one for each name in their order, or
    /// refused naming the one that cannot be kept.</summary>
    public const string Keep = "session.keep@1";
    /// <summary>The person has the session go on, where it is, with another cast, an empty body. Without attrs its unfinished work goes to the next
    /// different cast its role's `next` allows that can run now. With `provider` and `model`, and `effort` and `account` where they are named, it goes on
    /// with that cast, whatever the role names: without an effort by the model's own, without an account on the one bound there, else on one that is ready.
    /// Another effort alone is taken by the open run where its driver can change one (note 199).
    /// Refused with the reason when none can, and the session stays as it was (note 194).</summary>
    public const string Move = "session.move@1";
    /// <summary>The person asks for room in the agent's context now, an empty body. The reply is done once the ask is on record, and
    /// <see cref="CompactEnded"/> tells what came of it. A turn at work ends first. Refused with `compact` naming `nothing` where a resting session
    /// has nothing that could be shortened (note 127).</summary>
    public const string Compact = "session.compact@1";
    public const string Requested = "session.requested@1", Opened = "session.opened@1", Entered = "context.entry@1",
        RunWaiting = "run.waiting@1", RunOpening = "run.opening@1", RunOpened = "run.opened@1", TurnStarted = "turn.started@1",
        ActIntent = "act.intent@1", ActOutcome = "act.outcome@1", ActCutOff = "act.cutoff@1", TurnEnded = "turn.ended@1", Closed = "session.closed@1", RunClosed = "run.closed@1",
        Became = "session.state@1", Streamed = "session.stream@1", TurnRan = "turn.ran@1";
    public const string Taken = "context.taken@1", Deferred = "context.deferred@1", Used = "turn.usage@1", Filled = "context.fill@1",
        Compacted = "context.compacted@1", Limited = "account.limited@1", Malformed = "run.malformed@1";
    public const string Trimmed = "context.trimmed@1", Unconfirmed = "context.unconfirmed@1";
    public const string CompactAsked = "context.compact.asked@1", CompactEnded = "context.compact.ended@1";
    public const string Revised = "context.revised@1", Unsaid = "context.unsaid@1", Advanced = "context.advanced@1";
    public const string AccountUsed = "account.usage@1";
    public const string Reported = "turn.reported@1";
    public const string Moved = "session.moved@1";
    /// <summary>What a conversation opened from another one took along: the lines up to the one it leaves from, as they stood (note 92).</summary>
    public const string Branched = "session.branched@1";
    public const string Waiting = "session.waiting@1", ChangeLimit = "session.limit@1", LimitChanged = "session.limit.changed@1";
    /// <summary>What a door's service says became of an act. A refusal says that nothing of it began. Once it has begun, the service says that
    /// it is done, that it failed and may have done a part, or that no answer came back and it may have taken effect.</summary>
    public const string Done = "act.done@1", ActFailed = "act.failed@1", ActUnknown = "act.unknown@1";
    public const string Park = "runtime.park@1", WorkReady = "work.ready@1", Reset = "work.reset@1";
    public const string WorkAsk = "work.ask@1", WorkAnswer = "work.answer@1", WorkInterrupted = "work.interrupted@1", Answered = "session.answered@1";
    public const string QuestionSent = "session.asked@1";
    /// <summary>A session owed a sign of life and gave none. The runtime says so once and leaves the session as it is (D45).</summary>
    public const string Silent = "session.silent@1";

    /// <summary>The request a session's consumer publishes for an act on one of Daoris's doors, by the door's name.</summary>
    public static string Act(string door) => $"act.{door}@1";

    /// <summary>The address of an entry in another session's record, for whoever is given only the beginning of it.</summary>
    public static string EntryOf(string session, int entry) => $"{SessionPrefix}{session}/{entry}";

    /// <summary>What a session's consumer publishes for an act with the provider's own tools, by its class. Nobody takes it. Being allowed to publish
    /// it is the permission, so a role's rule on the kind is its rule on the class, whichever maker runs.</summary>
    public static string Own(ActClass of) => $"act.own.{of.ToString().ToLowerInvariant()}@1";

    /// <summary>One lesson recorded, its subject the task or the conversation it came from.</summary>
    public const string Learned = "task.learned@1";

    public const string HandBackDoor = "hand_back", AskDoor = "ask", HelperDoor = "helper.start", HandOverDoor = "hand_over", SourceDoor = "read_source";
    public static readonly string HandBack = Act(HandBackDoor);
    public static readonly string Ask = Act(AskDoor);
    public static readonly string HelperStart = Act(HelperDoor);
    /// <summary>An agent's own hand-over of its unfinished work to another cast its role allows (note 41).</summary>
    public static readonly string HandOver = Act(HandOverDoor);
    /// <summary>Reading part of what a session was given only the beginning of (note 177).</summary>
    public static readonly string ReadSource = Act(SourceDoor);

    /// <summary>The runtime's taking group and the kinds a role queue must leave to it.</summary>
    public static ImmutableArray<string> Served { get; } =
        [Start, Resume, Stop, Interrupt, Say, Revise, Unsay, Advance, ChangeLimit, Move, Compact, Keep, Context, "runtime.drain@1", HandBack, Ask, HelperStart, HandOver, ReadSource];

    /// <summary>Broadcasts with a session decoder. A mismatch prevents runtime replay.</summary>
    public static ImmutableArray<string> Facts { get; } = [
        Requested, Opened, Closed, Became, Streamed, QuestionSent, Answered, Waiting, Moved, Branched, LimitChanged,
        RunOpening, RunOpened, RunClosed, RunWaiting, Malformed, TurnStarted, TurnRan, Used, TurnEnded, AccountUsed, Limited,
        ActIntent, ActOutcome, ActCutOff, Entered, Taken, Deferred, Unconfirmed, Revised, Unsaid, Advanced, Filled, Compacted, Trimmed, CompactAsked, CompactEnded, Reported,
        Silent,
    ];

    /// <summary>Only the runtime can publish these notices. About addresses them outside every taking group.</summary>
    public static ImmutableArray<string> DirectNotices { get; } = [Park, WorkReady, Reset];
}
