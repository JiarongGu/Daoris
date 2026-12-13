using System.Collections.Immutable;
using System.Globalization;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>The runtime's numbers (note 41), given when it opens: how many runs may be resident at once, admission's stand-in (D27), and how long a stop
/// waits for its interrupted turn to end before the runtime ends it.</summary>
public sealed record Policy(int Resident, TimeSpan Ending);

/// <summary>The runtime on the bus (note 41), a charter member. At its start it declares and joins its taking group; then it serves `session.start`, each
/// session living beside its loop, hands each of the person's verbs to its session's life, and carries out the door `hand_back` as its service. A session is
/// prepared by configuration at each attempt, run by the driver of its cast's provider and acts through the consumer configuration opened for the attempt;
/// what the runtime writes about it, it folds into its table as it writes.</summary>
public sealed class RuntimeService
{
    public const string Requests = "runtime";
    /// <summary>A start carries the role and the place (`role`, `workspace`, and `repository` or `room`, as configuration's prepare takes them), the cast where
    /// it asks one (`provider`, `model`, `effort`; the settings' otherwise) and the brief as its body; it is answered started, `session` the session's id.
    /// A request the runtime's group takes and does not serve yet is answered refused, its text the sentence.</summary>
    public const string Start = "session.start@1", Started = "session.started@1", Refused = "runtime.refused@1";
    /// <summary>The person's verbs, each about the session its subject names: a message said to it, its body; its running turn interrupted; the session
    /// stopped; a stopped one resumed. Each is answered done once it is carried out, or refused with the sentence its session's state gives.</summary>
    public const string Say = "session.say@1", Interrupt = "session.interrupt@1", Stop = "session.stop@1", Resume = "session.resume@1",
        CarriedOut = "runtime.done@1";
    public const string Opened = "session.opened@1", Entered = "context.entry@1", RunOpened = "run.opened@1", TurnStarted = "turn.started@1",
        ActIntent = "act.intent@1", ActOutcome = "act.outcome@1", TurnEnded = "turn.ended@1", Closed = "session.closed@1", RunClosed = "run.closed@1",
        Became = "session.state@1", Streamed = "session.stream@1";
    /// <summary>A door's service answers its act done.</summary>
    public const string Done = "act.done@1";

    /// <summary>The request a session's consumer publishes for an act on one of Daoris's doors, by the door's name.</summary>
    public static string Act(string door) => $"act.{door}@1";

    /// <summary>The door `hand_back`'s request, its body the result.</summary>
    public static readonly string HandBack = Act(Session.HandBack);

    /// <summary>Every request note 41 has the runtime take, named now, since a group's kinds never change under its name; never `session.*`, which would take
    /// the runtime's own facts.</summary>
    static readonly string[] Served = [Start, Resume, Stop, Interrupt, Say, "session.move@1", "session.context@1", "runtime.drain@1", HandBack, Act("ask"),
        Act("helper.start")];

    readonly Handle handle;
    readonly Func<long, Handle> attach;
    readonly IReadOnlyDictionary<string, IDriver> drivers;
    readonly Policy policy;
    readonly TimeSpan lease;
    readonly TimeProvider clock;
    readonly Lock gate = new();
    readonly List<Life> queued = [];
    readonly Dictionary<string, Life> living = [];
    readonly CancellationTokenSource stop = new();
    ImmutableDictionary<string, Session> table = ImmutableDictionary<string, Session>.Empty;
    int resident;

    RuntimeService(Handle handle, Func<long, Handle> attach, IReadOnlyDictionary<string, IDriver> drivers, Policy policy, TimeSpan lease, TimeProvider clock) =>
        (this.handle, this.attach, this.drivers, this.policy, this.lease, this.clock) = (handle, attach, drivers, policy, lease, clock);

    /// <summary>The service at its start: its group declared, as at every start, and joined, taking as many requests at once as come, since a verb is held
    /// until it is carried out while a session's hand-back must still be taken. <paramref name="attach"/> is the wiring's, which hands it a session's consumer
    /// by its id; each driver serves the provider its card names. <paramref name="lease"/> is how long a take of its group holds unrenewed and how soon
    /// configuration and a door's service must take its requests; <paramref name="clock"/> is the kernel's.</summary>
    public static async Task<RuntimeService> OpenAsync(Handle handle, Func<long, Handle> attach, IEnumerable<IDriver> drivers, Policy policy, TimeSpan lease,
        TimeProvider clock)
    {
        await handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, lease).ConfigureAwait(false);
        return new RuntimeService(handle, attach, drivers.ToDictionary(d => d.Describe().Provider), policy, lease, clock);
    }

    /// <summary>Serves until it is stopped or the handle's reads end, then stops the sessions it holds, each releasing what it was given while the handle
    /// lives, and waits for them.</summary>
    public async Task RunAsync(CancellationToken stopping = default)
    {
        try
        {
            while (await handle.ReadAsync().WaitAsync(stopping).ConfigureAwait(false) is { } read)
            {
                var m = read.Message.Message;
                try
                {
                    await (!read.Request ? handle.Acknowledge(read.Receipt)
                        : m.Kind == Start ? StartAsync(read)
                        : m.Kind == HandBack ? HandBackAsync(read)
                        : VerbOf(m) is { } verb ? AskAsync(read, verb)
                        : handle.Acknowledge(read.Receipt, Refusal(m, "the runtime does not serve it yet"))).ConfigureAwait(false);
                }
                catch (ObjectDisposedException) { }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        await stop.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(living.Values.Select(l => l.Ended)).ConfigureAwait(false);
        foreach (var life in living.Values) life.Dispose();
        stop.Dispose();
    }

    /// <summary>A start, answered at once with the session's id, the seq of the start itself; the session then lives beside the loop, once the answer is
    /// admitted: a start withdrawn or whose take lapsed is neither prepared nor run.</summary>
    async Task StartAsync(Read read)
    {
        var id = read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        var answered = await handle.Acknowledge(read.Receipt, new Message(Started, id) { Attrs = Attrs.None.With("session", id) }).ConfigureAwait(false);
        if (answered.Verdict != Verdict.Admitted) return;
        foreach (var (ended, gone) in living.Where(l => l.Value.Ended.IsCompleted).ToList())
        {
            living.Remove(ended);
            gone.Dispose();
        }
        var life = living[id] = new Life(stop.Token);
        life.Ended = LiveAsync(id, read.Message.Message, life);
    }

    /// <summary>A verb, handed to its session's life; one about a session no life holds, ended or never started, is refused as its state gives.</summary>
    Task AskAsync(Read read, Verb verb)
    {
        var m = read.Message.Message;
        return living.TryGetValue(m.Subject, out var life) && life.Ask(new(read, verb)) ? Task.CompletedTask : Refuse(new(read, verb));
    }

    /// <summary>A verb about a session no life holds, refused as its state gives, or as a session left without a life where its run ended on its own.</summary>
    Task<Sent> Refuse(Asked asked) =>
        Reply(asked, Machine.Old(Table().GetValueOrDefault(asked.Read.Message.Message.Subject), asked.Verb).Refused ?? "the runtime holds no life of it");

    /// <summary>The door `hand_back`, carried out as its service: done for a session the runtime holds, which closes with its result at its turn's end;
    /// refused for any other maker.</summary>
    Task HandBackAsync(Read read)
    {
        var m = read.Message.Message;
        var known = read.Message.From is { } from && Table().Values.Any(s => s.Consumer == from);
        return handle.Acknowledge(read.Receipt, known ? new Message(Done, m.Subject) { Text = "handed back" } : Refusal(m, "only a session the runtime holds hands back"));
    }

    /// <summary>A session's life: each attempt prepared by configuration, lived and released. Stopped, the session waits for its resume, which prepares the
    /// next attempt. A failure ends the session with its reason, its first prepare refused among them; a later prepare refused refuses the resume, and the
    /// session stays stopped. The runtime's stop ends it quietly; otherwise, at its end, what is still asked of it is refused as its state gives.</summary>
    async Task LiveAsync(string id, Message start, Life life)
    {
        try
        {
            var attempt = 1;
            while (true)
            {
                var prepared = await Configured(ConfigurationService.Prepare, id, attempt, start, life.Token).ConfigureAwait(false);
                if (prepared.Reply?.Message is { Kind: ConfigurationService.Prepared } reply)
                {
                    if (!await AttemptAsync(id, attempt++, start, Given.FromBody(reply.Body), life).ConfigureAwait(false)) break;
                    await Reply(life).ConfigureAwait(false);
                }
                else
                {
                    var why = $"it is not prepared: {prepared.Reply?.Message.Text ?? prepared.Reason}";
                    if (attempt == 1)
                    {
                        await Fail(id, why).ConfigureAwait(false);
                        break;
                    }
                    await Reply(life, why).ConfigureAwait(false);
                }
                await ResumedAsync(id, life).ConfigureAwait(false);
            }
            foreach (var left in life.Left()) await Refuse(left).ConfigureAwait(false);
        }
        catch (Exception e) when (e is ObjectDisposedException or OperationCanceledException) { }
    }

    /// <summary>A stopped session's wait for its resume, which it takes in hand; any other verb is refused as its state gives.</summary>
    async Task ResumedAsync(string id, Life life)
    {
        while (true)
        {
            var asked = (Asked)await life.Next(verbs: true).ConfigureAwait(false);
            if (Machine.Old(Table()[id], asked.Verb).Refused is not { } why)
            {
                life.InHand = asked;
                return;
            }
            await Reply(asked, why).ConfigureAwait(false);
        }
    }

    /// <summary>An attempt prepared, lived and, whatever comes of it, released; a failure ends the session with its reason. Whether the session was stopped.
    /// </summary>
    async Task<bool> AttemptAsync(string id, int attempt, Message start, Given given, Life life)
    {
        try { return await OpenedAsync(id, attempt, start, given, life).ConfigureAwait(false); }
        catch (Exception e) when (e is not (ObjectDisposedException or OperationCanceledException))
        {
            await Fail(id, e.Message).ConfigureAwait(false);
            return false;
        }
        finally { await Configured(ConfigurationService.Release, id, attempt, start).ConfigureAwait(false); }
    }

    /// <summary>A prepared attempt: its consumer attached and `session.opened` written; at the first attempt the entries, the instructions and the brief, and
    /// at a later one its resume answered; then, where its cast names a provider a driver serves, its turns.</summary>
    async Task<bool> OpenedAsync(string id, int attempt, Message start, Given given, Life life)
    {
        Cast? asked = new Cast(Text(start, "provider"), Text(start, "model"), Text(start, "effort")) is var named && named != new Cast() ? named : null;
        var cast = asked ?? given.Cast;
        await using var agent = attach(given.Consumer!.Value);
        var place = new Place(Text(start, "workspace"), Text(start, "repository"), Text(start, "room"));
        await Write(new SessionFact.Opened(id, attempt, Text(start, "role")!, place, asked, agent.Consumer)).ConfigureAwait(false);
        if (attempt == 1)
        {
            await Write(new SessionFact.Entered(id, new Entry(1, Entry.Instructions, "", Pinned: true))).ConfigureAwait(false);
            await Write(new SessionFact.Entered(id, new Entry(2, Entry.Brief, start.Body, Pinned: true))).ConfigureAwait(false);
        }
        await Reply(life).ConfigureAwait(false);
        var provider = cast.Provider ?? throw new InvalidOperationException("no provider is cast for it");
        var driver = drivers.GetValueOrDefault(provider) ?? throw new InvalidOperationException($"no driver serves the provider {provider}");
        return await TurnsAsync(id, life, agent, driver, cast).ConfigureAwait(false);
    }

    /// <summary>An attempt's turns, read in their order from its life: queued until a run may be resident, then a run opened from the entries but those waiting
    /// as a turn's input. Each report is written as the machine says, `run.opened` once the run is ready and what ran kept for `turn.ended`, and each verb is
    /// carried out as the machine allows or refused with its sentence. A turn started is given its input, a message said mid-turn is given to the running
    /// turn; an interrupt, and a stop of a running turn, interrupt it; a session done or stopped closes its run. Calls take the life's token, and none is
    /// waited on: what the run reports is, so a call that stalls holds nothing up. A run the runtime closes itself, as its session fails or the runtime stops,
    /// is told closed by the runtime. Whether the session was stopped.</summary>
    async Task<bool> TurnsAsync(string id, Life life, Handle agent, IDriver driver, Cast cast)
    {
        var midTurn = driver.Describe().MidTurn;
        var admitted = Admitted(life);
        IRun? run = null;
        var (ready, closed) = (false, false);
        Report.Ran? ran = null;
        try
        {
            await Write(new SessionFact.Became(id, admitted ? SessionState.Starting : SessionState.Queued)).ConfigureAwait(false);
            if (admitted) run = await Open().ConfigureAwait(false);
            while (true)
            {
                var next = await life.Next().ConfigureAwait(false);
                var at = Table()[id];
                switch (next)
                {
                    case Life.Admitted:
                        admitted = true;
                        await Write(new SessionFact.Became(id, SessionState.Starting)).ConfigureAwait(false);
                        run = await Open().ConfigureAwait(false);
                        break;
                    case Report.Ready r when !ready:
                        ready = true;
                        await Happened(new SessionFact.RunOpened(id, at.Run + 1, cast.Provider!, r.Mark)).ConfigureAwait(false);
                        break;
                    case Report when !ready:
                        throw new InvalidOperationException("its run's first report was not Ready");
                    case Report.Ran r:
                        ran = r;
                        break;
                    case Report.Partial p:
                        await handle.SendAdmittedAsync(new SessionFact.Streamed(id, p.Part).ToMessage()).ConfigureAwait(false);
                        break;
                    case Report.Text t:
                        await Happened(new SessionFact.Entered(id, new Entry(at.Entries.Count + 1, Entry.Said, t.Said))).ConfigureAwait(false);
                        break;
                    case Report.ActProposed a:
                        await ActAsync(at, a).ConfigureAwait(false);
                        break;
                    case Report.TurnEnded e:
                        await Happened(new SessionFact.TurnEnded(id, at.Run, at.Turn, ran!, e.Reason)).ConfigureAwait(false);
                        if (life.InHand?.Verb is Verb.Interrupt) await Reply(life).ConfigureAwait(false);
                        if (Table()[id].State is SessionState.Done or SessionState.Stopped) await Close().ConfigureAwait(false);
                        break;
                    case Report.RunEnded e:
                        await Happened(new SessionFact.RunClosed(id, at.Run, e.Reason)).ConfigureAwait(false);
                        return Table()[id].State == SessionState.Stopped;
                    case Asked asked:
                        var step = Machine.Old(at, asked.Verb, midTurn);
                        if (step.Refused is { } why)
                        {
                            await Reply(asked, why).ConfigureAwait(false);
                            break;
                        }
                        await Carry(step).ConfigureAwait(false);
                        if (asked.Verb is Verb.Say)
                        {
                            await Reply(asked, null).ConfigureAwait(false);
                            break;
                        }
                        life.InHand = asked;
                        if (at.State is SessionState.Working or SessionState.Acting) life.Calling(run!.Interrupt(at.Turn, life.Token));
                        else if (run is null) return true;
                        else await Close().ConfigureAwait(false);
                        break;
                }
            }
        }
        finally
        {
            if (run is not null && !closed) await run.DisposeAsync().ConfigureAwait(false);
            if (Table()[id].Resident) await Write(new SessionFact.RunClosed(id, Table()[id].Run, "closed by the runtime")).ConfigureAwait(false);
            if (admitted || !Unqueued(life)) Freed();
        }

        async Task<IRun> Open()
        {
            var at = Table()[id];
            return await driver.Open(new RunStart(id, cast, [.. at.Entries.Where(e => !at.Waiting.Contains(e.N))]), life, life.Token).ConfigureAwait(false);
        }

        async Task Close()
        {
            if (closed) return;
            closed = true;
            await run!.DisposeAsync().ConfigureAwait(false);
        }

        async Task<Sent> Happened(SessionFact fact, long? re = null) => (await Carry(Machine.Old(Table()[id], fact), re).ConfigureAwait(false))!;

        /// <summary>A step's facts written, the first following from the message given, and what they ask of the run: a turn started is given its input,
        /// a message said mid-turn is given to the running turn. The first fact's send.</summary>
        async Task<Sent?> Carry(Machine.Was step, long? re = null)
        {
            Sent? first = null;
            foreach (var fact in step.Written)
            {
                var sent = await Write(fact, first is null ? re : null).ConfigureAwait(false);
                first ??= sent;
                if (fact is SessionFact.TurnStarted t) life.Calling(run!.Turn(t.Turn, Table()[id].Entries[t.Input - 1], life.Token));
                if (fact is SessionFact.Entered { Turn: not null } e) life.Calling(run!.Say(e.Turn!.Value, e.Entry, life.Token));
            }
            return first;
        }

        /// <summary>An act on one of Daoris's doors, written ahead: its intent; then its decision, the door's request published by the session's consumer,
        /// which the gate judges and the door's service takes, following from the intent; then its outcome, following from the request, and its result given
        /// to the run. A refusal, the gate's or the service's, is the act's result; the runtime's stop withdraws the request.</summary>
        async Task ActAsync(Session at, Report.ActProposed act)
        {
            var intent = await Happened(new SessionFact.ActIntended(id, at.Run, at.Turn, act.Act, act.Door, act.Input)).ConfigureAwait(false);
            var answer = await agent.CallAsync(new Message(Act(act.Door), id)
            {
                Request = true, Deadline = clock.GetUtcNow() + lease, Re = intent.Seq, Body = act.Input,
            }, cancel: life.Token).ConfigureAwait(false);
            var (end, text) = answer.Reply?.Message is { Kind: Done } done ? (ActEnd.Done, done.Text ?? "")
                : (ActEnd.Refused, answer.Reply?.Message.Text ?? $"{answer.Word}: {answer.Reason}");
            await Happened(new SessionFact.ActEnded(id, act.Act, end, text), answer.Seq).ConfigureAwait(false);
            life.Calling(run!.Result(act.Act, end, text, life.Token));
        }
    }

    /// <summary>A fact written, then folded into the table.</summary>
    async Task<Sent> Write(SessionFact fact, long? re = null)
    {
        var sent = await handle.SendAdmittedAsync(fact.ToMessage(re)).ConfigureAwait(false);
        lock (gate) table = table.SetItem(fact.Session, Session.Fold(table.GetValueOrDefault(fact.Session), fact));
        return sent;
    }

    ImmutableDictionary<string, Session> Table()
    {
        lock (gate) return table;
    }

    /// <summary>A session that fails: closed with its reason, which its state carries.</summary>
    async Task Fail(string id, string why)
    {
        await Write(new SessionFact.Closed(id, Failed: why)).ConfigureAwait(false);
        await Write(new SessionFact.Became(id, SessionState.Failed, why)).ConfigureAwait(false);
    }

    /// <summary>The verb in hand answered, done or refused with the sentence given.</summary>
    async Task Reply(Life life, string? refused = null)
    {
        if (life.InHand is not { } asked) return;
        life.InHand = null;
        await Reply(asked, refused).ConfigureAwait(false);
    }

    Task<Sent> Reply(Asked asked, string? refused)
    {
        var m = asked.Read.Message.Message;
        return handle.Acknowledge(asked.Read.Receipt, refused is null ? new Message(CarriedOut, m.Subject) : Refusal(m, refused));
    }

    /// <summary>Whether a run may open now, fewer being resident than the policy allows; otherwise the life waits its turn, first in, first out, and is told
    /// when it comes.</summary>
    bool Admitted(Life life)
    {
        lock (gate)
        {
            if (resident < policy.Resident)
            {
                resident++;
                return true;
            }
            queued.Add(life);
            return false;
        }
    }

    /// <summary>A run gone: the life that waited longest may open its run in its place.</summary>
    void Freed()
    {
        lock (gate)
        {
            if (queued.Count == 0)
            {
                resident--;
                return;
            }
            queued[0].Admit();
            queued.RemoveAt(0);
        }
    }

    /// <summary>A life that waited leaves the queue, stopped or with the runtime: false where its turn came as it left, which it then passes on.</summary>
    bool Unqueued(Life life)
    {
        lock (gate) return queued.Remove(life);
    }

    /// <summary>Configuration's answer to a request about the session's attempt, a prepare naming its role and its place as the start does, withdrawn where it
    /// is stopped; what a refusal leads to is slice 4's.</summary>
    Task<Answer> Configured(string kind, string id, int attempt, Message start, CancellationToken stopped = default)
    {
        var attrs = Attrs.None.With("session", id).With("attempt", attempt);
        if (kind == ConfigurationService.Prepare)
            foreach (var name in (string[])["role", "workspace", "repository", "room"])
                if (start.Attrs[name] is { } value) attrs = attrs.With(name, value);
        return handle.CallAsync(new Message(kind, id) { Request = true, Deadline = clock.GetUtcNow() + lease, Attrs = attrs }, cancel: stopped);
    }

    static Verb? VerbOf(Message m) => m.Kind switch
    {
        Say => new Verb.Say(m.Body),
        Interrupt => new Verb.Interrupt(),
        Stop => new Verb.Stop(),
        Resume => new Verb.Resume(),
        _ => null,
    };

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;

    static Message Refusal(Message request, string why) => new(Refused, request.Subject) { Text = $"{request.Kind} is refused: {why}" };
}
