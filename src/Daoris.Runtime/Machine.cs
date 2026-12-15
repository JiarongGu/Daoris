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
    public sealed record ChangeLimit(ImmutableArray<LimitStep> Steps) : Verb;
}

/// <summary>Events the session receives alongside verbs and run reports.</summary>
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
    internal sealed record LimitDecided(object Cause, MovePlan.Decision Choice, ImmutableArray<LimitStep> Steps = default) : Input;
    public sealed record Died(SessionFact.RunClosed Closed, int Retries, bool Closing = false) : Input;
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
    public sealed record Returned(ActId Act, SessionFact.Closed Close, long? Seq) : Input;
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
    public sealed record Start(string Child) : Do;
    public sealed record Decide(ActId Act, bool Allow, string? Why) : Do;
    public sealed record Result(ActId Act, ActEnd End, string Text) : Do;
    public sealed record Close(bool DropReports = true) : Do;
    public sealed record Leave : Do;
    public sealed record Notify : Do;
    public sealed record Backoff(int Attempt, int Run) : Do;
    public sealed record Release(bool Drain = false) : Do;
    public sealed record Reserve(Input.Offer Offer) : Do;
    public sealed record GiveBack(bool Pause = false) : Do;
    public sealed record ReturnOffer(DateTimeOffset? Wake) : Do
    {
        internal DateTimeOffset? NextPull(Session s, (Input.Park Timer, DateTimeOffset Due)? park, DateTimeOffset now)
        {
            if (park is not { } p || !p.Timer.Matches(s) || Wake is null || p.Due >= Wake) return Wake;
            // A due park for this turn can be behind the returned offer in read order. Let it through.
            return p.Due > now ? p.Due : now;
        }
    }
    public sealed record Reply(string Kind, string Body = "") : Do;
    public sealed record Answer : Do;
    public sealed record Refuse(string Why) : Do;
}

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
    }

    internal static readonly Step Nothing = new([], []);

    /// <summary>The note a cut-off act leaves (note 41).</summary>
    public const string CutOffNote = "this act was cut off; its effect is unknown; look before doing it again";

    static Step Decide(Session? s, Verb? held, object input, bool midTurn, bool attached, WindowBudget? budget, Input.LimitDecided? decision = null) => (s, input) switch
    {
        (null, SessionFact.Requested start) => new([start], [Prepare(Session.Fold(null, start))]),
        ({ } at, Input.Prepared p) => Prepared(at, held, p.Opened),
        ({ } at, Input.Unprepared u) => held is Verb.Resume ? Refused($"it is not prepared: {u.Why}") : Fail(at, held, $"it is not prepared: {u.Why}"),
        (null, _) => input is Verb ? Refused("it names no session of the runtime's") : Nothing,
        ({ } at, Verb verb) => Asked(at, verb, midTurn, attached, decision?.Choice),
        // Detaching abandons started takes. Ending a consumer also ends its calls and its children.
        ({ } at, Input.Shutdown) => new([.. Closed(at)], [new Do.Close(),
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
        ({ } at, Input.Returned r) => at.Open.GetValueOrDefault(r.Act)?.Child != r.Close.Session ? Nothing : Then(at, held, new SessionFact.ActEnded(at.Id, r.Act,
            r.Close.Failed is null ? ActEnd.Done : ActEnd.Refused,
            Next(at, Entry.Answer, $"Helper {r.Close.Session}\n{r.Close.Failed ?? r.Close.Result}") with { Act = r.Act }) { Re = r.Seq }, attached),
        ({ } at, Input.ParentEnded) => Fail(at, held, ParentFailure(at.Parent!)),
        ({ State: Failed }, _) => Nothing,
        ({ State: Done, Resident: true } at, Input.CloseFailed f) => Then(at, held, new SessionFact.RunClosed(at.Id, at.Run, f.Why)),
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
        ({ } at, Input.FromRun { What: Report.ActDone d }) => at.Open.GetValueOrDefault(d.Act) is { Intent.Door: null }
            ? Settled(at, held, Outcome(at, d.Act, ActEnd.Done, d.Result, d.Tokens), [])
            : Fail(at, held, $"the driver broke its card by reporting ActDone for {d.Act.Id} in run {d.Act.Run}, turn {d.Act.Turn}, with no such act of its own open"),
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
            (Stopped, SessionFact.ActIntended { Caught: Catch.Seen, Door: null }) when s.Turning => new([fact], []),
            (_, SessionFact.ActIntended i) when s.Inactive || !s.Turning => new([fact, Cut(s, i.Act)], []),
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
        if (s is { Limits.Moving: not null, Resident: true, State: Starting })
            return new([death.Closed], [new Do.Leave(), Prepare(s)]);
        if (s.State == WaitingOnPerson && (death.Closing || s.Limits.Current is not null))
        {
            var after = Session.Fold(s, death.Closed);
            Do leave = s.Limits.Current is not null && after.CanRelease ? new Do.Release() : new Do.Leave();
            return new([death.Closing ? death.Closed with { Reason = "parked" } : death.Closed],
                [.. death.Closing ? [] : new Do[] { new Do.Close() }, leave, .. after.NextInput is null ? [] : new Do[] { new Do.Notify() }]);
        }
        if (held is Verb.Interrupt && s.Turning) return InterruptEnded(s, held, s.EndTurn("interrupted"), death.Closed);
        if (s.Turning && s.TakenQuestion is not null && s.State != Stopped && s.Result is null)
            return InterruptEnded(s, held, s.EndTurn("cut") with { QuestionEnded = true }, death.Closed);
        var launchingRetry = !s.Resident && s.State == Starting && s.Continuing;
        if (!(s.Turning || launchingRetry) || s.State == Stopped || s.Result is not null || s.Cuts >= death.Retries)
            return Then(s, held, death.Closed);
        return Write(s, [.. Closed(s, death.Closed)], Starting,
            [new Do.Close(), new Do.Leave(), new Do.Backoff(s.Attempt, death.Closed.Run)]);
    }

    static Step Published(Session s, Verb? held, Input.Published publication)
    {
        var (act, answer, recovery) = publication;
        if (!s.Open.TryGetValue(act, out var open)) return Nothing;
        if (open.Intent.Door is null)
        {
            if (s.State == Stopped || answer.Word == Kinds.Ended) return Nothing;
            if (answer.Word is null or Kinds.Released) return new([], [new Do.Decide(act, true, null)]);
            var why = Why(answer);
            return Settled(s, held, Outcome(s, act, ActEnd.Refused, why), [new Do.Decide(act, false, why)]);
        }
        var end = answer.Reply?.Message.Kind == RuntimeService.Done ? ActEnd.Done : ActEnd.Refused;
        var text = answer.Reply?.Message.Text ?? Why(answer);
        Do[] then = s.Receives(act) ? [new Do.Result(act, end, text)] : [];
        if (recovery && answer.Reply is null) return Settled(s, held, Cut(s, act), then, recovery);
        if (end == ActEnd.Done && open.Intent.Door == Session.HelperStart)
        {
            if (s.Inactive) return Settled(s, held, Outcome(s, act, ActEnd.Refused, "the parent has stopped or ended"), [], recovery);
            var helper = Helper.Read(open.Intent.Input);
            var start = new SessionFact.Requested(text, s.Role, s.Place, helper.Brief, helper.Cast, new(s.Id, act), s.Limits.OnLimit);
            return Settled(s, held, start, [new Do.Start(text), .. then], recovery);
        }
        long? question = end == ActEnd.Done && open.Intent.Door == Session.Ask ? answer.Seq : null;
        return Settled(s, held, Outcome(s, act, end, text, question: question), then, recovery);
    }

    internal static string Why(Answer answer) => answer.Reason is null ? answer.Word ?? "" : $"{answer.Word}: {answer.Reason}";

    static SessionFact.ActEnded Outcome(Session s, ActId act, ActEnd end, string text, int? tokens = null, long? question = null) =>
        new(s.Id, act, end, Next(s, Entry.ActResult, text) with { Act = act, Tokens = tokens }, question);

    static Step Settled(Session s, Verb? held, SessionFact fact, Do[] then, bool recovery = false)
    {
        var after = Session.Fold(s, fact);
        if (!after.Turning && s.Result is null && HandBack(after) is { } close)
            return HandedBack(after, held, [fact], close);
        if (recovery && after.State is Starting or Queued && !after.Busy) then = [.. then, new Do.Admit()];
        if (fact is SessionFact.ActEnded { Question: { } id } && !after.Inactive) then = [.. then, new Do.Ask(id)];
        if (after.State == WaitingOnPerson && after.NextInput is not null && !HandingBack(after))
        {
            if (!after.Resident) return Write(s, [fact], Starting, [.. then, new Do.Admit()]);
            if (HandingBack(s)) then = [.. then, new Do.Notify()];
        }
        if (!after.Resident && after.Open.IsEmpty && (after.Inactive || after.Listening && !after.NeedsConsumer))
            then = [.. then, .. Release(after, held)];
        return Write(s, [fact], Acted(after), then);
    }

    static SessionFact.Closed? HandBack(Session s)
    {
        if (s.Ended) return null;
        if (s.Result is not null) return new(s.Id, s.Result);
        if (s.Parent is null || s.EndReason is null or "limited" || s.HeldByPerson || s.State == Stopped
            || !s.Questions.IsEmpty || DoorOpen(s) || !s.Waiting.IsEmpty || !s.Offered.IsEmpty) return null;
        if (s.EndReason == "yielded") return new(s.Id, s.LastText);
        return new(s.Id, Failed: s.EndReason);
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

    static IEnumerable<SessionFact> Closed(Session s, SessionFact.RunClosed? report = null)
    {
        if (s.Turning && Partial(s) is { } partial)
        {
            yield return partial;
            s = Session.Fold(s, partial);
        }
        if (s.Turning) yield return s.EndTurn("cut");
        if (s.Resident || report?.Run > s.Run)
            yield return (report ?? new SessionFact.RunClosed(s.Id, s.Run, "closed by the runtime")) with { Summary = s.Summarising };
        foreach (var cut in Cuts(s)) yield return cut;
    }

    static IEnumerable<SessionFact.CutOff> Cuts(Session s, SessionFact.TurnEnded? turn = null) =>
        s.Open.Values.Where(a => a.Intent.Door is null).OrderBy(a => a.Seq).Select(a => a.Intent.Act)
            .Where(act => turn is null || (act.Run, act.Turn) == (turn.Run, turn.Turn))
            .Select((act, offset) => Cut(s, act, offset));

    static bool DoorOpen(Session s) => s.Open.Values.Any(i => i.Intent.Door is not null);

    static bool HandingBack(Session s) => s.Open.Values.Any(i => i.Intent.Door == Session.HandBack);

    /// <summary>The run's place goes at once. Ending the consumer would interrupt a door still at work.</summary>
    static Do[] Release(Session s, Verb? held = null) => [DoorOpen(s) ? new Do.Leave() : new Do.Release(s.Serves && (s.State == Stopped || held is Verb.Stop)),
        .. Answered(held is Verb.Stop or Verb.ChangeLimit && !s.HasChildren)];

    static Step Fail(Session s, Verb? held, string why, SessionFact.RunClosed? report = null, SessionFact[]? before = null) => s.Ended ? Nothing : new(
        [.. before ?? [], .. Closed(s, report), new SessionFact.Closed(s.Id, Failed: why), new SessionFact.Became(s.Id, Failed, why)],
        [new Do.Close(), .. Release(s), .. held is null ? [] : new Do[] { new Do.Refuse("it failed") }]);

    /// <summary>The facts given, then the state where it changes, then the actions.</summary>
    static Step Write(Session s, SessionFact[] facts, SessionState next, Do[] then) =>
        new([.. facts, .. next == s.State ? [] : new SessionFact[] { new SessionFact.Became(s.Id, next) }], [.. then]);

    static Step Moved(Session s, SessionState next, params Do[] then) => Write(s, [], next, then);

    static Step Refused(string why) => new([], [new Do.Refuse(why)]);

    static Do[] Answered(bool answering) => answering ? [new Do.Answer()] : [];
}
