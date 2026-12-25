using System.Collections.Immutable;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public enum WorkTake { None, Direct, Role, Lost }

/// <summary>Whether a run took another effort. Unknown where it gave no clear answer.</summary>
public enum Adjustment { Taken, Unsupported, Refused, Unknown }

/// <summary>What a caller asks of a session (note 41).</summary>
public abstract record Verb
{
    public sealed record Say(string Text, string From, string? OperationId = null) : Verb
    {
        public string From { get; } = Entry.RequireSender(From);
        /// <summary>Queue a reply that needs its own turn even on a driver that supports steering.</summary>
        public bool NextTurn { get; init; }
        internal bool Notice { get; init; }
        /// <summary>The seat a root say came through (note 53), beside its author.</summary>
        public string? Seat { get; init; }
        /// <summary>Whose words a service passes on, where they are not its own.</summary>
        public string? Author { get; init; }
        public IReadOnlyList<KeptFile>? Files { get; init; }
        /// <summary>The guidance in effect here now, where the agent was last given another.</summary>
        public IReadOnlyList<Lesson>? Lessons { get; init; }
        /// <summary>What the words bring along of a chat of several (note 152).</summary>
        public long? Round { get; init; }
        public Heard? Heard { get; init; }
    }
    /// <summary>What the person does with a message of theirs that no turn has taken yet, by its entry number.</summary>
    public abstract record Queued(int Entry) : Verb;
    /// <summary>Other words, in the same place.</summary>
    public sealed record Revise(int Entry, string Text) : Queued(Entry);
    /// <summary>Taken back: no agent ever reads it.</summary>
    public sealed record Unsay(int Entry) : Queued(Entry);
    /// <summary>Ahead of the other messages that wait.</summary>
    public sealed record Advance(int Entry) : Queued(Entry);
    public sealed record Interrupt : Verb;
    public sealed record Stop : Verb;
    public sealed record Resume : Verb;
    /// <summary>The person has the session go on with the cast named, or with none named hands its work to the next one its role allows (note 194).</summary>
    public sealed record Move(Cast? To = null) : Verb;
    /// <summary>The person asks for room in the context now, however full it is (note 127).</summary>
    public sealed record Compact : Verb;
    public sealed record ChangeLimit(ImmutableArray<LimitStep> Steps) : Verb;
}

/// <summary>Events the session receives alongside verbs and run reports.</summary>
public abstract record Input
{
    /// <summary>A prepared attempt. <paramref name="Spent"/> is its account's known limit, already passed through onLimit:
    /// the attempt waits for that reset or, with <paramref name="Waits"/> false, stops before admission.</summary>
    public sealed record Prepared(SessionFact.Opened Opened, string? Instructions = null, SessionFact.Waiting? Spent = null, bool Waits = true) : Input;
    public sealed record Unprepared(string Why) : Input;
    public sealed record Admission(int Attempt, bool Given) : Input;
    public sealed record Failed(string Why) : Input;
    /// <summary>Nothing in this start can run the session's cast: its provider has no driver, or none that can keep to its settings.</summary>
    public sealed record Unserved(Unfit Unfit) : Input
    {
        public string Why => Fitness.Said(Unfit);
    }
    /// <summary>An own act the run may not do, whatever the gate would say: one of a class its role does not allow that went ahead unasked, or one a
    /// reading may not do.</summary>
    public sealed record Barred(SessionFact.ActIntended Intent, string Why) : Input;
    /// <summary>An own act the provider's program turned away before it began.</summary>
    public sealed record TurnedAway(SessionFact.ActIntended Intent, string Why, int? Tokens) : Input;
    public sealed record NoSummary(Pressure Pressure, Cast Cast, string Why, int? Run = null) : Input;
    public sealed record Settled(int Run, Do.Close? Request, Report.RunEnded? End = null, int Retries = 0, Cost? Took = null) : Input;
    public sealed record Overdue(SessionFact.TurnEnded Ended) : Input;
    public sealed record FromRun(int Run, object What) : Input;
    internal sealed record LimitDecided(object Cause, MovePlan.Decision Choice, ImmutableArray<LimitStep> Steps = default) : Input
    {
        /// <summary>How long the same cast sits out a passing outage where no other takes the work. None once it has waited often enough.</summary>
        public TimeSpan? Pause { get; init; }
    }
    /// <summary>What came of asking the run that waits for another effort (note 199), with the reason where it did not take it.</summary>
    public sealed record Adjusted(SessionFact.Moved Move, Adjustment Outcome, string? Why = null) : Input;
    /// <summary>A pause is over: after a death without a turn, after an outage with the turn it cost.</summary>
    public sealed record Retry(int Attempt, int Run, int? Turn = null) : Input;
    public sealed record Park(int Run, int Turn) : Input
    {
        internal bool Matches(Session s) => s.Parkable && (Run, Turn) == (s.Run, s.Turn);
    }
    public sealed record Wake : Input;
    public sealed record Reset(int Run, int Turn, string Text) : Input;
    public sealed record Offer(string Text, bool? Reserved = null, WorkItem? Work = null) : Input
    {
        /// <summary>The files that go with it.</summary>
        internal IReadOnlyList<KeptFile>? Files { get; init; }
        /// <summary>The session that asks. Whoever else gave the work is told apart by what the words say.</summary>
        internal string? From { get; init; }
    }
    public sealed record Withdrawn(long? Receipt = null, bool BeforeTurn = false) : Input;
    public sealed record Published(ActId Act, Answer Answer, bool Recovery = false) : Input
    {
        /// <summary>The colleague asked on, whose lines the one the question starts takes along.</summary>
        internal Branch? Past { get; init; }
    }
    public sealed record Routed(long Question, Message Request) : Input;
    /// <summary>Nobody has read the question. It went to an attempt that ended first, as every attempt does when Daoris closes, or it never left.</summary>
    public sealed record Unread(long Question) : Input;
    public sealed record Reply(long Question, string End, string Text) : Input
    {
        /// <summary>The session that answered.</summary>
        internal string? By { get; init; }
        internal IReadOnlyList<KeptFile>? Files { get; init; }
    }
    public sealed record Returned(ActId Act, SessionFact.Closed Close, long Seq) : Input;
    public sealed record ParentEnded : Input;
}

/// <summary>Ordered effects of a step. The bus effects commit with the facts.</summary>
public abstract record Do
{
    public sealed record Prepare(int Attempt, string Role, Place Place, Cast? Asked, WorkItem? Work) : Do
    {
        /// <summary>Another cast takes the work up from a run that may still be at it. That run closes first.</summary>
        public bool TakesOver { get; init; }
    }
    public sealed record Admit : Do;
    public sealed record Open(Pressure? Summary = null, ImmutableArray<EntrySpan> Source = default) : Do;
    public sealed record Turn(int Number, Entry Input) : Do;
    public sealed record Say(int Running, Entry Message) : Do;
    public sealed record Interrupt(int Running) : Do;
    /// <summary>Ask the run that waits to take the effort of this move itself.</summary>
    public sealed record Adjust(SessionFact.Moved Move) : Do;
    public sealed record Publish(SessionFact.ActIntended Intent, int? Index = null) : Do;
    /// <summary>Sends a question. One <paramref name="Later"/> goes after those the kernel has just told to be unread, which were asked before it.</summary>
    public sealed record Ask(long Question, bool Later = false) : Do;
    public sealed record Send(Input.Routed Route) : Do;
    public sealed record Decide(ActId Act, bool Allow, string? Why) : Do;
    public sealed record Result(ActId Act, ActEnd End, string Text) : Do
    {
        /// <summary>The files the service answered with, which the text names.</summary>
        public IReadOnlyList<KeptFile>? Files { get; init; }
    }
    public sealed record Close(string? Failure = null, bool Unexpected = false) : Do
    {
        /// <summary>Why the cast a move went to never opened. Settlement goes back to the cast it left.</summary>
        public string? Unopened { get; init; }
    }
    public sealed record Leave : Do;
    public sealed record Notify : Do;
    public sealed record Backoff(int Attempt, int Run) : Do
    {
        public (int Turn, TimeSpan Pause)? Outage { get; init; }
    }
    public sealed record Release(bool Drain = false) : Do;
    public sealed record Reserve(Input.Offer Offer) : Do;
    public sealed record GiveBack(bool Pause = false) : Do;
    public sealed record ReturnOffer(DateTimeOffset? Wake, bool Busy = false) : Do;
    public sealed record Reply(string Kind, string Body = "") : Do
    {
        internal IReadOnlyList<KeptFile>? Files { get; init; }
    }
    public sealed record Answer : Do;
    public sealed record Refuse(string Why, string? Holder = null, bool Settling = false) : Do
    {
        /// <summary>Why a hand-over was refused, for the window to say: `none`, no other cast in the role's next; `unavailable`, none can run now.</summary>
        public string? Move { get; init; }
        /// <summary>Why a context was left as it is, for the window to say: `nothing`, no part of it could be shorter.</summary>
        public string? Compact { get; init; }
        /// <summary>What a resume found in the way of its cast, for the window to say.</summary>
        public Unfit? Unfit { get; init; }
    }
}
