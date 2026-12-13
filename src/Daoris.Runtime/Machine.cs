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

/// <summary>What the runtime is told besides the person's verbs and the facts it makes of its runs' reports: an attempt prepared, as `session.opened`
/// tells it, with the brief at the first; one configuration refused, and why; an attempt's place for a run, given or to wait for; a failure, a call's or the
/// runtime's own carrying out of an action; a stop's wait for its turn's end run out, with the end the runtime writes; what a run made, by its number;
/// and the answer to a published act.</summary>
public abstract record Input
{
    public sealed record Prepared(SessionFact.Opened Opened, string? Brief) : Input;
    public sealed record Unprepared(string Session, int Attempt, string Why) : Input;
    public sealed record Admission(int Attempt, bool Given) : Input;
    public sealed record Failed(string Why) : Input;
    public sealed record Shutdown : Input;
    public sealed record Overdue(SessionFact.TurnEnded Ended) : Input;
    public sealed record FromRun(int Run, object What) : Input;
    public sealed record Published(ActId Act, Answer Answer) : Input;
}

/// <summary>What a step has the runtime carry out, in its order: prepare an attempt as the fold names it, ask for its place for a run, open the run, start a
/// turn, give a running turn a message, interrupt it (a stop's wait for its end bounded by the policy), publish an act for the gate to judge (a door's
/// request, or the message of the provider's own act's class), tell the run an act of the provider's own is allowed or refused with the reason, give the run
/// a door's act's result, close the run, release the attempt, and answer or refuse the verb in hand.</summary>
public abstract record Do
{
    public sealed record Prepare(int Attempt, string Role, Place Place, Cast? Asked, string? Brief = null) : Do;
    public sealed record Admit : Do;
    public sealed record Open : Do;
    public sealed record Turn(int Number, Entry Input) : Do;
    public sealed record Say(int Running, Entry Message) : Do;
    public sealed record Interrupt(int Running, bool Bounded = false) : Do;
    public sealed record Publish(ActId Act) : Do;
    public sealed record Decide(ActId Act, bool Allow, string? Why) : Do;
    public sealed record Result(ActId Act, ActEnd End, string Text) : Do;
    public sealed record Close : Do;
    public sealed record Leave : Do;
    public sealed record Release : Do;
    public sealed record Answer : Do;
    public sealed record Refuse(string Why) : Do;
}

/// <summary>The sessions' state machine (note 41), the one place a session's transitions are decided: from a session as folded, the verb in hand and an
/// input (a verb, the fact the runtime makes of a run's report, or another <see cref="Input"/>), the step: the facts written, in their order, the session's
/// next state among them where it changes, as `session.state`, the one fact the fold reads the state from; then the actions the runtime carries out, which
/// decide nothing. A verb its session's state does not allow is refused with its sentence. What a run made is read only while that run is the session's:
/// opened, or opening. A stop's wait run out, its turn still running, is that turn's end, `interrupted`, as the runtime writes it. The gate's decision on an
/// act of the provider's own tells the run: allowed, the provider does it; refused, its outcome is written refused with the reason first.</summary>
public static class Machine
{
    public sealed record Step(ImmutableArray<SessionFact> Written, ImmutableArray<Do> Then);

    static readonly Step Nothing = new([], []);

    /// <summary>The note a cut-off act leaves (note 41).</summary>
    public const string CutOffNote = "this act was cut off; its effect is unknown; look before doing it again";

    /// <summary>The step an input comes to, the verb in hand <paramref name="held"/> (a verb is taken into hand as it comes); a message said goes to the
    /// running turn where <paramref name="midTurn"/>, its run's card, says it takes one.</summary>
    public static Step On(Session? s, Verb? held, object input, bool midTurn = false) => (s, input) switch
    {
        (null, Input.Prepared p) => new([p.Opened, new SessionFact.Entered(p.Opened.Session, Next(null, Entry.Instructions, "")),
            new SessionFact.Entered(p.Opened.Session, Next(null, Entry.Brief, p.Brief ?? "", 1)),
            new SessionFact.Became(p.Opened.Session, Starting)], [new Do.Admit()]),
        ({ } at, Input.Prepared p) => new([p.Opened, new SessionFact.Became(at.Id, Starting)], [.. Answered(held is Verb.Resume), new Do.Admit()]),
        (null, Input.Unprepared u) => new([new SessionFact.Closed(u.Session, Failed: $"it is not prepared: {u.Why}"),
            new SessionFact.Became(u.Session, Failed, $"it is not prepared: {u.Why}")], []),
        (_, Input.Unprepared u) => Refused($"it is not prepared: {u.Why}"),
        (null, _) => input is Verb ? Refused("it names no session of the runtime's") : Nothing,
        ({ } at, Verb verb) => Asked(at, verb, midTurn),
        ({ } at, Input.Shutdown) => new([.. Closed(at)], [new Do.Close(), new Do.Release()]),
        ({ } at, Input.Published p) => Published(at, held, p.Act, p.Answer),
        ({ State: Failed }, _) => Nothing,
        ({ State: Done }, Input.Failed) => Nothing,
        ({ } at, Input.Failed f) => Fail(at, held, f.Why),
        ({ } at, Input.Admission a) when a.Attempt != at.Attempt || at.State is not (Starting or Queued) => Nothing,
        ({ } at, Input.Admission { Given: false }) => Moved(at, Queued),
        ({ } at, Input.Admission) => Moved(at, Starting, new Do.Open()),
        ({ } at, Input.FromRun r) when r.Run != (at.Resident ? at.Run : at.Run + 1) => Nothing,
        ({ Resident: false, State: Starting } at, Input.FromRun { What: not SessionFact.RunOpened }) => Fail(at, held, "its run's first report was not Ready"),
        ({ } at, Input.FromRun { What: Input.Failed f }) => Fail(at, held, f.Why),
        ({ } at, Input.FromRun { What: Input.Overdue o }) => at.Turning ? Then(at, held, o.Ended) : Nothing,
        ({ } at, Input.FromRun { What: Report.Text t }) => Then(at, held, new SessionFact.Entered(at.Id, Next(at, Entry.Said, t.Said))),
        ({ } at, Input.FromRun { What: Report.ActDone d }) => at.Open.GetValueOrDefault(d.Act) is { Intent.Door: null }
            ? Outcome(at, held, d.Act, ActEnd.Done, d.Result)
            : Fail(at, held, $"the driver broke its card by reporting ActDone for {d.Act.Id} in run {d.Act.Run}, turn {d.Act.Turn}, with no such act of its own open"),
        ({ } at, Input.FromRun { What: SessionFact fact }) => Then(at, held, fact),
        _ => throw new ArgumentException($"{input} is no input the machine reads", nameof(input)),
    };

    /// <summary>A verb: refused where its session's state does not allow it; otherwise carried out, and answered once it is. A say is an entry, given to the
    /// running turn or waiting as a turn's input, which starts one where the session waits on the person. An interrupt asks the running turn to end and is
    /// answered at its end. A hand-back in progress wins over a stop or interrupt. Otherwise a stop before hand-back is decided as it is read. A running turn is
    /// interrupted, its end waited for no longer than the policy says, a resident run closed, a queued attempt released. A resume prepares the next attempt
    /// from what the fold keeps.</summary>
    static Step Asked(Session s, Verb verb, bool midTurn) => (s.State, verb) switch
    {
        (Done, _) => Refused("it is done"),
        (Failed, _) => Refused("it failed"),
        (Stopped, Verb.Resume) when DoorOpen(s) => Refused("a door of its last attempt is still open"),
        (Stopped, Verb.Resume) => new([], [new Do.Prepare(s.Attempt + 1, s.Role, s.Place, s.Asked)]),
        (_, Verb.Resume) => Refused("it is not stopped"),
        (Stopped, _) => Refused("it is stopped"),
        (_, Verb.Say say) => Then(s, verb, new SessionFact.Entered(s.Id, Next(s, Entry.Message, say.Text), midTurn && s.Turning ? s.Turn : null)),
        (_, Verb.Stop) when s.Result is not null => Refused("it has already handed back"),
        (_, Verb.Stop or Verb.Interrupt) when s.Open.Values.Any(i => i.Intent.Door == Session.HandBack) => Refused("it is handing back"),
        (_, Verb.Interrupt) => s.Turning ? new([], [new Do.Interrupt(s.Turn)]) : Refused("no turn of it is running"),
        (Queued, Verb.Stop) => Moved(s, Stopped, new Do.Release(), new Do.Answer()),
        (_, Verb.Stop) => Moved(s, Stopped, s.Turning ? new Do.Interrupt(s.Turn, Bounded: true) : new Do.Close()),
        _ => throw new ArgumentException($"{verb} is no verb", nameof(verb)),
    };

    /// <summary>A fact, then what follows from it. A turn that ends with a result handed back closes the session, a stop in hand refused since the hand-back
    /// won; one that ends while the session is stopped closes its run. A session between turns, its run opened, its turn ended or a message said while it
    /// waits, starts its next turn from its oldest input waiting, or waits on the person. A turn's end cuts off its own acts and answers an interrupt in hand.
    /// A run's close cuts off any remaining own acts, gives up its place and answers a stop. The last door to answer releases the attempt. A run that
    /// closes on its own fails the session. Only a running turn publishes an act the card calls decided. A session working
    /// while an act is open is acting, and acting while none is, working. A stopped session starts nothing.</summary>
    static Step Then(Session s, Verb? held, SessionFact fact)
    {
        var after = Session.Fold(s, fact);
        var cuts = fact is SessionFact.TurnEnded ended ? Cuts(s, ended) : [];
        Do[] answering = held is Verb.Interrupt && fact is SessionFact.TurnEnded ? [new Do.Answer()] : [];
        return (s.State, fact) switch
        {
            (_, SessionFact.TurnEnded) when after.Result is { } result => Write(s, [fact, .. cuts, new SessionFact.Closed(s.Id, result)], Done, [new Do.Close(),
                .. held is Verb.Stop ? [new Do.Refuse("it has already handed back")] : answering]),
            (Stopped, SessionFact.TurnEnded) => new([fact, .. cuts], [new Do.Close()]),
            (Stopped or Done, SessionFact.RunClosed c) => new([.. Closed(s, c)],
                [.. s.Turning ? [new Do.Close()] : Array.Empty<Do>(), .. Release(s, held)]),
            (_, SessionFact.RunClosed c) => Fail(s, held, $"its run ended: {c.Reason}", c),
            (_, SessionFact.ActIntended i) when !s.Turning => new([fact, Cut(s, i.Act)], []),
            (_, SessionFact.ActIntended i) => Write(s, [fact], Acted(s, after), i.Caught == Catch.Decided ? [new Do.Publish(i.Act)] : []),
            (Stopped, _) => new([fact], []),
            (_, SessionFact.RunOpened or SessionFact.TurnEnded) or (WaitingOnPerson, SessionFact.Entered) => after.Waiting.IsEmpty
                ? Write(s, [fact, .. cuts], WaitingOnPerson, [.. Answered(held is Verb.Say), .. answering])
                : Write(s, [fact, .. cuts, new SessionFact.TurnStarted(s.Id, after.Run, after.Turn + 1, after.Waiting[0])], Working,
                    [new Do.Turn(after.Turn + 1, after.Entries[after.Waiting[0] - 1]), .. Answered(held is Verb.Say), .. answering]),
            (_, SessionFact.Entered { Turn: { } turn } e) => new([fact], [new Do.Say(turn, e.Entry), .. Answered(held is Verb.Say)]),
            _ => new([fact], [.. Answered(held is Verb.Say)]),
        };
    }

    static Step Published(Session s, Verb? held, ActId act, Answer answer)
    {
        if (!s.Open.TryGetValue(act, out var open)) return Nothing;
        if (open.Intent.Door is null)
        {
            if (s.State == Stopped || answer.Word == Kinds.Ended) return Nothing;
            if (answer.Word is null or Kinds.Released) return new([], [new Do.Decide(act, true, null)]);
            var why = Why(answer);
            return Outcome(s, held, act, ActEnd.Refused, why, new Do.Decide(act, false, why));
        }
        var end = answer.Reply?.Message.Kind == RuntimeService.Done ? ActEnd.Done : ActEnd.Refused;
        var text = answer.Reply?.Message.Text ?? Why(answer);
        var current = s.State != Stopped && s.Resident && s.Turning && act.Run == s.Run && act.Turn == s.Turn;
        return Outcome(s, held, act, end, text, current ? [new Do.Result(act, end, text)] : []);
    }

    internal static string Why(Answer answer) => answer.Reason is null ? answer.Word ?? "" : $"{answer.Word}: {answer.Reason}";

    static Step Outcome(Session s, Verb? held, ActId act, ActEnd end, string text, params Do[] then)
    {
        var fact = new SessionFact.ActEnded(s.Id, act, end, Next(s, Entry.ActResult, text));
        var after = Session.Fold(s, fact);
        if (!after.Resident && after.Open.IsEmpty) then = Release(after, held);
        return Write(s, [fact], Acted(s, after), then);
    }

    /// <summary>The state an act's intent or outcome leaves: working, an act open, is acting, and acting, none open, working; any other state stays.</summary>
    static SessionState Acted(Session s, Session after) => s.State switch
    {
        Working when !after.Open.IsEmpty => Acting,
        Acting when after.Open.IsEmpty => Working,
        var same => same,
    };

    static Entry Next(Session? s, string kind, string text, int offset = 0) =>
        new((s?.Entries.Count ?? 0) + 1 + offset, kind, text, Pinned: kind is Entry.Instructions or Entry.Brief);

    static SessionFact.CutOff Cut(Session s, ActId act, int offset = 0) => new(s.Id, act, Next(s, Entry.CutOff, CutOffNote, offset));

    static IEnumerable<SessionFact> Closed(Session s, SessionFact.RunClosed? report = null)
    {
        if (!s.Resident) yield break;
        yield return report ?? new SessionFact.RunClosed(s.Id, s.Run, "closed by the runtime");
        foreach (var cut in Cuts(s)) yield return cut;
    }

    static IEnumerable<SessionFact.CutOff> Cuts(Session s, SessionFact.TurnEnded? turn = null)
    {
        var offset = 0;
        foreach (var open in s.Open.Values.OrderBy(i => i.Seq))
        {
            var act = open.Intent.Act;
            if (open.Intent.Door is null && (turn is null || (act.Run, act.Turn) == (turn.Run, turn.Turn)))
                yield return Cut(s, act, offset++);
        }
    }

    static bool DoorOpen(Session s) => s.Open.Values.Any(i => i.Intent.Door is not null);

    /// <summary>The run's place goes at once. Ending the consumer would interrupt a door still at work.</summary>
    static Do[] Release(Session s, Verb? held = null) => [DoorOpen(s) ? new Do.Leave() : new Do.Release(), .. Answered(held is Verb.Stop)];

    static Step Fail(Session s, Verb? held, string why, SessionFact.RunClosed? report = null) => new(
        [.. Closed(s, report), new SessionFact.Closed(s.Id, Failed: why), new SessionFact.Became(s.Id, Failed, why)],
        [new Do.Close(), .. Release(s), .. held is null ? [] : new Do[] { new Do.Refuse("it failed") }]);

    /// <summary>The facts given, then the state where it changes, then the actions.</summary>
    static Step Write(Session s, SessionFact[] facts, SessionState next, Do[] then) =>
        new([.. facts, .. next == s.State ? [] : new SessionFact[] { new SessionFact.Became(s.Id, next) }], [.. then]);

    static Step Moved(Session s, SessionState next, params Do[] then) => Write(s, [], next, then);

    static Step Refused(string why) => new([], [new Do.Refuse(why)]);

    static Do[] Answered(bool answering) => answering ? [new Do.Answer()] : [];
}
