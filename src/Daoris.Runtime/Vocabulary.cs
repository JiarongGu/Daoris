using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public enum WorkTake { None, Direct, Role, Lost }

public sealed record RunUsage(long MemoryPeak, TimeSpan Processor, TimeSpan Wall);

/// <summary>What a caller asks of a session (note 41).</summary>
public abstract record Verb
{
    public sealed record Say(string Text, string From, string? OperationId = null) : Verb
    {
        public string From { get; } = Entry.RequireSender(From);
        /// <summary>Queue a reply that needs its own turn even on a driver that supports steering.</summary>
        public bool NextTurn { get; init; }
        /// <summary>The seat a root say came through (note 53), beside its author.</summary>
        public string? Seat { get; init; }
    }
    public sealed record Interrupt : Verb;
    public sealed record Stop : Verb;
    public sealed record Resume : Verb;
    /// <summary>The person hands the session's work to the next cast its role allows (note 41).</summary>
    public sealed record Move : Verb;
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
    public sealed record NoSummary(Pressure Pressure, Cast Cast, string Why, int? Run = null) : Input;
    public sealed record Settled(int Run, Do.Close? Request, Report.RunEnded? End = null, int Retries = 0, RunUsage? Usage = null) : Input;
    public sealed record Overdue(SessionFact.TurnEnded Ended) : Input;
    public sealed record FromRun(int Run, object What) : Input;
    internal sealed record LimitDecided(object Cause, MovePlan.Decision Choice, ImmutableArray<LimitStep> Steps = default) : Input;
    public sealed record Retry(int Attempt, int Run) : Input;
    public sealed record Park(int Run, int Turn) : Input
    {
        internal bool Matches(Session s) => s.Parkable && (Run, Turn) == (s.Run, s.Turn);
    }
    public sealed record Wake : Input;
    public sealed record Reset(int Run, int Turn, string Text) : Input;
    public sealed record Offer(string Text, bool? Reserved = null, WorkItem? Work = null) : Input;
    public sealed record Withdrawn(long? Receipt = null, bool BeforeTurn = false) : Input;
    public sealed record Published(ActId Act, Answer Answer, bool Recovery = false) : Input;
    public sealed record Routed(long Question, Message Request) : Input;
    public sealed record Reply(long Question, string End, string Text) : Input;
    public sealed record Returned(ActId Act, SessionFact.Closed Close, long Seq) : Input;
    public sealed record ParentEnded : Input;
}

/// <summary>Ordered effects of a step. The bus effects commit with the facts.</summary>
public abstract record Do
{
    public sealed record Prepare(int Attempt, string Role, Place Place, Cast? Asked, WorkItem? Work) : Do;
    public sealed record Admit : Do;
    public sealed record Open(Pressure? Summary = null, ImmutableArray<EntrySpan> Source = default) : Do;
    public sealed record Turn(int Number, Entry Input) : Do;
    public sealed record Say(int Running, Entry Message) : Do;
    public sealed record Interrupt(int Running) : Do;
    public sealed record Publish(SessionFact.ActIntended Intent, int? Index = null) : Do;
    public sealed record Ask(long Question) : Do;
    public sealed record Send(Input.Routed Route) : Do;
    public sealed record Decide(ActId Act, bool Allow, string? Why) : Do;
    public sealed record Result(ActId Act, ActEnd End, string Text) : Do;
    public sealed record Close(string? Failure = null, bool Unexpected = false) : Do;
    public sealed record Leave : Do;
    public sealed record Notify : Do;
    public sealed record Backoff(int Attempt, int Run) : Do;
    public sealed record Release(bool Drain = false) : Do;
    public sealed record Reserve(Input.Offer Offer) : Do;
    public sealed record GiveBack(bool Pause = false) : Do;
    public sealed record ReturnOffer(DateTimeOffset? Wake) : Do;
    public sealed record Reply(string Kind, string Body = "") : Do;
    public sealed record Answer : Do;
    public sealed record Refuse(string Why, string? Holder = null, bool Settling = false) : Do
    {
        /// <summary>Why a hand-over was refused, for the window to say: `none`, no other cast in the role's next; `unavailable`, none can run now.</summary>
        public string? Move { get; init; }
    }
}
