using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Kernel;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

/// <summary>What the person asks of a session (note 41): a message said to it, its running turn interrupted, the session stopped, or a stopped one resumed.
/// </summary>
public abstract record Verb
{
    public sealed record Say(string Text) : Verb;
    public sealed record Interrupt : Verb;
    public sealed record Stop : Verb;
    public sealed record Resume : Verb;
}

/// <summary>Besides the person's verbs the machine reads how configuration answered a prepare, whether the attempt
/// got a place for a run, a call or action's failure, runtime shutdown, the turn end the runtime writes when an interrupt's wait runs out, what a run made
/// by its number, the end of a dead run's back-off, and the answer to a published act. The fold ends with the session's last fact itself.</summary>
public abstract record Input
{
    public sealed record Prepared(SessionFact.Opened Opened) : Input;
    public sealed record Unprepared(string Why) : Input;
    public sealed record Admission(int Attempt, bool Given) : Input;
    public sealed record Failed(string Why) : Input;
    public sealed record NoSummary(Pressure Pressure, Cast Cast, string Why, SessionFact.RunClosed? Closed = null) : Input;
    public sealed record CloseFailed(string Why) : Input;
    public sealed record Shutdown : Input;
    public sealed record Overdue(SessionFact.TurnEnded Ended) : Input;
    public sealed record FromRun(int Run, object What) : Input;
    public sealed record Died(SessionFact.RunClosed Closed, int Retries, bool Closing = false) : Input;
    public sealed record Retry(int Attempt, int Run) : Input;
    public sealed record Park(int Run, int Turn) : Input;
    public sealed record Wake(string? Kind = null, string Text = "") : Input;
    public sealed record Withdrawn : Input;
    public sealed record Published(ActId Act, Answer Answer) : Input;
    public sealed record Reply(long Question, string End, string Text) : Input;
    public sealed record Returned(ActId Act, SessionFact.Closed Close, long? Seq) : Input;
    public sealed record ParentEnded : Input;
}

/// <summary>What a step has the runtime carry out, in its order: prepare an attempt as the fold names it, ask for its place for a run, open the run, start a
/// turn, give a running turn a message, interrupt it with a deadline, publish an act for the gate to judge (a door's
/// request, or the message of the provider's own act's class), give a running turn a decision or door result, close the run, leave its place while
/// keeping the consumer, wait before a retry, release the attempt, and answer or refuse the verb in hand.</summary>
public abstract record Do
{
    public sealed record Prepare(int Attempt, string Role, Place Place, Cast? Asked) : Do;
    public sealed record Admit : Do;
    public sealed record Open(Pressure? Summary = null, ImmutableArray<EntrySpan> Source = default) : Do;
    public sealed record Turn(int Number, Entry Input) : Do;
    public sealed record Say(int Running, Entry Message) : Do;
    public sealed record Interrupt(int Running) : Do;
    public sealed record Publish(ActId Act) : Do;
    public sealed record Ask(long Question) : Do;
    public sealed record Start(string Child) : Do;
    public sealed record Decide(ActId Act, bool Allow, string? Why) : Do;
    public sealed record Result(ActId Act, ActEnd End, string Text) : Do;
    public sealed record Close(bool DropReports = true) : Do;
    public sealed record Leave : Do;
    public sealed record Notify : Do;
    public sealed record Backoff(int Attempt, int Run) : Do;
    public sealed record Release : Do;
    public sealed record Answer : Do;
    public sealed record Refuse(string Why) : Do;
}

/// <summary>The sessions' state machine (note 41), the one place a session's transitions are decided: from a session as folded, the verb in hand and an
/// input (a verb, the fact the runtime makes of a run's report, or another <see cref="Input"/>), the step: the facts written, in their order, the session's
/// next state among them where it changes, as `session.state`, the one fact the fold reads the state from; then the actions the runtime carries out, which
/// decide nothing. A verb its session's state does not allow is refused with its sentence. A run's reports are read until `run.closed`. An overdue
/// interrupt ends its turn as `interrupted` and closes the run. The gate's decision on an act of the provider's own reaches only its running turn.
/// On refusal the machine writes the outcome with the reason first.</summary>
public static class Machine
{
    public sealed record Step(ImmutableArray<SessionFact> Written, ImmutableArray<Do> Then);

    static readonly Step Nothing = new([], []);

    /// <summary>The note a cut-off act leaves (note 41).</summary>
    public const string CutOffNote = "this act was cut off; its effect is unknown; look before doing it again";

    /// <summary>The step an input comes to, the verb in hand <paramref name="held"/> (a verb is taken into hand as it comes); a message said goes to the
    /// running turn where <paramref name="midTurn"/>, its run's card, says it takes one.</summary>
    public static Step On(Session? s, Verb? held, object input, bool midTurn = false, bool attached = false, WindowBudget? budget = null,
        bool closing = false) => (s, input) switch
    {
        (null, SessionFact.Requested start) => new([start], [Prepare(Session.Fold(null, start))]),
        ({ } at, Input.Prepared p) => Write(at, [p.Opened, .. FirstEntries(at)], PreparedState(at),
            [.. Answered(held is Verb.Resume), .. at.Questions.Keys.Select(q => new Do.Ask(q)),
                .. at.Listening ? [] : new Do[] { new Do.Admit() }]),
        ({ } at, Input.Unprepared u) => held is Verb.Resume ? Refused($"it is not prepared: {u.Why}") : Fail(at, held, $"it is not prepared: {u.Why}"),
        (null, _) => input is Verb ? Refused("it names no session of the runtime's") : Nothing,
        ({ } at, Verb verb) => Asked(at, verb, midTurn, attached),
        ({ } at, SessionFact last) => Recover(at, last),
        ({ } at, Input.Shutdown) => new([.. Closed(at)], [new Do.Close(), new Do.Release()]),
        (_, Input.Park or Input.Wake) when closing => Nothing,
        ({ } at, Input.Park p) => at.Parkable && (p.Run, p.Turn) == (at.Run, at.Turn)
            ? new([], [new Do.Close(DropReports: false)]) : Nothing,
        ({ } at, Input.Wake w) => at.Idle ? Wake(at, w, budget) : Nothing,
        ({ State: Stopped or Done or Failed }, Input.Withdrawn) => Nothing,
        ({ Summarising: true } at, Input.Withdrawn) =>
            EndSummary(at, held, budget!, at.EndTurn("interrupted", "question withdrawn"), withdrawn: true),
        ({ Turning: true } at, Input.Withdrawn) => held is Verb.Stop or Verb.Interrupt ? Nothing : new([], [new Do.Interrupt(at.Turn)]),
        ({ } at, Input.Withdrawn) => Moved(at, WaitingOnPerson, [new Do.Close(), .. Withdraw(at)]),
        ({ } at, Input.Published p) => Published(at, held, p.Act, p.Answer),
        ({ } at, Input.Reply r) => !at.Questions.ContainsKey(r.Question) ? Nothing : Then(at, held, new SessionFact.Answered(at.Id, r.Question, r.End,
            Next(at, Entry.Answer, FormattableString.Invariant($"Answer to {r.Question}\n{r.Text}"))), attached),
        ({ } at, Input.Returned r) => at.Open.GetValueOrDefault(r.Act)?.Child != r.Close.Session ? Nothing : Then(at, held, new SessionFact.ActEnded(at.Id, r.Act,
            r.Close.Failed is null ? ActEnd.Done : ActEnd.Refused,
            Next(at, Entry.Answer, $"Helper {r.Close.Session}\n{r.Close.Failed ?? r.Close.Result}") with { Act = r.Act }), attached),
        ({ Close: not null } or { State: Done or Failed }, Input.ParentEnded or Input.Failed) => Nothing,
        ({ } at, Input.ParentEnded) => Fail(at, held, $"parent session {at.Parent!.Session} ended or stopped"),
        ({ State: Failed }, _) => Nothing,
        ({ State: Done } at, Input.CloseFailed f) => Then(at, held, new SessionFact.RunClosed(at.Id, at.Run, f.Why)),
        ({ Close: not null }, Input.CloseFailed) => Nothing,
        ({ } at, Input.CloseFailed f) => Fail(at, held, f.Why),
        ({ } at, Input.Failed f) => Fail(at, held, f.Why),
        ({ } at, Input.Retry r) => InBackoff(at) && (at.Attempt, at.Run) == (r.Attempt, r.Run)
            ? new(at.Continuing ? [] : [Continue(at)], [new Do.Admit()]) : Nothing,
        ({ } at, Input.Admission a) when a.Attempt != at.Attempt || at.State is not (Starting or Queued) => Nothing,
        ({ } at, Input.Admission { Given: false }) => Moved(at, Queued),
        ({ } at, Input.Admission) => Between(at, [], [], budget, admitted: true),
        ({ } at, Input.FromRun r) when r.Run != (at.Resident ? at.Run : at.Run + 1) => Nothing,
        ({ } at, Input.NoSummary missing) => new(
            [.. missing.Closed is { } closed ? new SessionFact[] { closed with { Summary = true } } : [],
                new SessionFact.Trimmed(at.Id, missing.Closed?.Run, at.Turn, "summary", missing.Pressure, [],
                    Cast: missing.Cast, Failed: missing.Why)], [new Do.Close(), new Do.Open()]),
        ({ } at, Input.FromRun { What: SessionFact.RunOpened { Summary: not null } summary }) => StartSummary(at, summary),
        ({ Summarising: true, State: not Stopped } at, Input.FromRun { What: Input.Died death }) =>
            EndSummary(at, held, budget!, at.EndTurn("cut", death.Closed.Reason), death.Closed),
        ({ Summarising: true } at, Input.FromRun { What: Input.Failed error }) => at.State == Stopped
            ? InterruptEnded(at, held, at.EndTurn("interrupted", error.Why))
            : EndSummary(at, held, budget!, at.EndTurn("providerFailed", error.Why)),
        ({ Summarising: true, State: not Stopped } at, Input.FromRun { What: SessionFact.TurnEnded end }) =>
            EndSummary(at, held, budget!, end),
        ({ Summarising: true, State: not Stopped } at, Input.FromRun { What: Input.Overdue due }) when due.Ended.Turn == at.Turn =>
            EndSummary(at, held, budget!, due.Ended),
        ({ } at, Input.FromRun { What: Input.Died d }) => Died(at, held, d),
        ({ } at, Input.FromRun { What: Input.Failed f }) => Fail(at, held, f.Why),
        ({ Turning: false }, Input.FromRun { What: SessionFact.TurnEnded }) => Nothing,
        ({ Resident: false, State: Starting } at, Input.FromRun { What: not SessionFact.RunOpened }) => Fail(at, held, "its run's first report was not Ready"),
        ({ } at, Input.FromRun { What: Input.Overdue o }) => InterruptEnded(at, held, o.Ended),
        ({ } at, Input.FromRun { What: Report.Text t }) => Then(at, held,
            new SessionFact.Entered(at.Id, Next(at, at.Summarising ? Entry.Summary : Entry.Said, t.Said) with { Tokens = t.Tokens })),
        ({ } at, Input.FromRun { What: Report.Thought t }) => Then(at, held, new SessionFact.Entered(at.Id, Next(at, Entry.Thought, t.Content) with { Tokens = t.Tokens })),
        ({ } at, Input.FromRun { What: Report.ActDone d }) => at.Open.GetValueOrDefault(d.Act) is { Intent.Door: null }
            ? Outcome(at, held, d.Act, ActEnd.Done, d.Result, d.Tokens)
            : Fail(at, held, $"the driver broke its card by reporting ActDone for {d.Act.Id} in run {d.Act.Run}, turn {d.Act.Turn}, with no such act of its own open"),
        ({ } at, Input.FromRun { What: SessionFact.Deferred d }) when !at.Offered.Contains(d.Entry) =>
            Fail(at, held, $"the driver broke its card by reporting SayNotTaken for entry {d.Entry} with no offer pending"),
        ({ } at, Input.FromRun { What: SessionFact.Taken t }) when !at.Offered.Contains(t.Entry) =>
            Fail(at, held, $"the driver broke its card by reporting SayTaken for entry {t.Entry} with no offer pending"),
        ({ } at, Input.FromRun { What: SessionFact fact }) => Then(at, held, fact, budget: budget),
        _ => throw new ArgumentException($"{input} is no input the machine reads", nameof(input)),
    };

    /// <summary>A verb: refused where its session's state does not allow it; otherwise carried out, and answered once it is. A say is an entry, given to the
    /// running turn or waiting as a turn's input, which starts one where the session waits on the person. An interrupt asks the running turn to end and is
    /// answered at its end. A hand-back in progress wins over a stop or interrupt. Otherwise a stop before hand-back is decided as it is read. A running turn is
    /// interrupted, its end waited for no longer than the policy says, a resident run closed, a queued attempt released. A resume prepares the next attempt
    /// from what the fold keeps.</summary>
    static Step Asked(Session s, Verb verb, bool midTurn, bool attached) => (s.State, verb) switch
    {
        (Done, _) => Refused("it is done"),
        (Failed, _) => Refused("it failed"),
        (Stopped, Verb.Resume) when DoorOpen(s) => Refused("a door of its last attempt is still open"),
        (Stopped, Verb.Resume) => new([], [Prepare(s)]),
        (_, Verb.Resume) => Refused("it is not stopped"),
        (Stopped, _) => Refused("it is stopped"),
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

    static Step InterruptEnded(Session s, Verb? held, SessionFact.TurnEnded end, SessionFact.RunClosed? closed = null)
    {
        if (!s.Turning || end.Turn != s.Turn) return Nothing;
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

    /// <summary>A fact, then what follows from it. A turn that ends with a result handed back closes the session, a stop in hand refused since the hand-back
    /// won; one that ends while the session is stopped closes its run. A session takes the oldest waiting input at run open, turn end or wake.
    /// A turn's end cuts off its own acts and answers an interrupt in hand.
    /// A run's close cuts off any remaining own acts, gives up its place and answers a stop. The last door to answer releases an ended attempt.
    /// Only a running turn publishes an act the card calls decided. A session working
    /// while an act is open is acting, and acting while none is, working. A stopped session starts nothing.</summary>
    static Step Then(Session s, Verb? held, SessionFact fact, bool attached = false, WindowBudget? budget = null)
    {
        var after = Session.Fold(s, fact);
        var cuts = fact is SessionFact.TurnEnded ended ? Cuts(s, ended).ToArray() : [];
        foreach (var cut in cuts) after = Session.Fold(after, cut);
        Do[] answering = held is Verb.Interrupt && fact is SessionFact.TurnEnded ? [new Do.Answer()] : [];
        return (s.State, fact) switch
        {
            (_, SessionFact.TurnEnded) or (WaitingOnPerson, SessionFact.Taken) when HandBack(after, held) is { } close =>
                HandedBack(after, held, [fact, .. cuts], close),
            (Stopped, SessionFact.TurnEnded) => new([fact, .. cuts], [new Do.Close(DropReports: false)]),
            (_, SessionFact.RunClosed c) when s.Turning && s.Result is not null => HandedBack(after, held, [.. Closed(s, c)]),
            (Stopped or Done, SessionFact.RunClosed c) => new([.. Closed(s, c)],
                [.. s.Turning ? [new Do.Close()] : Array.Empty<Do>(), .. Release(s, held)]),
            (_, SessionFact.RunClosed c) => Fail(s, held, $"its run ended: {c.Reason}", c),
            (_, SessionFact.ActIntended i) when !s.Turning => new([fact, Cut(s, i.Act)], []),
            (_, SessionFact.ActIntended i) => Write(s, [fact], Acted(after), i.Caught == Catch.Decided ? [new Do.Publish(i.Act)] : []),
            (Stopped or Done or Failed, SessionFact.ActEnded) when !s.Resident => new([fact], [.. Release(after, held)]),
            (Stopped, _) => new([fact], []),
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

    static Step Wake(Session s, Input.Wake wake, WindowBudget? budget)
    {
        if (wake.Kind is null) return s.Waiting.IsEmpty ? Nothing : Between(s, [], [], budget);
        var fact = new SessionFact.Entered(s.Id, Next(s, wake.Kind, wake.Text));
        return Between(Session.Fold(s, fact), [fact], [], budget);
    }

    static Step Between(Session s, SessionFact[] facts, Do[] then, WindowBudget? budget, bool admitted = false)
    {
        if (HandingBack(s)) return Write(s, facts, WaitingOnPerson, admitted ? [.. then, new Do.Leave()] : then);
        if (!s.Resident && !admitted) return Write(s, facts, Starting, [.. then, new Do.Admit()]);
        if (budget is not null && (facts.FirstOrDefault() is not SessionFact.RunOpened opened
            || opened.Next != s.NextInput?.N || opened.Window.Sum(span => span.Last - span.First + 1) != s.Delivered.Count))
        {
            var window = s.Assemble(budget.Seeding);
            var (changes, summary) = budget.Plan(s, window);
            if (summary is not null || !changes.IsEmpty)
                return Write(s, [.. facts, .. Closed(s, new SessionFact.RunClosed(s.Id, s.Run, "compaction")), .. changes], Starting,
                    [.. then, .. s.Resident ? [new Do.Close()] : Array.Empty<Do>(), summary ?? new Do.Open()]);
            if (RunPlan.Excess(window, s.NextInput, budget.Limit, s.Live) is { } why)
            {
                var failure = Fail(s, null, why);
                return new([.. facts, .. failure.Written], [.. then, .. failure.Then]);
            }
        }
        if (admitted) return Moved(s, Starting, new Do.Open());
        if (s.Waiting.IsEmpty) return Write(s, facts, WaitingOnPerson, then);
        var input = s.Entries[s.Waiting[0] - 1];
        return Write(s, [.. facts, new SessionFact.TurnStarted(s.Id, s.Run, s.Turn + 1, input.N)], Working,
            [new Do.Turn(s.Turn + 1, input with { Text = Window.Text(input) }), .. then]);
    }

    static Step StartSummary(Session s, SessionFact.RunOpened opening)
    {
        var prompt = RunPlan.Prompt(s.Entries.Count + 1);
        return Write(s, [opening, new SessionFact.Entered(s.Id, prompt), new SessionFact.TurnStarted(s.Id, opening.Run, s.Turn + 1, prompt.N)],
            Working, [new Do.Turn(s.Turn + 1, prompt)]);
    }

    static Do[] Withdraw(Session s) => s.Waiting.Count > 1 ? [new Do.Leave(), new Do.Notify()] : [new Do.Leave()];

    static Step EndSummary(Session s, Verb? held, WindowBudget budget, SessionFact.TurnEnded end, SessionFact.RunClosed? closed = null,
        bool withdrawn = false)
    {
        var change = budget.Finish(s, s.Runs[^1], end);
        var partial = Partial(s);
        if (partial is not null) s = Session.Fold(s, partial);
        return Write(s, [.. partial is null ? [] : new SessionFact[] { partial }, end, .. Cuts(s, end), change,
            (closed ?? new SessionFact.RunClosed(s.Id, s.Run, "summary")) with { Summary = true }], withdrawn ? WaitingOnPerson : Starting,
            [.. Answered(held is Verb.Interrupt), new Do.Close(), .. withdrawn ? Withdraw(s) : [new Do.Open()]]);
    }

    internal static Do.Prepare Prepare(Session s) => new(s.Attempt + 1, s.Role, s.Place, s.Asked);

    static SessionState PreparedState(Session s) => s.Listening ? WaitingOnPerson : s.QueuedAt == 0 ? Starting : Queued;

    static SessionFact.Entered Continue(Session s) => new(s.Id, Next(s, Entry.Continue, "continue"));

    static IEnumerable<SessionFact.Entered> FirstEntries(Session s)
    {
        if (s.PendingBrief is not { } brief) yield break;
        if (s.Entries.IsEmpty) yield return new(s.Id, Next(null, Entry.Instructions, ""));
        yield return new(s.Id, Next(null, Entry.Brief, brief, 1));
    }

    /// <summary>The last fact is already folded. Finish only what it left unwritten. A lost run has no driver to call and no consumer to release.</summary>
    static Step Recover(Session s, SessionFact last)
    {
        var written = ImmutableArray.CreateBuilder<SessionFact>();
        void Add(SessionFact fact)
        {
            written.Add(fact);
            s = Session.Fold(s, fact);
        }

        if (s.Attempt > 0)
            foreach (var entry in FirstEntries(s)) Add(entry);
        var state = last switch
        {
            _ when s.Close is { } close => close.Fact.Failed is null ? Done : Failed,
            _ when s.Summarising && s.State is not (Stopped or Done or Failed) => s.Waiting.IsEmpty ? WaitingOnPerson : Starting,
            SessionFact.Opened => PreparedState(s),
            SessionFact.Entered { Entry.Kind: Entry.Instructions or Entry.Brief } => Starting,
            SessionFact.TurnStarted => Working,
            SessionFact.ActIntended or SessionFact.ActEnded => Acted(s),
            SessionFact.RunOpened or SessionFact.TurnEnded or SessionFact.CutOff or SessionFact.RunClosed or SessionFact.Trimmed
                when !s.Turning && s.Cuts == 0 && s.PendingFailure is null && HandBack(s) is null && s.State is not (Stopped or Done or Failed)
                    && (s.Resident || s.State is Working or Acting)
                => s.Waiting.IsEmpty ? WaitingOnPerson : Starting,
            _ => s.State,
        };
        if (state != s.State) Add(new SessionFact.Became(s.Id, state, s.Close?.Fact.Failed));
        foreach (var fact in Closed(s, new SessionFact.RunClosed(s.Id, s.Run, "lost"), doors: true)) Add(fact);
        if (s.PendingFailure is { } why)
        {
            Add(new SessionFact.Closed(s.Id, Failed: why));
            Add(new SessionFact.Became(s.Id, Failed, why));
        }
        else if (HandBack(s) is { } close && s.State is not (Done or Failed))
        {
            Add(close);
            Add(new SessionFact.Became(s.Id, close.Failed is null ? Done : Failed, close.Failed));
        }
        else if (s.TakenQuestion.HasValue && s.State is not (Stopped or Done or Failed))
            Add(new SessionFact.Became(s.Id, WaitingOnPerson));

        if (s.State is Stopped or Done or Failed || s.Listening && !s.NeedsConsumer)
            return new(written.ToImmutable(), []);
        if ((s.State is Working or Acting || s.Cuts > 0) && !s.Continuing) Add(Continue(s));
        return new(written.ToImmutable(), [Prepare(s)]);
    }

    /// <summary>A death cuts the turn, including its unfinished text and own acts. A retry keeps the attempt for its doors, giving up the run's place.</summary>
    static Step Died(Session s, Verb? held, Input.Died death)
    {
        if (death.Closing && s.State == WaitingOnPerson)
            return new([death.Closed with { Reason = "parked" }], [new Do.Leave()]);
        if (held is Verb.Interrupt && s.Turning) return InterruptEnded(s, held, s.EndTurn("interrupted"), death.Closed);
        if (s.Turning && s.TakenQuestion.HasValue && s.State != Stopped && s.Result is null)
            return InterruptEnded(s, held, s.EndTurn("cut"), death.Closed);
        var launchingRetry = !s.Resident && s.State == Starting && s.Continuing;
        if (!(s.Turning || launchingRetry) || s.State == Stopped || s.Result is not null || s.Cuts >= death.Retries)
            return Then(s, held, death.Closed);
        return Write(s, [.. Closed(s, death.Closed)], Starting,
            [new Do.Close(), new Do.Leave(), new Do.Backoff(s.Attempt, death.Closed.Run)]);
    }

    static Step Published(Session s, Verb? held, ActId act, Answer answer)
    {
        if (!s.Open.TryGetValue(act, out var open)) return Nothing;
        if (open.Intent.Door is null)
        {
            if (s.State == Stopped || answer.Word == Kinds.Ended) return Nothing;
            if (answer.Word is null or Kinds.Released) return new([], [new Do.Decide(act, true, null)]);
            var why = Why(answer);
            return Outcome(s, held, act, ActEnd.Refused, why, null, new Do.Decide(act, false, why));
        }
        var end = answer.Reply?.Message.Kind == RuntimeService.Done ? ActEnd.Done : ActEnd.Refused;
        var text = answer.Reply?.Message.Text ?? Why(answer);
        if (end == ActEnd.Done && open.Intent.Door == Session.HelperStart)
        {
            if (s.State is Stopped or Done or Failed) return Outcome(s, held, act, ActEnd.Refused, "the parent has stopped or ended", null);
            var helper = Helper.Read(open.Intent.Input);
            var start = new SessionFact.Requested(text, s.Role, s.Place, helper.Brief, helper.Cast, new(s.Id, act));
            Do[] actions = [new Do.Start(text), .. s.Receives(act) ? [new Do.Result(act, end, text)] : Array.Empty<Do>()];
            return Settled(s, held, start, actions);
        }
        return Outcome(s, held, act, end, text, null, s.Receives(act) ? new Do.Result(act, end, text) : null,
            end == ActEnd.Done && open.Intent.Door == Session.Ask ? answer.Seq : null);
    }

    internal static string Why(Answer answer) => answer.Reason is null ? answer.Word ?? "" : $"{answer.Word}: {answer.Reason}";

    static Step Outcome(Session s, Verb? held, ActId act, ActEnd end, string text, int? tokens, Do? action = null, long? question = null)
    {
        var fact = new SessionFact.ActEnded(s.Id, act, end, Next(s, Entry.ActResult, text) with { Act = act, Tokens = tokens }, question);
        Do[] then = action is null ? [] : [action];
        if (question is { } id) then = [.. then, new Do.Ask(id)];
        return Settled(s, held, fact, then);
    }

    static Step Settled(Session s, Verb? held, SessionFact fact, Do[] then)
    {
        var after = Session.Fold(s, fact);
        if (!after.Turning && s.Result is null && s.State is not (Done or Failed) && HandBack(after, held) is { } close)
            return HandedBack(after, held, [fact], close);
        if (after.State == WaitingOnPerson && !after.Waiting.IsEmpty && !HandingBack(after))
        {
            if (!after.Resident) return Write(s, [fact], Starting, [.. then, new Do.Admit()]);
            if (HandingBack(s)) then = [.. then, new Do.Notify()];
        }
        if (!after.Resident && after.Open.IsEmpty && (after.State is Stopped or Done or Failed || after.Listening && !after.NeedsConsumer))
            then = Release(after, held);
        return Write(s, [fact], Acted(after), then);
    }

    static SessionFact.Closed? HandBack(Session s, Verb? held = null)
    {
        if (s.Result is not null) return new(s.Id, s.Result);
        if (s.Parent is null || s.EndReason is null || s.State is Stopped or Done or Failed
            || !s.Questions.IsEmpty || DoorOpen(s) || !s.Waiting.IsEmpty || !s.Offered.IsEmpty) return null;
        if (s.EndReason == "yielded") return new(s.Id, s.LastText);
        return held is Verb.Interrupt || s is { State: WaitingOnPerson, EndReason: "interrupted" } ? null : new(s.Id, Failed: s.EndReason);
    }

    static Step HandedBack(Session s, Verb? held, SessionFact[] facts, SessionFact.Closed? close = null) =>
        close?.Failed is { } why ? Fail(s, held, why, before: facts) :
        Write(s, [.. facts, close ?? new SessionFact.Closed(s.Id, s.Result)], Done,
            [.. Answered(held is Verb.Interrupt), new Do.Close(DropReports: !s.Resident), .. s.Resident ? [] : Release(s),
                .. held is Verb.Stop ? [new Do.Refuse("it has already handed back")] : Array.Empty<Do>()]);

    /// <summary>The state an act's intent or outcome leaves: working, an act open, is acting, and acting, none open, working; any other state stays.</summary>
    static SessionState Acted(Session after) => after.State switch
    {
        Working when after.Busy => Acting,
        Acting when !after.Busy => Working,
        var same => same,
    };

    static Entry Next(Session? s, string kind, string text, int offset = 0) =>
        new((s?.Entries.Count ?? 0) + 1 + offset, kind, text);

    static SessionFact.CutOff Cut(Session s, ActId act, int offset = 0) => new(s.Id, act, Next(s, Entry.CutOff, CutOffNote, offset));

    static SessionFact.Entered? Partial(Session s) => s.Fragments.IsEmpty ? null : new(s.Id, Next(s, Entry.Partial, string.Concat(s.Fragments)));

    static IEnumerable<SessionFact> Closed(Session s, SessionFact.RunClosed? report = null, string? failed = null, bool doors = false)
    {
        if (s.Turning)
        {
            if (Partial(s) is { } partial)
            {
                yield return partial;
                s = Session.Fold(s, partial);
            }
            yield return s.EndTurn("cut", failed: failed);
        }
        if (s.Resident || report?.Run > s.Run)
            yield return (report ?? new SessionFact.RunClosed(s.Id, s.Run, "closed by the runtime")) with { Failed = failed, Summary = s.Summarising };
        foreach (var cut in Cuts(s, doors: doors)) yield return cut;
    }

    static IEnumerable<SessionFact.CutOff> Cuts(Session s, SessionFact.TurnEnded? turn = null, bool doors = false)
    {
        var offset = 0;
        foreach (var open in s.Open.Values.OrderBy(i => i.Seq))
        {
            var act = open.Intent.Act;
            if (open.Child is null && (doors || open.Intent.Door is null) && (turn is null || (act.Run, act.Turn) == (turn.Run, turn.Turn)))
                yield return Cut(s, act, offset++);
        }
    }

    static bool DoorOpen(Session s) => s.Open.Values.Any(i => i.Intent.Door is not null);

    static bool HandingBack(Session s) => s.Open.Values.Any(i => i.Intent.Door == Session.HandBack);

    /// <summary>The run's place goes at once. Ending the consumer would interrupt a door still at work.</summary>
    static Do[] Release(Session s, Verb? held = null) => [DoorOpen(s) ? new Do.Leave() : new Do.Release(), .. Answered(held is Verb.Stop && !s.HasChildren)];

    static Step Fail(Session s, Verb? held, string why, SessionFact.RunClosed? report = null, SessionFact[]? before = null) => new(
        [.. before ?? [], .. Closed(s, report, why), new SessionFact.Closed(s.Id, Failed: why), new SessionFact.Became(s.Id, Failed, why)],
        [new Do.Close(), .. Release(s), .. held is null ? [] : new Do[] { new Do.Refuse("it failed") }]);

    /// <summary>The facts given, then the state where it changes, then the actions.</summary>
    static Step Write(Session s, SessionFact[] facts, SessionState next, Do[] then) =>
        new([.. facts, .. next == s.State ? [] : new SessionFact[] { new SessionFact.Became(s.Id, next) }], [.. then]);

    static Step Moved(Session s, SessionState next, params Do[] then) => Write(s, [], next, then);

    static Step Refused(string why) => new([], [new Do.Refuse(why)]);

    static Do[] Answered(bool answering) => answering ? [new Do.Answer()] : [];
}
