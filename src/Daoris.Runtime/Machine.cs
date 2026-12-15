using System.Collections.Immutable;
using Daoris.Kernel;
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
        internal Session? Parking(Session s) => !s.Parkable && After(s) is { Parkable: true } idle ? idle : null;

        internal Session? Resetting(Session s)
        {
            if (Written.Any(f => f is SessionFact.Waiting)) return After(s);
            if (s.Limits.Wait is not null && s.Listening && Written.Any(f => f is SessionFact.Opened)) return After(s);
            return null;
        }

        internal Session After(Session s) => Written.Aggregate(s, (at, fact) => Session.Fold(at, fact));

        internal Step Following(long seq) => Written.IsEmpty || seq == 0 ? this : this with { Written = Written.SetItem(0, Written[0] with { Re = seq }) };

        internal Step Resolved(Session s, Do call, Input answer)
        {
            var next = On(After(s), null, answer, attached: true);
            return new([.. Written, .. next.Written], [.. Then.Remove(call), .. next.Then]);
        }

        // The life must collect the driver's report for a requested close before committing the step.
        internal SessionFact.RunClosed? PendingClose { get; init; }

        internal Step CheckExit(Session s, Verb? held, WorkTake take, SessionFact.RunClosed closed)
        {
            var step = PendingClose is null ? this : this with { PendingClose = null, Written = Written.Replace(PendingClose, closed) };
            if (Reopenable(closed.Exit)) return step;
            // Keep the turn, cut-offs and summary evidence. Only the final state and actions change.
            var facts = step.Written.RemoveAll(f => f is SessionFact.Became);
            return FinishTake(s, take, FailAfterClose(s, held, $"its run ended without a confirmed exit: {closed.Reason}", facts));
        }
    }

    internal static readonly Step Nothing = new([], []);

    public static Step On(Session? s, Verb? held, object input, bool midTurn = false, bool attached = false, WindowBudget? budget = null,
        bool closing = false, WorkTake take = WorkTake.None)
    {
        var decision = input as Input.LimitDecided;
        input = decision?.Cause ?? input;
        if (s is null) return Decide(s, held, input, midTurn, attached, budget);
        var step = Plan(s, held, input, midTurn, attached, budget, closing, take, decision);
        // An opening can lose its driver before Ready. Its close belongs to the step giving
        // it up, after Hal proof and before any terminal fact, without a driver exit check.
        if (!s.Resident && !s.Launches.IsEmpty && step.Then.Any(a => a is Do.Close or Do.Release or Do.Leave or Do.Open)
            && !step.Written.Any(f => f is SessionFact.RunClosed or SessionFact.RunOpened))
        {
            var cause = input switch { Input.Shutdown => RunCause.Shutdown, Verb.Stop => RunCause.Stop, _ => RunCause.Cancelled };
            var end = new SessionFact.RunClosed(s.Id, s.Launches[^1].Fact.Run, "closed by the runtime", cause);
            var terminal = step.Written.FirstOrDefault(f => f is SessionFact.Closed or SessionFact.Became { State: Stopped });
            return step with { Written = step.Written.Insert(terminal is null ? step.Written.Length : step.Written.IndexOf(terminal), end) };
        }
        // A parked or stopped session can still open on a later input.
        if (s.Ended || input is Input.Shutdown || step.Written.OfType<SessionFact.RunClosed>().FirstOrDefault() is not { } closed
            || step.Written.Any(f => f is SessionFact.Closed)) return step;
        return input is Input.NoSummary or Input.FromRun { What: Input.Died or SessionFact.RunClosed }
            ? step.CheckExit(s, held, take, closed)
            : step with { PendingClose = closed };
    }

    internal static bool Reopenable(int? exit) => exit is not null;

    static Step Plan(Session s, Verb? held, object input, bool midTurn, bool attached, WindowBudget? budget, bool closing, WorkTake take,
        Input.LimitDecided? decision)
    {
        if (input is Input.Offer offer) return Offered(s, offer, take, closing, budget);
        if (closing && input is Input.Park or Input.Wake or Input.Reset) return Nothing;
        if (input is Input.Wake) return s.Idle && s.NextInput is not null ? Between(s, [], [], budget) : Nothing;
        if (input is Input.Reset reset)
        {
            if (!s.Idle || !s.Listening || s.Limits.Wait is null || reset.Text != "continue" || (reset.Run, reset.Turn) != (s.Run, s.Turn)) return Nothing;
            return s.Limits.Wait.OnReset is { } move ? Move(s, move, [], [], reset: true) : Wake(s, Next(s, Entry.Reset, reset.Text), budget);
        }
        if (s.TakenQuestion is not null && take is WorkTake.Lost or WorkTake.None && input is Input.Admission or Input.FromRun { What: SessionFact.RunOpened })
            input = new Input.Withdrawn();
        if (input is Input.Withdrawn lost) return Withdrawn(s, held, lost, take, budget);
        if (!s.Summarising && input is Input.FromRun { What: SessionFact.TurnEnded ended } report)
            input = report with { What = MarkInterrupt(ended, held, s.TakenQuestion is not null && take == WorkTake.None) };
        var decided = Decide(s, held, input, midTurn, attached, budget, decision);
        if (input is Input.Prepared && s.Limits.Wait is not null && s.Listening && s.TakenQuestion is not null && take == WorkTake.None)
            return AfterWithdrawal(s, decided with { Written = decided.Written.Add(LostQuestion(s)) });
        return FinishTake(s, take, decided);
    }

    static Step Decide(Session? s, Verb? held, object input, bool midTurn, bool attached, WindowBudget? budget, Input.LimitDecided? decision = null) => (s, input) switch
    {
        (null, SessionFact.Requested start) => new([start], [Prepare(Session.Fold(null, start))]),
        ({ } at, Input.Prepared p) => Prepared(at, held, p.Opened),
        ({ } at, Input.Unprepared u) => held is Verb.Resume ? Refused($"it is not prepared: {u.Why}") : Fail(at, held, $"it is not prepared: {u.Why}"),
        (null, _) => input is Verb ? Refused("it names no session of the runtime's") : Nothing,
        ({ } at, Verb verb) => Asked(at, verb, midTurn, attached, decision?.Choice),
        // Detaching abandons started takes. Ending a consumer also ends its calls and its children.
        ({ } at, Input.Shutdown) => new([.. Closed(at, cause: RunCause.Shutdown)], [new Do.Close(),
            at.TakenQuestion is not null || DoorOpen(at) || at.Withdrawals.Any() ? new Do.Leave() : new Do.Release()]),
        ({ } at, Input.Park p) => p.Matches(at)
            ? new([], [new Do.Close(DropReports: false)]) : Nothing,
        ({ } at, Input.FromRun r) when r.Run != (at.Resident ? at.Run : at.Run + 1) => Nothing,
        ({ } at, _) when Summary(at, held, input, budget) is { } step => step,
        ({ } at, Input.Published p) => Published(at, held, p).Following(p.Answer.Seq),
        ({ } at, Input.Routed r) => at.Inactive || !at.Questions.ContainsKey(r.Question) ? Nothing
            : new([new SessionFact.QuestionSent(at.Id, r.Question, r.Request.Key!) { Re = r.Question }], [new Do.Send(r)]),
        ({ } at, Input.Reply r) => at.Ended || !at.Questions.ContainsKey(r.Question) ? Nothing : Then(at, held, new SessionFact.Answered(at.Id, r.Question, r.End,
            Next(at, Entry.Answer, FormattableString.Invariant($"Answer to {r.Question}\n{r.Text}"))) { Re = r.Question }, attached),
        ({ } at, Input.Returned r) => Returned(at, held, r, attached),
        ({ } at, Input.ParentEnded) => Fail(at, held, ParentFailure(at.Parent!)),
        ({ State: Failed }, _) => Nothing,
        ({ State: Done, Resident: true } at, Input.CloseFailed f) => Then(at, held, new SessionFact.RunClosed(at.Id, at.Run, f.Why, RunCause.Runtime)),
        ({ } at, Input.CloseFailed f) => Fail(at, held, f.Why),
        ({ } at, Input.Failed f) => Fail(at, held, f.Why),
        ({ } at, Input.Retry r) => InBackoff(at) && (at.Attempt, at.Run) == (r.Attempt, r.Run)
            ? new(at.Continuing ? [] : [Continue(at)], [new Do.Admit()]) : Nothing,
        ({ } at, Input.Admission a) when a.Attempt != at.Attempt || at.State is not (Starting or Queued) => Nothing,
        ({ } at, Input.Admission { Given: false }) => Moved(at, Queued),
        ({ } at, Input.Admission) => Between(at, [], [], budget, admitted: true),
        ({ } at, Input.FromRun { What: Input.Died d }) => Died(at, held, d),
        ({ } at, Input.FromRun { What: Input.Failed f }) => Fail(at, held, f.Why),
        ({ Turning: false }, Input.FromRun { What: SessionFact.TurnEnded }) => Nothing,
        ({ Resident: false, State: Starting } at, Input.FromRun { What: not SessionFact.RunOpened }) => Fail(at, held, "its run's first report was not Ready"),
        ({ } at, Input.FromRun { What: Input.Overdue o }) => InterruptEnded(at, held, o.Ended),
        ({ } at, Input.FromRun { What: Report.Text t }) => Then(at, held,
            new SessionFact.Entered(at.Id, Next(at, at.Summarising ? Entry.Summary : Entry.Said, t.Said) with { Tokens = t.Tokens })),
        ({ } at, Input.FromRun { What: Report.Thought t }) => Then(at, held, new SessionFact.Entered(at.Id, Next(at, Entry.Thought, t.Content) with { Tokens = t.Tokens })),
        ({ } at, Input.FromRun { What: Report.ActDone d }) => Completed(at, held, d),
        ({ } at, Input.FromRun { What: SessionFact.Deferred d }) when !at.Offered.Contains(d.Entry) =>
            Fail(at, held, $"the driver broke its card by reporting SayNotTaken for entry {d.Entry} with no offer pending"),
        ({ } at, Input.FromRun { What: SessionFact.Taken t }) when !at.Offered.Contains(t.Entry) =>
            Fail(at, held, $"the driver broke its card by reporting SayTaken for entry {t.Entry} with no offer pending"),
        ({ } at, Input.FromRun { What: SessionFact fact }) => Then(at, held, fact, budget: budget, decision: decision),
        _ => throw new ArgumentException($"{input} is no input the machine reads", nameof(input)),
    };

    /// <summary>A verb can stay in hand across steps until the machine answers or refuses it.</summary>
    static Step Asked(Session s, Verb verb, bool midTurn, bool attached, MovePlan.Decision? choice = null) => (s.State, verb) switch
    {
        (Done, _) => Refused("it is done"),
        (Failed, _) => Refused("it failed"),
        (Stopped, Verb.Resume) when DoorOpen(s) => Refused("a door of its last attempt is still open"),
        (Stopped, Verb.Resume) => new([], [Prepare(s)]),
        (_, Verb.Resume) => Refused("it is not stopped"),
        (Stopped, _) => Refused("it is stopped"),
        (_, Verb.ChangeLimit change) => ChangeLimit(s, change, choice),
        (_, Verb.Say say) => Then(s, verb, new SessionFact.Entered(s.Id, Next(s, Entry.Message, say.Text), midTurn && s.Turning && !s.Summarising ? s.Turn : null), attached),
        (_, Verb.Stop) when s.Result is not null => Refused("it has already handed back"),
        (_, Verb.Stop or Verb.Interrupt) when HandingBack(s) => Refused("it is handing back"),
        (_, Verb.Interrupt) => s.Turning ? new([], [new Do.Interrupt(s.Turn)]) : Refused("no turn of it is running"),
        (_, Verb.Stop) when !s.Resident => Moved(s, Stopped,
            [.. s.Continuing || s.State == Starting && !InBackoff(s) ? [new Do.Close()] : Array.Empty<Do>(), .. Release(s, verb)]),
        (_, Verb.Stop) => Moved(s, Stopped, s.Turning ? new Do.Interrupt(s.Turn) : new Do.Close(DropReports: false)),
        _ => throw new ArgumentException($"{verb} is no verb", nameof(verb)),
    };

    static bool InBackoff(Session s) => s.State == Starting && !s.Resident && s.Cuts > 0;

    static SessionFact.TurnEnded MarkInterrupt(SessionFact.TurnEnded end, Verb? held, bool withdrawn) =>
        held is Verb.Interrupt or Verb.Stop ? end with { InterruptedBy = InterruptSource.Person }
        : withdrawn && end.Reason == "interrupted" ? end with { InterruptedBy = InterruptSource.Withdrawal } : end;

    static Step InterruptEnded(Session s, Verb? held, SessionFact.TurnEnded end, SessionFact.RunClosed? closed = null)
    {
        if (!s.Turning || end.Turn != s.Turn) return Nothing;
        end = MarkInterrupt(end, held, held is null && s.TakenQuestion is not null);
        var partial = Partial(s);
        if (partial is not null) s = Session.Fold(s, partial);
        var after = Session.Fold(s, end);
        SessionFact[] facts = [end, .. Closed(after, closed)];
        Do[] closing = [.. Answered(held is Verb.Interrupt), new Do.Close()];
        var step = closed switch
        {
            null when s.State == Stopped || s.Result is not null => Then(s, held, end),
            { } death when s.Result is not null => HandedBack(Session.Fold(after, death), held, facts),
            _ when HandingBack(s) || s.Waiting.IsEmpty && s.Offered.IsEmpty =>
                Write(s, facts, WaitingOnPerson, [.. closing, .. s.NeedsConsumer ? [new Do.Leave()] : Release(s)]),
            _ => Write(s, facts, Starting, [.. closing, new Do.Leave(), new Do.Admit()]),
        };
        return partial is null ? step : step with { Written = step.Written.Insert(0, partial) };
    }

    /// <summary>Project the fact before deciding what follows in the same unit.</summary>
    static Step Then(Session s, Verb? held, SessionFact fact, bool attached = false, WindowBudget? budget = null, Input.LimitDecided? decision = null)
    {
        var after = Session.Fold(s, fact);
        var cuts = fact is SessionFact.TurnEnded ended ? Cuts(s, ended).ToArray() : [];
        foreach (var cut in cuts) after = Session.Fold(after, cut);
        Do[] answering = held is Verb.Interrupt && fact is SessionFact.TurnEnded ? [new Do.Answer()] : [];
        return (s.State, fact) switch
        {
            (_, SessionFact.TurnEnded) or (WaitingOnPerson, SessionFact.Taken) when HandBack(after) is { } close =>
                HandedBack(after, held, [fact, .. cuts], close),
            (Stopped, SessionFact.TurnEnded) => new([fact, .. cuts], [new Do.Close(DropReports: false)]),
            (_, SessionFact.TurnEnded { Reason: "limited" }) => AtLimit(after, [fact, .. cuts], answering, decision?.Choice, decision?.Steps ?? default),
            (_, SessionFact.RunClosed c) when s.Turning && s.Result is not null => HandedBack(after, held, [.. Closed(s, c)]),
            (Stopped or Done, SessionFact.RunClosed c) => new([.. Closed(s, c)],
                [.. s.Turning ? [new Do.Close()] : Array.Empty<Do>(), .. Release(s, held)]),
            (_, SessionFact.RunClosed c) => Fail(s, held, $"its run ended: {c.Reason}", c),
            (Stopped, SessionFact.ActIntended { Caught: Catch.Seen, Door: null } i) when s.InTurn(i.Act) => new([fact], []),
            (_, SessionFact.ActIntended i) when s.Inactive || !s.InTurn(i.Act) => new([fact, Cut(s, i.Act)], []),
            (_, SessionFact.ActIntended i) => Write(s, [fact], Acted(after), i.Caught == Catch.Decided ? [new Do.Publish(i, 0)] : []),
            (Stopped or Done or Failed, SessionFact.ActEnded) when !s.Resident => new([fact], [.. Release(after, held)]),
            (Stopped, _) => new([fact], []),
            (WaitingOnPerson, SessionFact.Answered or SessionFact.ActEnded) when s.Limits.Wait is not null => new([fact], []),
            (WaitingOnPerson, SessionFact.Entered { Entry.Kind: Entry.Message } or SessionFact.Answered or SessionFact.ActEnded) when s.Resident || attached && s.Idle =>
                new([fact], [new Do.Notify(), .. Answered(held is Verb.Say)]),
            (WaitingOnPerson, SessionFact.Entered) when !s.Resident && HandingBack(s) => new([fact], [new Do.Answer()]),
            (WaitingOnPerson, SessionFact.Entered) when !s.Resident => DoorOpen(s)
                ? Write(s, [fact], Starting, [new Do.Answer(), new Do.Admit()])
                : new([fact], [new Do.Answer(), Prepare(s)]),
            (_, SessionFact.RunOpened or SessionFact.TurnEnded) or (WaitingOnPerson, SessionFact.Deferred) =>
                Between(after, [fact, .. cuts], answering, budget),
            (_, SessionFact.Entered { Turn: { } turn } e) => new([fact], [new Do.Say(turn, e.Entry), .. Answered(held is Verb.Say)]),
            _ => new([fact], [.. Answered(held is Verb.Say)]),
        };
    }

    static Step Between(Session s, SessionFact[] facts, Do[] then, WindowBudget? budget, bool admitted = false)
    {
        if (HandingBack(s) || s.Limits.Wait is not null && s.NextInput is null)
            return Write(s, facts, WaitingOnPerson, admitted ? [.. then, new Do.Leave()] : then);
        // A run can be on its way out before it reports its exit. Only the replacement opens in Starting.
        if (s.Limits.Current is not null && s.Resident && s.State == WaitingOnPerson)
            return new([.. facts], [.. then, new Do.Close(DropReports: false)]);
        if (!s.Resident && !admitted) return Write(s, facts, Starting, [.. then, new Do.Admit()]);
        if (!s.OpeningWork && Compact(s, facts, then, budget) is { } step) return step;
        if (admitted) return Moved(s, Starting, new Do.Open());
        if (s.NextInput is not { } input) return Write(s, facts, WaitingOnPerson, then);
        return Write(s, [.. facts, new SessionFact.TurnStarted(s.Id, s.Run, s.Turn + 1, input.N)], Working,
            [new Do.Turn(s.Turn + 1, input with { Text = Window.Text(input) }), .. then]);
    }

    internal static Do.Prepare Prepare(Session s) => new(s.Attempt + 1, s.Role, s.Place, s.Asked, s.TakenQuestion?.Work);

    static Step Prepared(Session s, Verb? held, SessionFact.Opened opened)
    {
        if (s.Limits.Moving is not null && s.Consumer == opened.Consumer)
            return new([opened], [new Do.Admit()]);
        var settling = s.Inactive && held is not Verb.Resume;
        var state = settling ? s.State : s.Listening ? WaitingOnPerson : s.QueuedAt == 0 ? Starting : Queued;
        return Write(s, [opened, .. FirstEntries(s)], state,
            [.. Answered(held is Verb.Resume), .. s.PendingActs.OrderBy(a => a.Seq).Select(a => new Do.Publish(a.Intent)),
                .. settling ? [] : s.Questions.Select(q => q.Value.Key is { } key
                    ? (Do)new Do.Send(new(q.Key, new Message(RuntimeService.WorkAsk, s.Id) { Key = key })) : new Do.Ask(q.Key)),
                .. s.Listening || s.Busy ? [] : new Do[] { new Do.Admit() }]);
    }

    internal static SessionFact.Entered Continue(Session s) => new(s.Id, Next(s, Entry.Continue, "continue"));

    static IEnumerable<SessionFact.Entered> FirstEntries(Session s)
    {
        if (s.PendingBrief is not { } brief) yield break;
        yield return new(s.Id, Next(null, Entry.Instructions, ""));
        yield return new(s.Id, Next(null, Entry.Brief, brief, 1));
    }

    /// <summary>A death cuts the turn, including its unfinished text and own acts. A retry keeps the attempt for its doors, giving up the run's place.</summary>
    static Step Died(Session s, Verb? held, Input.Died death)
    {
        var report = death.Closed;
        if (s is { Limits.Moving: not null, Resident: true, State: Starting })
            return new([report with { Cause = RunCause.Replacement }], [new Do.Leave(), Prepare(s)]);
        if (s.State == WaitingOnPerson && (death.Closing || s.Limits.Current is not null))
        {
            report = report with { Cause = RunCause.Replacement, Reason = death.Closing ? "parked" : report.Reason };
            var after = Session.Fold(s, report);
            Do leave = s.Limits.Current is not null && after.CanRelease ? new Do.Release() : new Do.Leave();
            return new([report],
                [.. death.Closing ? [] : new Do[] { new Do.Close() }, leave, .. after.NextInput is null ? [] : new Do[] { new Do.Notify() }]);
        }
        if (s.State == Stopped) report = report with { Cause = RunCause.Stop };
        else if (death.Closing || held is Verb.Interrupt || s.State == Done) report = report with { Cause = RunCause.Runtime };
        if (held is Verb.Interrupt && s.Turning) return InterruptEnded(s, held, s.EndTurn("interrupted"), report);
        if (s.Turning && s.TakenQuestion is not null && s.State != Stopped && s.Result is null)
            return InterruptEnded(s, held, s.EndTurn("cut") with { QuestionEnded = true }, report);
        var launchingRetry = !s.Resident && s.State == Starting && s.Continuing;
        if (!(s.Turning || launchingRetry) || s.State == Stopped || s.Result is not null || s.Cuts >= death.Retries)
            return Then(s, held, report);
        return Write(s, [.. Closed(s, report)], Starting,
            [new Do.Close(), new Do.Leave(), new Do.Backoff(s.Attempt, report.Run)]);
    }

    static Entry Next(Session? s, string kind, string text, int offset = 0) =>
        new((s?.Entries.Count ?? 0) + 1 + offset, kind, text);

    static SessionFact.Entered? Partial(Session s) => s.Fragments.IsEmpty ? null : new(s.Id, Next(s, Entry.Partial, string.Concat(s.Fragments)));

    static IEnumerable<SessionFact> Closed(Session s, SessionFact.RunClosed? report = null, RunCause cause = RunCause.Runtime)
    {
        if (s.Turning && Partial(s) is { } partial)
        {
            yield return partial;
            s = Session.Fold(s, partial);
        }
        if (s.Turning) yield return s.EndTurn("cut");
        if (s.Resident || report?.Run > s.Run)
            yield return (report ?? new SessionFact.RunClosed(s.Id, s.Run, "closed by the runtime", cause)) with { Summary = s.Summarising };
        foreach (var cut in Cuts(s)) yield return cut;
    }

    /// <summary>The run's place goes at once. Ending the consumer would interrupt a door still at work.</summary>
    static Do[] Release(Session s, Verb? held = null) => [DoorOpen(s) ? new Do.Leave() : new Do.Release(s.Serves && (s.State == Stopped || held is Verb.Stop)),
        .. Answered(held is Verb.Stop or Verb.ChangeLimit && !s.HasChildren)];

    static Step Fail(Session s, Verb? held, string why, SessionFact.RunClosed? report = null, SessionFact[]? before = null) =>
        s.Ended ? Nothing : FailAfterClose(s, held, why, [.. before ?? [], .. Closed(s, report)]);

    static Step FailAfterClose(Session s, Verb? held, string why, ImmutableArray<SessionFact> facts) => new(
        [.. facts, new SessionFact.Closed(s.Id, Failed: why), new SessionFact.Became(s.Id, Failed, why)],
        [new Do.Close(), .. Release(s), .. held is null ? [] : new Do[] { new Do.Refuse("it failed") }]);

    /// <summary>The facts given, then the state where it changes, then the actions.</summary>
    static Step Write(Session s, SessionFact[] facts, SessionState next, Do[] then) =>
        new([.. facts, .. next == s.State ? [] : new SessionFact[] { new SessionFact.Became(s.Id, next) }], [.. then]);

    static Step Moved(Session s, SessionState next, params Do[] then) => Write(s, [], next, then);

    static Step Refused(string why) => new([], [new Do.Refuse(why)]);

    static Do[] Answered(bool answering) => answering ? [new Do.Answer()] : [];
}
