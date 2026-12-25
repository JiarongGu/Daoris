using System.Collections.Immutable;
using System.Globalization;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

/// <summary>Decides one session transition from the fold, the held verb and one input (note 41).</summary>
public static partial class Machine
{
    public sealed record Step(ImmutableArray<SessionFact> Written, ImmutableArray<Do> Then)
    {
        internal string? Terminal => Written.FirstOrDefault(f => f is SessionFact.Closed or SessionFact.Became { State: Stopped })?.Session;
        /// <summary>The session this ends or leaves waiting because its cast cannot go on, before anyone looked for another that may.</summary>
        internal Session? Stranded { get; init; }
        internal bool StartsWork => Then.Any(a => a is Do.Turn { Input.Kind: Entry.Question });
        internal Do? VerbAnswer => Then.FirstOrDefault(a => a is Do.Answer or Do.Refuse);
        internal bool StartsVerb(object? input) => input is Verb && VerbAnswer is null;
        // Park and reset are scheduled from the same projected state, before the unit commits.
        internal (Session? Park, Session? Reset) Timers(Session before)
        {
            if (Written.IsEmpty) return default;
            var after = After(before);
            var reset = after.Limits.Wait is not null && Written.Any(f => f is SessionFact.Waiting
                || f is SessionFact.Opened && before.LimitWait is not null);
            return (!before.Parkable && after.Parkable ? after : null, reset ? after : null);
        }

        // A start it makes for another session comes with that one's own lines.
        internal Session After(Session s) => Written.Where(f => f.Session == s.Id || f is SessionFact.Requested).Aggregate(s, (at, fact) => Session.Fold(at, fact));

        internal Step Following(long seq) => Written.IsEmpty || seq == 0 ? this : this with { Written = Written.SetItem(0, Written[0] with { Re = seq }) };

        internal Step Resolved(Session s, Do call, Input answer)
        {
            var next = On(After(s), null, answer, attached: true);
            return new([.. Written, .. next.Written], [.. Then.Remove(call), .. next.Then]);
        }
    }

    internal static readonly Step Nothing = new([], []);

    public static Step On(Session? s, Verb? held, object input, bool midTurn = false, bool attached = false, WindowBudget? budget = null,
        bool closing = false, WorkTake take = WorkTake.None, bool opening = false)
    {
        var decision = input as Input.LimitDecided;
        input = decision?.Cause ?? input;
        if (s is null) return input switch
        {
            SessionFact.Requested start => new([start], []),
            Verb => Refused("it names no session of the runtime's"),
            _ => Nothing,
        };
        // Stopped, the asker took its question back itself. It hears that no answer comes.
        if (input is Input.Unread { Question: var back } && s.Questions.TryGetValue(back, out var asked) && asked.Key is not null && asked.SentAt < s.StoppedAt)
            input = new Input.Reply(back, Kernel.Kinds.Interrupted, Question.Gone);
        if (input is Input.Settled proof)
            return FinishTake(s, take, Settlement(s, held, proof, budget, decision?.Choice));
        var owns = opening || s.OwnsRun;
        // A run still opening for the new cast closes first. Settlement then goes back.
        var step = Unopened(held, input) is { } why && Opening(s) is { } move
            ? owns ? new([], [new Do.Close { Unopened = why }]) : GoBack(s, move, why, unfit: (input as Input.Unserved)?.Unfit)
            : Plan(s, held, input, midTurn && !closing, attached, budget, closing, take, decision);
        if (step.Written.LastOrDefault() is SessionFact.Became { State: Stopped } stop)
        {
            var refused = step.Then.Where(a => a is Do.Refuse);
            if (owns) return new([.. step.Written.Remove(stop), stop with { State = Stopping }],
                [.. refused, .. Answered(held is Verb.Interrupt), !closing && s.Resident && s.Turning && input is Verb.Stop ? new Do.Interrupt(s.Turn) : new Do.Close()])
                { Stranded = step.Stranded };
            var ended = FinishStop(s, held, step.Written, Ending(s, stop.Why));
            return FinishTake(s, take, ended with { Then = [.. refused, .. ended.Then], Stranded = step.Stranded });
        }
        // Leave the run and its place in the owner's hands. Only settlement can release
        // them or end the session. A hand-back is reconsidered from its recorded outcome.
        if (owns && step.Then.Any(a => a is Do.Leave or Do.Release or Do.Open or Do.Prepare { TakesOver: true }))
        {
            var terminal = step.Written.OfType<SessionFact.Closed>().FirstOrDefault();
            step = new([.. step.Written.TakeWhile(f => f is not SessionFact.Closed)],
                [.. step.Then.Where(a => a is Do.GiveBack or Do.Reply), new Do.Close(terminal?.Failed)]) { Stranded = step.Stranded };
        }
        return input is Input.Offer or Input.Withdrawn ? step : FinishTake(s, take, step);
    }

    static string? Unopened(Verb? held, object input) => input switch
    {
        Input.Unprepared u when held is not Verb.Resume => u.Why,
        Input.Unserved u => u.Why,
        Input.Failed f => f.Why,
        Input.FromRun { What: Input.Failed f } => f.Why,
        _ => null,
    };

    static Step Plan(Session s, Verb? held, object input, bool midTurn, bool attached, WindowBudget? budget, bool closing, WorkTake take,
        Input.LimitDecided? decision)
    {
        var withdrawn = s.TakenQuestion is not null && take == WorkTake.None;
        if (s.TakenQuestion is not null && take is WorkTake.Lost or WorkTake.None && input is Input.Admission or Input.FromRun { What: SessionFact.RunOpened })
            input = new Input.Withdrawn();
        if (input is Input.Prepared prepared)
        {
            var step = Prepared(s, held, prepared);
            return withdrawn && (s.LimitWait is not null || s.AnswerWaits && s.Listening)
                ? AfterWithdrawal(s, step with { Written = step.Written.Add(LostQuestion(s)) }) : step;
        }

        if (input is Input.FromRun report)
        {
            if (report.Run != s.LogicalRun) return Nothing;
            if (s.Resident && report.What is SessionFact.SteerReceipt receipt)
            {
                if (!s.Offers.TryGetValue(receipt.Entry, out var sent))
                {
                    var kind = receipt is SessionFact.Taken ? nameof(Report.SayTaken) : nameof(Report.SayNotTaken);
                    return Fail(s, held, $"the driver broke its card by reporting {kind} for entry {receipt.Entry} with no offer pending");
                }
                if (!sent.Accepts(receipt.Outcome)) return Nothing;
                // Settlement alone can start more work or hand back during close.
                if (closing) return new([receipt], []);
            }
        }
        return input switch
        {
            Input.Offer offer => Offered(s, offer, take, closing, budget),
            Input.Withdrawn lost => Withdrawn(s, held, lost, take, budget, closing),
            Input.Wake => WakePending(s, closing, budget),
            Input.Park p => !closing && p.Matches(s) ? new([], [new Do.Close()]) : Nothing,
            Input.Reset reset when s.ReadyWait is { } wait && reset.Text == "continue" && (reset.Run, reset.Turn) == (s.Run, s.Turn) =>
                wait.OnReset is { } move ? Move(s, move, [], [], reset: true) : Wake(s, Entry.Reset, reset.Text, budget),
            Input.Reset => Nothing,
            Input.Unprepared u => held is Verb.Resume ? Refused($"it is not prepared: {u.Why}")
                : s.Inactive ? Broken(s, held, $"it is not prepared: {u.Why}")
                : PassOn(s, decision?.Choice, u.Why, [], Kept(s, held, $"it is not prepared: {u.Why}")),
            Verb.Say say when s.SittingOut && !closing => Sooner(s, Asked(s, say, midTurn, attached), budget),
            // It can only tell of a session at rest. A turn at work still adds to the context, and what waits is read first.
            Verb.Compact when Refusal(s, new Verb.Compact()) is null && s.Listening && s.Limits.Wait is null && budget?.HasRoom(s) == false =>
                new([], [new Do.Refuse("nothing in its context can be shortened") { Compact = "nothing" }]),
            Verb verb => Asked(s, verb, midTurn, attached, decision?.Choice, closing),
            Input.FromRun { What: Report.RunEnded } when withdrawn && s.Turning && !s.Summarising => new([], [new Do.Close()]),
            _ when Summary(s, held, input, budget) is { } summary => summary,
            Input.Adjusted answer => Adjusted(s, held, answer, budget),
            Input.Published p => Published(s, held, p, budget).Following(p.Answer.Seq),
            Input.Routed r => s.Inactive || !s.Questions.ContainsKey(r.Question) ? Nothing
                : new([new SessionFact.QuestionSent(s.Id, r.Question, r.Request.Key!) { Re = r.Question }], [new Do.Send(r)]),
            Input.Unread u => s.Inactive || !s.Questions.ContainsKey(u.Question) ? Nothing : new([], [new Do.Ask(u.Question)]),
            Input.Reply r => s.Ended || !s.Questions.ContainsKey(r.Question) ? Nothing :
                Then(s, held, new SessionFact.Answered(s.Id, r.Question, r.End,
                    Next(s, Entry.Answer, Question.Headed(r.Question.ToString(CultureInfo.InvariantCulture), r.By, r.Text)) with { Files = r.Files }) { Re = r.Question }, attached),
            Input.Returned r => Returned(s, held, r, attached),
            Input.ParentEnded => Fail(s, held, ParentFailure(s.Parent!)),
            _ when s.State == Failed => Nothing,
            Input.Failed f => Broken(s, held, f.Why),
            Input.Unserved u => Unserved(s, held, u, decision?.Choice),
            Input.FromRun { What: Input.Failed f } => Broken(s, held, f.Why),
            Input.Retry { Turn: { } turn } r => s.SittingOut && !closing && (s.Attempt, s.Run, s.Turn) == (r.Attempt, r.Run, turn)
                ? Between(s, [], [], budget) : Nothing,
            Input.Retry r => InBackoff(s) && (s.Attempt, s.Run) == (r.Attempt, r.Run)
                ? ContinueIfNeeded(s, s.NeedsContinuation, new([], [new Do.Admit()])) : Nothing,
            Input.Admission a when a.Attempt != s.Attempt || s.State is not (Starting or Queued) => Nothing,
            Input.Admission { Given: false } => Moved(s, Queued),
            Input.Admission => Between(s, [], [], budget, admitted: true),
            Input.FromRun { What: Report.RunEnded } => new([], [new Do.Close(Unexpected:
                !s.Inactive && held is not (Verb.Interrupt or Verb.Stop) && !(s.Resident && s.Limits.Moving is not null)
                && !(s.State == WaitingOnPerson && s.Limits.Current is not null))]),
            Input.FromRun { What: SessionFact.TurnEnded } when !s.Turning => Nothing,
            Input.FromRun { What: not SessionFact.RunOpened } when !s.Resident && s.State == Starting => Fail(s, held, "its run's first report was not Ready"),
            Input.FromRun { What: Input.Overdue o } => InterruptEnded(s, held, o.Ended),
            Input.FromRun { What: Report.Text t } => Then(s, held,
                new SessionFact.Entered(s.Id, Next(s, s.Summarising ? Entry.Summary : Entry.Said, t.Said) with { Tokens = t.Tokens })),
            Input.FromRun { What: Report.Thought t } => Then(s, held, new SessionFact.Entered(s.Id, Next(s, Entry.Thought, t.Content) with { Tokens = t.Tokens })),
            Input.FromRun { What: Report.ActDone d } => Completed(s, held, d),
            Input.FromRun { What: Input.Barred b } => Barred(s, held, b),
            Input.FromRun { What: Input.TurnedAway t } => TurnedAway(s, held, t),
            Input.FromRun { What: SessionFact fact } => Then(s, held,
                fact is SessionFact.TurnEnded end && !s.Summarising ? MarkInterrupt(end, held, withdrawn) : fact, budget: budget, decision: decision),
            _ => throw new ArgumentException($"{input} is no input the machine reads", nameof(input)),
        };
    }

    /// <summary>Start and Resume both need a free checkout before a new root can write.</summary>
    public static Do.Refuse? Refusal(SessionTable table, string folder, string id, string? from = null)
    {
        if (!table.Writers.TryGetValue(folder, out var writers)) return null;
        if (writers.Any(w => w.Root == id)) return Settling(id);
        // The person opened one from the other and chose the folder. The conversations of one family share it.
        var family = table.Family(from ?? id);
        return writers.FirstOrDefault(w => w.Family != family) is { Root: { } holder }
            ? new($"Session {holder} is already using this folder.", holder) : null;
    }

    static Do.Refuse Settling(string id) => new($"Session {id} is still settling. Try again shortly.", id, Settling: true);

    /// <summary>The reason the session's current state bars a verb, or null if the machine can take it.
    /// Taking a verb can still require work that fails, such as preparing a new attempt.</summary>
    public static string? Refusal(Session s, Verb verb, bool closing = false) => (s.State, verb) switch
    {
        (Done, _) => "it is done",
        (Failed, _) => "it failed",
        (Stopping or Stopped, Verb.Resume) when s.Leased => "stopping ends the folder lease",
        (Stopping, Verb.Resume) when s.Why is not null => s.Why,
        (Stopping or Stopped, Verb.Resume) when s.Parent is null && s.HasChildren => null,
        (Stopping or Stopped, Verb.Resume) => DoorOpen(s) ? "a door of its last attempt is still open" : null,
        (_, Verb.Resume) => "it is not stopped",
        // What waits can change at any time, a stopped session included: only a turn that took it settles it.
        (_, Verb.Queued change) => s.Changeable(change.Entry) ? null : "the agent already has that message",
        // To name another cast takes a stopped session up as its resume does, so what bars the one bars the other.
        (Stopped, Verb.Move { To: not null }) => Refusal(s, new Verb.Resume()),
        (Stopped or Stopping, _) => "it is stopped",
        (_, Verb.Say) when !closing && (s.Turning || s.State == WaitingOnPerson && (HandingBack(s) || s.OpenOffers.Any())) => null,
        (_, Verb.Stop) when s.Turning && s.Result is not null && s.HasFollowUp && !closing => null,
        (_, Verb.Stop or Verb.Say or Verb.Move or Verb.Compact) when s.Result is not null => "it has already handed back",
        (_, Verb.Stop or Verb.Interrupt or Verb.Say or Verb.Move or Verb.Compact) when HandingBack(s) => "it is handing back",
        (_, Verb.Interrupt) when !s.Turning => "no turn of it is running",
        (_, Verb.Move) when s.Turning => "a turn of it is running: interrupt it first",
        // While its run sits an outage out, a cast that is named need not wait for the end of it.
        (_, Verb.Move { To: not null }) when s.SittingOut => null,
        (_, Verb.Move) when !s.Idle => "it is not waiting for you",
        // A parked header retains the run number but no resident run to inspect.
        (_, Verb.Move { To: null } or Verb.Compact) when s.Run == 0 && s.LastWork is null => "no agent has worked on it yet",
        (_, Verb.Move) when !s.Resident && s.OwnsRun => "its last run is still closing",
        (_, Verb.Compact) when s.Summarising || s.RoomAsked is not null => "it is already making room",
        (_, Verb.ChangeLimit) when s.Limits.Wait is null => "it is not waiting at a limit",
        (_, Verb.ChangeLimit) when !s.Listening => "its wait already accepted a wake",
        _ => null,
    };

    /// <summary>A verb can stay in hand across steps until the machine answers or refuses it.</summary>
    static Step Asked(Session s, Verb verb, bool midTurn, bool attached, MovePlan.Decision? choice = null, bool closing = false)
    {
        if (Refusal(s, verb, closing) is { } why) return Refused(why);
        return verb switch
        {
            // A child's close can free the folder just before its return reaches this inbox.
            Verb.Resume or Verb.Move when s.State == Stopped && s.Parent is null && s.HasChildren => new([], [Settling(s.Id)]),
            Verb.Resume => s.State == Stopping ? Nothing : new([], [Prepare(s)]),
            Verb.ChangeLimit change => ChangeLimit(s, change, choice),
            Verb.Move move => HandOver(s, move, choice),
            Verb.Say say => Then(s, verb, new SessionFact.Entered(s.Id,
                new(s.NextNumber, Entry.Message, say.Text, From: say.From)
                    { OperationId = say.OperationId, Seat = say.Seat, Author = say.Author, Files = say.Files, Lessons = say.Lessons,
                        Round = say.Round, Heard = say.Heard, KeepsOpen = say.Notice ? false : null },
                midTurn && !say.NextTurn && s.Turning && !s.Summarising && s.Reader is null && s.Result is null && !HandingBack(s) ? s.Turn : null), attached),
            Verb.Revise change => new([new SessionFact.Revised(s.Id, change.Entry, change.Text)], [new Do.Answer()]),
            Verb.Unsay change => new([new SessionFact.Unsaid(s.Id, change.Entry)], [new Do.Answer()]),
            Verb.Advance change => new([new SessionFact.Advanced(s.Id, change.Entry)], [new Do.Answer()]),
            Verb.Interrupt => new([], [new Do.Interrupt(s.Turn)]),
            Verb.Compact => Then(s, verb, new SessionFact.CompactAsked(s.Id), attached),
            Verb.Stop => Moved(s, Stopped),
            _ => throw new ArgumentException($"{verb} is no verb", nameof(verb)),
        };
    }

    static bool InBackoff(Session s) => s.State == Starting && !s.Resident && s.Cuts > 0;

    static SessionFact.TurnEnded MarkInterrupt(SessionFact.TurnEnded end, Verb? held, bool withdrawn) =>
        held is Verb.Interrupt or Verb.Stop ? end with { InterruptedBy = InterruptSource.Person }
        : withdrawn && end.Reason == "interrupted" ? end with { InterruptedBy = InterruptSource.Withdrawal } : end;

    static Step InterruptEnded(Session s, Verb? held, SessionFact.TurnEnded end)
    {
        if (!s.Turning || end.Turn != s.Turn) return Nothing;
        end = MarkInterrupt(end, held, held is null && s.TakenQuestion is not null);
        return new(TurnEnd(s, end), [new Do.Close()]);
    }

    // Keep unfinished text before the end clears it. Any cut-off notes follow
    // the partial in entry number as well as in record order.
    static ImmutableArray<SessionFact> TurnEnd(Session s, SessionFact.TurnEnded end) =>
        (s.Summarising || end.Reason is "interrupted" or "limited" or "providerFailed" or "overflow") && Partial(s) is { } part
            ? [part, end, .. Cuts(Session.Fold(s, part), end)]
            : [end, .. Cuts(s, end)];

    /// <summary>Project the fact before deciding what follows in the same unit.</summary>
    static Step Then(Session s, Verb? held, SessionFact fact, bool attached = false, WindowBudget? budget = null, Input.LimitDecided? decision = null)
    {
        var facts = fact is SessionFact.TurnEnded ended ? TurnEnd(s, ended) : [fact];
        var after = s;
        foreach (var next in facts) after = Session.Fold(after, next);
        Do[] answering = held is Verb.Interrupt && fact is SessionFact.TurnEnded ? [new Do.Answer()] : [];
        if (s.State is Working or Acting && fact is SessionFact.TurnEnded { InterruptedBy: null } end
            && Unfinished(s, after, held, end, [.. facts], answering, budget, decision) is { } unfinished) return unfinished;
        return (s.State, fact) switch
        {
            // An explicit handover precedes a helper's implicit return of the last line.
            (Working or Acting, SessionFact.TurnEnded { InterruptedBy: null, Reason: "yielded" } over) when after.Result is null && decision?.Choice is { } plan
                && HandOffs.Made(after, over) is { } handed => plan.Move is { ByAgent: true } move
                    ? Move(after, move, [.. facts], answering, HandoverNote.Write(move.From, handed))
                    : KeepWork(after, plan, [.. facts], answering, budget),
            (_, SessionFact.TurnEnded) or (WaitingOnPerson, SessionFact.SteerReceipt or SessionFact.Unconfirmed) when HandBack(after) is { } close =>
                HandedBack(after, held, [.. facts], close, budget),
            (Stopped or Stopping, SessionFact.TurnEnded) => new(facts, [new Do.Close()]),
            (_, SessionFact.TurnEnded { Reason: "limited" }) => AtLimit(after, [.. facts], answering, decision?.Choice, decision?.Steps ?? default),
            (Stopped or Stopping, SessionFact.ActIntended { Caught: Catch.Seen, Door: null } i) when s.InTurn(i.Act) => new(facts, []),
            // What the provider still asks about after its turn gets no yes any more. What it went ahead with may have taken effect.
            (_, SessionFact.ActIntended i) when !s.Receives(i.Act) =>
                new([fact, i.Caught == Catch.Decided ? Unstarted(Cut(s, i.Act)) : Cut(s, i.Act)], []),
            (_, SessionFact.ActIntended i) => Write(s, [fact], Acted(after), i.Caught == Catch.Decided ? [new Do.Publish(i, 0)] : []),
            (Stopped or Done or Failed, SessionFact.ActEnded) when !s.Resident => new(facts, [.. Release(after, held)]),
            (Stopped or Stopping, _) => new(facts, []),
            (WaitingOnPerson, SessionFact.Answered or SessionFact.ActEnded) when s.Limits.Wait is not null => new(facts, []),
            (WaitingOnPerson, SessionFact.CompactAsked) when s.Limits.Wait is not null => new(facts, [new Do.Answer()]),
            (WaitingOnPerson, SessionFact.Entered { Entry.Kind: Entry.Message } or SessionFact.Answered or SessionFact.ActEnded or SessionFact.CompactAsked)
                when s.Resident || attached && s.Idle => new(facts, [new Do.Notify(), .. Answered(held is Verb.Say or Verb.Compact)]),
            (WaitingOnPerson, SessionFact.Entered or SessionFact.CompactAsked) when !s.Resident && !HandingBack(s) => DoorOpen(s)
                ? Write(s, [fact], Starting, [new Do.Answer(), new Do.Admit()])
                : new(facts, [new Do.Answer(), Prepare(s)]),
            (WaitingOnPerson, SessionFact.SteerReceipt or SessionFact.Unconfirmed) when after.HasNext =>
                Between(after, [.. facts], answering, budget),
            (_, SessionFact.RunOpened or SessionFact.TurnEnded) =>
                Between(after, [.. facts], answering, budget),
            (_, SessionFact.Entered { Turn: { } turn } e) => new(facts, [new Do.Say(turn, e.Entry), .. Answered(held is Verb.Say)]),
            _ => new(facts, [.. Answered(held is Verb.Say or Verb.Compact)]),
        };
    }

    static Step Between(Session s, SessionFact[] facts, Do[] then, WindowBudget? budget, bool admitted = false)
    {
        // A miss puts the earlier message back ahead of this one. Wait for its receipt or the existing offer deadline.
        if (HandingBack(s) || s.Limits.Wait is not null && s.NextInput is null
            || s.NextInput is { Kind: Entry.Message } queued && s.OpenOffers.Any(n => n < queued.N))
            return Write(s, facts, WaitingOnPerson, admitted ? [.. then, new Do.Leave()] : then);
        // A run can be on its way out before it reports its exit. Only the replacement opens in Starting.
        if (s.Limits.Current is not null && s.Resident && s.State == WaitingOnPerson)
            return new([.. facts], [.. then, new Do.Close()]);
        if (!s.Resident && !admitted) return Write(s, facts, Starting, [.. then, new Do.Admit()]);
        if (!s.OpeningWork)
        {
            // Whoever asked hears that there was nothing to do, and the session goes on as it would have.
            if (s.MakesRoom && budget?.HasRoom(s) != true)
            {
                var ended = budget?.Ended(s) ?? new(s.Id, 0, 0) { Failed = "the size of its window is not known" };
                return Between(Session.Fold(s, ended), [.. facts, ended], then, budget, admitted);
            }
            if (Compact(s, facts, then, budget) is { } step) return step;
        }
        if (admitted) return Write(s, facts, Starting, [.. then, new Do.Open()]);
        if (s.NextInput is not { } input) return Write(s, facts, WaitingOnPerson, then);
        var underway = s.Runs.LastOrDefault() is { } run ? Relay.Told(s, run.Cast, input) : null;
        input = input with { Underway = underway };
        return Write(s, [.. facts, new SessionFact.TurnStarted(s.Id, s.Run, s.Turn + 1, input.N) { Underway = underway }], Working,
            [new Do.Turn(s.Turn + 1, input with { Text = Window.Text(input) }), .. then]);
    }

    internal static Do.Prepare Prepare(Session s) => new(s.Attempt + 1, s.Role, s.Place, s.Asked, s.TakenQuestion?.Work);

    static Step Prepared(Session s, Verb? held, Input.Prepared prepared)
    {
        var opened = prepared.Opened;
        var moving = s.Limits.Moving is not null && s.Consumer == opened.Consumer;
        SessionFact[] facts = !s.Uninstructed ? [opened] : [opened,
            new SessionFact.Entered(s.Id, new(1, Entry.Instructions, prepared.Instructions ?? "")),
            .. s.PendingBrief is { } brief ? [new SessionFact.Entered(s.Id, new(2, Entry.Brief, brief) { Files = s.PendingFiles, Round = s.PendingRound, Heard = s.PendingHeard })] : Array.Empty<SessionFact>()];
        if (moving && prepared.Spent is null) return new([.. facts], [new Do.Admit()]);
        if (prepared.Spent is not null && !prepared.Waits) return LimitStop(s, facts);
        if (prepared.Spent is not null) facts = [.. facts, prepared.Spent];
        foreach (var fact in facts) s = Session.Fold(s, fact);
        var settling = s.Inactive && held is not Verb.Resume;
        var waiting = s.Listening || prepared.Spent is not null;
        var state = settling ? s.State : waiting ? WaitingOnPerson : s.QueuedAt == 0 ? Starting : Queued;
        return Write(s, facts, state,
            [.. Answered(held is Verb.Resume), .. moving ? [] : s.PendingActs.OrderBy(a => a.Seq).Select(a => new Do.Publish(a.Intent)),
                .. settling || moving ? [] : s.Questions.Select(q => q.Value.Key is { } key
                    ? (Do)new Do.Send(new(q.Key, new Message(RuntimeProtocol.WorkAsk, s.Id) { Key = key })) : new Do.Ask(q.Key, Later: true)),
                // It waits out its account's limit without a place. A cast at work before this one may have left it one.
                .. prepared.Spent is not null && !s.OwnsRun ? [new Do.Leave()] : Array.Empty<Do>(),
                .. waiting || s.Busy ? [] : new Do[] { new Do.Admit() }]);
    }

    static Step ContinueIfNeeded(Session s, bool interrupted, Step step, params Entry[] unheard)
    {
        if (!interrupted || s.Continuing) return step;
        var next = Next(s, Entry.Continue, unheard.Length == 0 ? "continue" : string.Join("\n\n", ["continue", Unheard, .. unheard.Select(e => e.ForAgent().Text)]));
        if (unheard.Length > 0) next = next with { KeepsOpen = true,
            Files = unheard.Any(e => e.Files is not null) ? [.. unheard.SelectMany(e => e.Files ?? [])] : null };
        return step with { Written = step.Written.Add(new SessionFact.Entered(s.Id, next)) };
    }

    internal const string Unheard = "Daoris closed before it was known whether these words reached you. If they had, do not act on them a second time:";

    static Entry Next(Session s, string kind, string text, int offset = 0) => new(s.NextNumber + offset, kind, text);

    static SessionFact.Entered? Partial(Session s) => s.Fragments.IsEmpty || s.Summarising && s.State == Stopping
        ? null : new(s.Id, Next(s, Entry.Partial, string.Concat(s.Fragments)));

    /// <summary>The run's place goes at once. Ending the consumer would interrupt a door still at work.</summary>
    static Do[] Release(Session s, Verb? held = null) => [DoorOpen(s) ? new Do.Leave() : new Do.Release(s.Serves && (s.State is Stopped or Stopping || held is Verb.Stop or Verb.ChangeLimit)),
        .. Answered(held is Verb.Stop or Verb.ChangeLimit && !s.HasChildren)];

    static Step Fail(Session s, Verb? held, string why, SessionFact[]? before = null, Unfit? unfit = null) => s.Ended ? Nothing : new(
        [.. before ?? [], new SessionFact.Closed(s.Id, Failed: why, Reader: s.Reader), new SessionFact.Became(s.Id, Failed, why) { Unfit = unfit }],
        s.Inactive && held is Verb.Stop or Verb.ChangeLimit ? [.. Release(s, held)]
            : [.. Release(s), .. held is null ? [] : new Do[] { new Do.Refuse("it failed") }]);

    /// <summary>A resume that finds the same again is refused with it.</summary>
    static Step Unserved(Session s, Verb? held, Input.Unserved found, MovePlan.Decision? choice) =>
        s.Inactive ? held is Verb.Resume ? new([], [new Do.Refuse($"it is not prepared: {found.Why}") { Unfit = found.Unfit }]) : new([], [.. Release(s, held)])
        : PassOn(s, choice, found.Why, [], Kept(s, held, found.Why, found.Unfit));

    /// <summary>A conversation that has done work keeps it, with the turn it was cut off in: it stops with the reason, and a resume tries again once its
    /// account or driver is back. One that has done nothing, a helper's and one under a folder lease cannot be resumed, so it fails.</summary>
    static Step Kept(Session s, Verb? held, string why, Unfit? unfit = null) =>
        !Resumes(s) ? Fail(s, held, why, unfit: unfit) : new([new SessionFact.Became(s.Id, Stopped, why) { Unfit = unfit }], []);

    static bool Resumes(Session s) => s.LastWork is not null && s.Parent is null && !s.Leased;

    /// <summary>Something under the session gave way: a call, a write, or the program that was opening. That says nothing of the conversation, so one that can
    /// be resumed is kept, and a stopped one stays as it was. A verb that was still in hand is refused with the reason.</summary>
    static Step Broken(Session s, Verb? held, string why)
    {
        if (s.Ended || !Resumes(s)) return Fail(s, held, why);
        Do[] refused = held is null or Verb.Stop or Verb.ChangeLimit or Verb.Interrupt ? [] : [new Do.Refuse(why)];
        return s.Inactive ? new([], [.. Release(s, held), .. refused]) : Kept(s, held, why) with { Then = [.. refused] };
    }

    /// <summary>The facts given, then the state where it changes, then the actions.</summary>
    static Step Write(Session s, SessionFact[] facts, SessionState next, Do[] then) =>
        new([.. facts, .. next == s.State ? [] : new SessionFact[] { new SessionFact.Became(s.Id, next) }], [.. then]);

    static Step Moved(Session s, SessionState next, params Do[] then) => Write(s, [], next, then);

    static Step Refused(string why) => new([], [new Do.Refuse(why)]);

    static Do[] Answered(bool answering) => answering ? [new Do.Answer()] : [];
}
