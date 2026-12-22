using System.Collections.Immutable;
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

        internal Session After(Session s) => Written.Aggregate(s, (at, fact) => Session.Fold(at, fact));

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
        if (input is Input.Settled proof)
            return FinishTake(s, take, Settlement(s, held, proof, budget));
        var step = Plan(s, held, input, midTurn && !closing, attached, budget, closing, take, decision);
        var owns = opening || s.OwnsRun;
        if (step.Written.LastOrDefault() is SessionFact.Became { State: Stopped } stop)
        {
            if (owns) return new([.. step.Written.Remove(stop), stop with { State = Stopping }],
                [.. Answered(held is Verb.Interrupt), !closing && s.Resident && s.Turning && input is Verb.Stop ? new Do.Interrupt(s.Turn) : new Do.Close()]);
            return FinishTake(s, take, FinishStop(s, input as Verb, step.Written, stop.Why));
        }
        // Leave the run and its place in the owner's hands. Only settlement can release
        // them or end the session. A hand-back is reconsidered from its recorded outcome.
        if (owns && step.Then.Any(a => a is Do.Leave or Do.Release or Do.Open))
        {
            var terminal = step.Written.OfType<SessionFact.Closed>().FirstOrDefault();
            step = new([.. step.Written.TakeWhile(f => f is not SessionFact.Closed)],
                [.. step.Then.Where(a => a is Do.GiveBack or Do.Reply), new Do.Close(terminal?.Failed)]);
        }
        return input is Input.Offer or Input.Withdrawn ? step : FinishTake(s, take, step);
    }

    static Step Plan(Session s, Verb? held, object input, bool midTurn, bool attached, WindowBudget? budget, bool closing, WorkTake take,
        Input.LimitDecided? decision)
    {
        var withdrawn = s.TakenQuestion is not null && take == WorkTake.None;
        if (s.TakenQuestion is not null && take is WorkTake.Lost or WorkTake.None && input is Input.Admission or Input.FromRun { What: SessionFact.RunOpened })
            input = new Input.Withdrawn();
        if (input is Input.Prepared prepared)
        {
            var step = Prepared(s, held, prepared);
            return withdrawn && s.LimitWait is not null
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
                : s.Limits.Moving is { } handed && (handed.ByPerson || handed.ByAgent) ? GoBack(s, handed, u.Why) : Fail(s, held, $"it is not prepared: {u.Why}"),
            Verb verb => Asked(s, verb, midTurn, attached, decision?.Choice),
            Input.FromRun { What: Report.RunEnded } when withdrawn && s.Turning && !s.Summarising => new([], [new Do.Close()]),
            _ when Summary(s, held, input, budget) is { } summary => summary,
            Input.Published p => Published(s, held, p).Following(p.Answer.Seq),
            Input.Routed r => s.Inactive || !s.Questions.ContainsKey(r.Question) ? Nothing
                : new([new SessionFact.QuestionSent(s.Id, r.Question, r.Request.Key!) { Re = r.Question }], [new Do.Send(r)]),
            Input.Reply r => s.Ended || !s.Questions.ContainsKey(r.Question) ? Nothing :
                Then(s, held, new SessionFact.Answered(s.Id, r.Question, r.End,
                    Next(s, Entry.Answer, FormattableString.Invariant($"Answer to {r.Question}\n{r.Text}"))) { Re = r.Question }, attached),
            Input.Returned r => Returned(s, held, r, attached),
            Input.ParentEnded => Fail(s, held, ParentFailure(s.Parent!)),
            _ when s.State == Failed => Nothing,
            Input.Failed f => Fail(s, held, f.Why),
            Input.FromRun { What: Input.Failed f } => Fail(s, held, f.Why),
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
            Input.FromRun { What: SessionFact fact } => Then(s, held,
                fact is SessionFact.TurnEnded end && !s.Summarising ? MarkInterrupt(end, held, withdrawn) : fact, budget: budget, decision: decision),
            _ => throw new ArgumentException($"{input} is no input the machine reads", nameof(input)),
        };
    }

    /// <summary>Start and Resume both need a free checkout before a new root can write.</summary>
    public static Do.Refuse? Refusal(SessionTable table, string folder, string id)
    {
        if (!table.Writers.TryGetValue(folder, out var writer)) return null;
        return writer.Root == id
            ? Settling(id)
            : new($"Session {writer.Root} is already using this folder.", writer.Root);
    }

    static Do.Refuse Settling(string id) => new($"Session {id} is still settling. Try again shortly.", id, Settling: true);

    /// <summary>The reason the session's current state bars a verb, or null if the machine can take it.
    /// Taking a verb can still require work that fails, such as preparing a new attempt.</summary>
    public static string? Refusal(Session s, Verb verb) => (s.State, verb) switch
    {
        (Done, _) => "it is done",
        (Failed, _) => "it failed",
        (Stopping or Stopped, Verb.Resume) when s.Leased => "stopping ends the folder lease",
        (Stopping, Verb.Resume) when s.Why is not null => s.Why,
        (Stopping or Stopped, Verb.Resume) when s.Parent is null && s.HasChildren => null,
        (Stopping or Stopped, Verb.Resume) => DoorOpen(s) ? "a door of its last attempt is still open" : null,
        (_, Verb.Resume) => "it is not stopped",
        (Stopped or Stopping, _) => "it is stopped",
        (_, Verb.Stop or Verb.Say or Verb.Move) when s.Result is not null => "it has already handed back",
        (_, Verb.Stop or Verb.Interrupt or Verb.Say or Verb.Move) when HandingBack(s) => "it is handing back",
        (_, Verb.Interrupt) when !s.Turning => "no turn of it is running",
        (_, Verb.Move) when s.Turning => "a turn of it is running: interrupt it first",
        (_, Verb.Move) when !s.Idle => "it is not waiting for you",
        // A parked header retains the run number but no resident run to inspect.
        (_, Verb.Move) when s.Run == 0 && s.LastWork is null => "no agent has worked on it yet",
        (_, Verb.Move) when !s.Resident && s.OwnsRun => "its last run is still closing",
        (_, Verb.ChangeLimit) when s.Limits.Wait is null => "it is not waiting at a limit",
        (_, Verb.ChangeLimit) when !s.Listening => "its wait already accepted a wake",
        _ => null,
    };

    /// <summary>A verb can stay in hand across steps until the machine answers or refuses it.</summary>
    static Step Asked(Session s, Verb verb, bool midTurn, bool attached, MovePlan.Decision? choice = null)
    {
        if (Refusal(s, verb) is { } why) return Refused(why);
        return verb switch
        {
            // A child's close can free the folder just before its return reaches this inbox.
            Verb.Resume when s.State == Stopped && s.Parent is null && s.HasChildren => new([], [Settling(s.Id)]),
            Verb.Resume => s.State == Stopping ? Nothing : new([], [Prepare(s)]),
            Verb.ChangeLimit change => ChangeLimit(s, change, choice),
            Verb.Move => HandOver(s, choice),
            Verb.Say say => Then(s, verb, new SessionFact.Entered(s.Id,
                new(s.NextNumber, Entry.Message, say.Text, From: say.From) { OperationId = say.OperationId, Seat = say.Seat },
                midTurn && !say.NextTurn && s.Turning && !s.Summarising ? s.Turn : null), attached),
            Verb.Interrupt => new([], [new Do.Interrupt(s.Turn)]),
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
        (s.Summarising || end.Reason is "interrupted" or "limited" or "providerFailed") && Partial(s) is { } part
            ? [part, end, .. Cuts(Session.Fold(s, part), end)]
            : [end, .. Cuts(s, end)];

    /// <summary>Project the fact before deciding what follows in the same unit.</summary>
    static Step Then(Session s, Verb? held, SessionFact fact, bool attached = false, WindowBudget? budget = null, Input.LimitDecided? decision = null)
    {
        var facts = fact is SessionFact.TurnEnded ended ? TurnEnd(s, ended) : [fact];
        var after = s;
        foreach (var next in facts) after = Session.Fold(after, next);
        Do[] answering = held is Verb.Interrupt && fact is SessionFact.TurnEnded ? [new Do.Answer()] : [];
        return (s.State, fact) switch
        {
            // An explicit handover precedes a helper's implicit return of the last line.
            (Working or Acting, SessionFact.TurnEnded { InterruptedBy: null, Reason: "yielded" } over) when after.Result is null && decision?.Choice is { } plan
                && HandOffs.Made(after, over) is { } handed => plan.Move is { ByAgent: true } move
                    ? Move(after, move, [.. facts], answering, HandOffs.Continue(move.From, handed))
                    : KeepWork(after, plan, [.. facts], answering, budget),
            (_, SessionFact.TurnEnded) or (WaitingOnPerson, SessionFact.Taken or SessionFact.Unconfirmed) when HandBack(after) is { } close =>
                HandedBack(after, held, [.. facts], close),
            (Stopped or Stopping, SessionFact.TurnEnded) => new(facts, [new Do.Close()]),
            (_, SessionFact.TurnEnded { Reason: "limited" }) => AtLimit(after, [.. facts], answering, decision?.Choice, decision?.Steps ?? default),
            (Stopped or Stopping, SessionFact.ActIntended { Caught: Catch.Seen, Door: null } i) when s.InTurn(i.Act) => new(facts, []),
            (_, SessionFact.ActIntended i) when !s.Receives(i.Act) => new([fact, Cut(s, i.Act)], []),
            (_, SessionFact.ActIntended i) => Write(s, [fact], Acted(after), i.Caught == Catch.Decided ? [new Do.Publish(i, 0)] : []),
            (Stopped or Done or Failed, SessionFact.ActEnded) when !s.Resident => new(facts, [.. Release(after, held)]),
            (Stopped or Stopping, _) => new(facts, []),
            (WaitingOnPerson, SessionFact.Answered or SessionFact.ActEnded) when s.Limits.Wait is not null => new(facts, []),
            (WaitingOnPerson, SessionFact.Entered { Entry.Kind: Entry.Message } or SessionFact.Answered or SessionFact.ActEnded) when s.Resident || attached && s.Idle =>
                new(facts, [new Do.Notify(), .. Answered(held is Verb.Say)]),
            (WaitingOnPerson, SessionFact.Entered) when !s.Resident => DoorOpen(s)
                ? Write(s, [fact], Starting, [new Do.Answer(), new Do.Admit()])
                : new(facts, [new Do.Answer(), Prepare(s)]),
            (_, SessionFact.RunOpened or SessionFact.TurnEnded) or (WaitingOnPerson, SessionFact.Deferred) =>
                Between(after, [.. facts], answering, budget),
            (_, SessionFact.Entered { Turn: { } turn } e) => new(facts, [new Do.Say(turn, e.Entry), .. Answered(held is Verb.Say)]),
            _ => new(facts, [.. Answered(held is Verb.Say)]),
        };
    }

    static Step Between(Session s, SessionFact[] facts, Do[] then, WindowBudget? budget, bool admitted = false)
    {
        if (HandingBack(s) || s.Limits.Wait is not null && s.NextInput is null)
            return Write(s, facts, WaitingOnPerson, admitted ? [.. then, new Do.Leave()] : then);
        // A run can be on its way out before it reports its exit. Only the replacement opens in Starting.
        if (s.Limits.Current is not null && s.Resident && s.State == WaitingOnPerson)
            return new([.. facts], [.. then, new Do.Close()]);
        if (!s.Resident && !admitted) return Write(s, facts, Starting, [.. then, new Do.Admit()]);
        if (!s.OpeningWork && Compact(s, facts, then, budget) is { } step) return step;
        if (admitted) return Write(s, facts, Starting, [.. then, new Do.Open()]);
        if (s.NextInput is not { } input) return Write(s, facts, WaitingOnPerson, then);
        return Write(s, [.. facts, new SessionFact.TurnStarted(s.Id, s.Run, s.Turn + 1, input.N)], Working,
            [new Do.Turn(s.Turn + 1, input with { Text = Window.Text(input) }), .. then]);
    }

    internal static Do.Prepare Prepare(Session s) => new(s.Attempt + 1, s.Role, s.Place, s.Asked, s.TakenQuestion?.Work);

    static Step Prepared(Session s, Verb? held, Input.Prepared prepared)
    {
        var opened = prepared.Opened;
        var moving = s.Limits.Moving is not null && s.Consumer == opened.Consumer;
        SessionFact[] facts = s.PendingBrief is { } brief ? [opened,
            new SessionFact.Entered(s.Id, new(1, Entry.Instructions, prepared.Instructions ?? "")),
            new SessionFact.Entered(s.Id, new(2, Entry.Brief, brief))] : [opened];
        if (moving) return new([.. facts], [new Do.Admit()]);
        if (prepared.Spent is not null && !prepared.Waits) return LimitStop(s, facts);
        if (prepared.Spent is not null) facts = [.. facts, prepared.Spent];
        foreach (var fact in facts) s = Session.Fold(s, fact);
        var settling = s.Inactive && held is not Verb.Resume;
        var waiting = s.Listening || prepared.Spent is not null;
        var state = settling ? s.State : waiting ? WaitingOnPerson : s.QueuedAt == 0 ? Starting : Queued;
        return Write(s, facts, state,
            [.. Answered(held is Verb.Resume), .. s.PendingActs.OrderBy(a => a.Seq).Select(a => new Do.Publish(a.Intent)),
                .. settling ? [] : s.Questions.Select(q => q.Value.Key is { } key
                    ? (Do)new Do.Send(new(q.Key, new Message(RuntimeProtocol.WorkAsk, s.Id) { Key = key })) : new Do.Ask(q.Key)),
                .. waiting || s.Busy ? [] : new Do[] { new Do.Admit() }]);
    }

    static Step ContinueIfNeeded(Session s, bool interrupted, Step step)
    {
        if (!interrupted || s.Continuing) return step;
        return step with { Written = step.Written.Add(new SessionFact.Entered(s.Id, Next(s, Entry.Continue, "continue"))) };
    }

    static Entry Next(Session s, string kind, string text, int offset = 0) => new(s.NextNumber + offset, kind, text);

    static SessionFact.Entered? Partial(Session s) => s.Fragments.IsEmpty || s.Summarising && s.State == Stopping
        ? null : new(s.Id, Next(s, Entry.Partial, string.Concat(s.Fragments)));

    /// <summary>The run's place goes at once. Ending the consumer would interrupt a door still at work.</summary>
    static Do[] Release(Session s, Verb? held = null) => [DoorOpen(s) ? new Do.Leave() : new Do.Release(s.Serves && (s.State is Stopped or Stopping || held is Verb.Stop or Verb.ChangeLimit)),
        .. Answered(held is Verb.Stop or Verb.ChangeLimit && !s.HasChildren)];

    static Step Fail(Session s, Verb? held, string why, SessionFact[]? before = null) => s.Ended ? Nothing : new(
        [.. before ?? [], new SessionFact.Closed(s.Id, Failed: why, Reader: s.Reader), new SessionFact.Became(s.Id, Failed, why)],
        s.Inactive && held is Verb.Stop or Verb.ChangeLimit ? [.. Release(s, held)]
            : [.. Release(s), .. held is null ? [] : new Do[] { new Do.Refuse("it failed") }]);

    /// <summary>The facts given, then the state where it changes, then the actions.</summary>
    static Step Write(Session s, SessionFact[] facts, SessionState next, Do[] then) =>
        new([.. facts, .. next == s.State ? [] : new SessionFact[] { new SessionFact.Became(s.Id, next) }], [.. then]);

    static Step Moved(Session s, SessionState next, params Do[] then) => Write(s, [], next, then);

    static Step Refused(string why) => new([], [new Do.Refuse(why)]);

    static Do[] Answered(bool answering) => answering ? [new Do.Answer()] : [];
}
