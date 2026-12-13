using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>The runtime's numbers (note 41), given when it opens: how many runs may be resident at once, admission's stand-in (D27); how long a stop waits for
/// its interrupted turn to end before the runtime ends it; and the most characters of an act's result its entry holds whole, past which the result is kept in
/// a file and its entry holds its head, that many, and where it is kept (note 41 chose <see cref="WholeResult"/>).</summary>
public sealed record Policy(int Resident, TimeSpan Ending, int Whole = Policy.WholeResult)
{
    public const int WholeResult = 16384;
}

/// <summary>The runtime on the bus (note 41), a charter member. At its start it declares and joins its taking group and takes its write lease on the folder
/// it keeps results in; then it serves `session.start`, each session living beside its loop, hands each of the person's verbs to its session's life, and
/// carries out the door `hand_back` as its service. A session's life reads what comes to it in order, gives each to the machine, writes the facts the machine
/// names, folding each into the table as it writes, and carries out its actions: preparing each attempt with configuration, the run of its cast's
/// provider's driver, and acts published through the consumer configuration opened for the attempt, whose answers it reads as they come, beside the verbs.
/// </summary>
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
        ActIntent = "act.intent@1", ActOutcome = "act.outcome@1", ActCutOff = "act.cutoff@1", TurnEnded = "turn.ended@1", Closed = "session.closed@1", RunClosed = "run.closed@1",
        Became = "session.state@1", Streamed = "session.stream@1";
    /// <summary>A door's service answers its act done.</summary>
    public const string Done = "act.done@1";

    /// <summary>The request a session's consumer publishes for an act on one of Daoris's doors, by the door's name.</summary>
    public static string Act(string door) => $"act.{door}@1";

    /// <summary>The message a session's consumer publishes for an act of the provider's own, by its class, which nobody takes: being allowed to publish it is
    /// the permission.</summary>
    public static string Own(ActClass of) => $"act.own.{of.ToString().ToLowerInvariant()}@1";

    /// <summary>The folder under Daoris's home where results too large for their entries are kept, each as `results/session/entry.txt`.</summary>
    public const string Results = "results";

    /// <summary>The door `hand_back`'s request, its body the result.</summary>
    public static readonly string HandBack = Act(Session.HandBack);

    /// <summary>Every request note 41 has the runtime take, named now, since a group's kinds never change under its name; never `session.*`, which would take
    /// the runtime's own facts.</summary>
    static readonly string[] Served = [Start, Resume, Stop, Interrupt, Say, "session.move@1", "session.context@1", "runtime.drain@1", HandBack, Act("ask"),
        Act("helper.start")];

    readonly Handle handle;
    readonly ILease results;
    readonly Func<long, Handle> attach;
    readonly IReadOnlyDictionary<string, IDriver> drivers;
    readonly Policy policy;
    readonly TimeSpan lease;
    readonly TimeProvider clock;
    readonly Lock gate = new();
    readonly List<(Life Life, int Attempt)> queued = [];
    readonly HashSet<Life> holding = [];
    readonly Dictionary<string, Life> living = [];
    readonly CancellationTokenSource stop = new();
    ImmutableDictionary<string, Session> table = ImmutableDictionary<string, Session>.Empty;

    RuntimeService(Handle handle, ILease results, Func<long, Handle> attach, IReadOnlyDictionary<string, IDriver> drivers, Policy policy, TimeSpan lease,
        TimeProvider clock) =>
        (this.handle, this.results, this.attach, this.drivers, this.policy, this.lease, this.clock) = (handle, results, attach, drivers, policy, lease, clock);

    /// <summary>The service at its start over Daoris's home (<paramref name="home"/>, a path as Hal's protocol takes one): its group declared, as at every
    /// start, and joined, taking as many requests at once as come, since a verb is held until it is carried out while a session's hand-back must still be
    /// taken; then its write lease on <see cref="Results"/> there, which a first keep makes. <paramref name="attach"/> is the wiring's, which hands it a
    /// session's consumer by its id; each driver serves the provider its card names. <paramref name="lease"/> is how long a take of its group holds
    /// unrenewed and how soon configuration, a door's service and Hal must take its requests; <paramref name="clock"/> is the kernel's. A lease Hal does not
    /// give is refused.</summary>
    public static async Task<RuntimeService> OpenAsync(Handle handle, string home, Func<long, Handle> attach, IEnumerable<IDriver> drivers, Policy policy,
        TimeSpan lease, TimeProvider clock)
    {
        await handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, lease).ConfigureAwait(false);
        var folder = $"{home.TrimEnd('/')}/{Results}";
        var opened = await new HalClient(handle).OpenLeaseAsync(folder, clock.GetUtcNow() + lease, write: true).ConfigureAwait(false);
        var results = opened.Value ?? throw new InvalidOperationException($"the runtime's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
        return new RuntimeService(handle, results, attach, drivers.ToDictionary(d => d.Describe().Provider), policy, lease, clock);
    }

    /// <summary>Serves until it is stopped or the handle's reads end, then stops the sessions it holds, each releasing what it was given while the handle
    /// lives, waits for them, and lets its lease go.</summary>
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
                        : VerbOf(m) is { } verb ? AskAsync(new Asked(read, verb))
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
        results.Dispose();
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
    Task AskAsync(Asked asked) => living.TryGetValue(asked.Read.Message.Message.Subject, out var life) && life.Ask(asked) ? Task.CompletedTask : Refuse(asked);

    /// <summary>A verb no life will carry out, refused as the machine says its session's state gives.</summary>
    Task<Sent> Refuse(Asked asked) =>
        Reply(asked, Machine.On(Table().GetValueOrDefault(asked.Read.Message.Message.Subject), asked.Verb, asked.Verb).Then.OfType<Do.Refuse>().First().Why);

    /// <summary>The door `hand_back`, carried out as its service: done for a session the runtime holds, which closes with its result at its turn's end;
    /// refused for any other maker.</summary>
    Task HandBackAsync(Read read)
    {
        var m = read.Message.Message;
        var known = read.Message.From is { } from && Table().Values.Any(s => s.Consumer == from);
        return handle.Acknowledge(read.Receipt, known ? new Message(Done, m.Subject) { Text = "handed back" } : Refusal(m, "only a session the runtime holds hands back"));
    }

    /// <summary>A session's life: its first attempt prepared as the start names it, then what comes to it fed to the machine in order, until it is done or
    /// failed and holds nothing; what is still asked of it then is refused as its state gives. The runtime's stop ends it as it stands, its run closed and its
    /// attempt released, its state left for recovery.</summary>
    async Task LiveAsync(string id, Message start, Life life)
    {
        try
        {
            await Feed(id, life, new Do.Prepare(1, Text(start, "role")!, new Place(Text(start, "workspace"), Text(start, "repository"), Text(start, "room")),
                new Cast(Text(start, "provider"), Text(start, "model"), Text(start, "effort")) is var named && named != new Cast() ? named : null, start.Body))
                .ConfigureAwait(false);
            while (Table().GetValueOrDefault(id) is not { State: SessionState.Done or SessionState.Failed } || life.Agent is not null)
                await Feed(id, life, await life.Next().ConfigureAwait(false)).ConfigureAwait(false);
            foreach (var left in life.Left()) await Refuse(left).ConfigureAwait(false);
        }
        catch (Exception e) when (e is ObjectDisposedException or OperationCanceledException)
        {
            try { await StoppedAsync(id, life).ConfigureAwait(false); }
            catch (Exception gone) when (gone is ObjectDisposedException or OperationCanceledException) { }
        }
    }

    /// <summary>What comes to a life, given to the machine, and what it names carried out; anything that fails as it is carried out is given to the machine
    /// next, as the session's failure.</summary>
    async Task Feed(string id, Life life, object item)
    {
        try { await StepAsync(id, life, item).ConfigureAwait(false); }
        catch (Exception e) when (e is not (ObjectDisposedException or OperationCanceledException))
        {
            await StepAsync(id, life, new Input.Failed(e.Message)).ConfigureAwait(false);
        }
    }

    /// <summary>One step: what came made the machine's input, a verb taken into hand first; the facts the machine names written in their order, the first
    /// following from the message given, an act's publish where its answer came; then its actions carried out. The start's first prepare is an action
    /// carried out as it is. An act the card does not call decided is written seen.</summary>
    async Task StepAsync(string id, Life life, object item, long? re = null)
    {
        if (item is Do first)
        {
            await CarryAsync(id, life, first, []).ConfigureAwait(false);
            return;
        }
        var s = Table().GetValueOrDefault(id);
        if (item is Asked asked) life.Hold(asked, clock.CreateTimer(_ => _ = Renew(asked.Read.Receipt), null, lease / 2, lease / 2));
        var input = item switch
        {
            Asked a => a.Verb,
            Life.Reported { From: var run, Report: var report } => new Input.FromRun(run.Number, report switch
            {
                Report.Ready ready => new SessionFact.RunOpened(id, run.Number, life.Cast!.Provider!, ready.Mark),
                Report.Partial part => new SessionFact.Streamed(id, part.Part),
                Report.Text text => new SessionFact.Entered(id, new Entry(s!.Entries.Count + 1, Entry.Said, text.Said)),
                Report.ActProposed act => new SessionFact.ActIntended(id, s!.Run, s.Turn, act.Act, act.Class, act.Door, act.Input,
                    life.Driver!.Describe().Caught(act.Class) == Catch.Decided ? Catch.Decided : Catch.Seen),
                Report.ActDone done => new SessionFact.ActEnded(id, done.Act, ActEnd.Done, Result(s!, done.Result)),
                Report.TurnEnded ended => new SessionFact.TurnEnded(id, s!.Run, s.Turn, run.Ran, ended.Reason),
                Report.RunEnded ended => (object)new SessionFact.RunClosed(id, run.Number, ended.Reason),
                _ => throw new InvalidOperationException($"{report} is no report a run makes"),
            }),
            Life.Published { From: var run, Intent: var intent, Answer: var answer } => new Input.FromRun(run.Number, Decision(s!, intent, answer)),
            Life.Faulted { From: var run, Error: var error } => new Input.FromRun(run.Number, new Input.Failed(error.Message)),
            Life.Due { From: var run } => new Input.FromRun(run.Number, new Input.Overdue(new SessionFact.TurnEnded(id, s!.Run, s.Turn, run.Ran, "interrupted"))),
            _ => item,
        };
        var step = Machine.On(s, life.InHand?.Verb, input, life.Driver?.Describe().MidTurn ?? false);
        if (item is Life.Published published) re = published.Answer.Seq;
        Dictionary<SessionFact, long> seqs = [];
        foreach (var fact in step.Written)
            seqs[fact] = (await Write(await Kept(fact).ConfigureAwait(false), seqs.Count == 0 ? re : null).ConfigureAwait(false)).Seq;
        foreach (var action in step.Then) await CarryAsync(id, life, action, seqs).ConfigureAwait(false);
    }

    /// <summary>What a published act's answer comes to: for one of Daoris's doors its outcome, done where its service answered it done and otherwise refused,
    /// its result the answer's text or the kernel's word; for one of the provider's own the gate's decision, allowed where its message went or was released,
    /// and otherwise refused with the gate's word.</summary>
    static object Decision(Session s, SessionFact.ActIntended intent, Answer answer)
    {
        if (intent.Door is null) return new Input.Decided(intent.Act, answer.Word is null or Kinds.Released ? null : Why(answer));
        var (end, text) = answer.Reply?.Message is { } reply ? (reply.Kind == Done ? ActEnd.Done : ActEnd.Refused, reply.Text ?? "") : (ActEnd.Refused, Why(answer));
        return new SessionFact.ActEnded(s.Id, intent.Act, end, Result(s, text));
    }

    /// <summary>An act's result, the session's next entry.</summary>
    static Entry Result(Session s, string text) => new(s.Entries.Count + 1, Entry.ActResult, text);

    /// <summary>A fact as it is written: an act's result longer than the policy holds whole kept whole in a file through the runtime's lease, its entry
    /// holding its head and where it is kept; anything else as it is.</summary>
    async Task<SessionFact> Kept(SessionFact fact)
    {
        if (fact is not SessionFact.ActEnded { Result: var result } ended || result.Text.Length <= policy.Whole) return fact;
        var path = $"{ended.Session}/{result.N}.txt";
        await results.CreateFolderAsync(ended.Session).ConfigureAwait(false);
        await results.WriteWholeAsync(path, Encoding.UTF8.GetBytes(result.Text)).ConfigureAwait(false);
        var head = char.IsHighSurrogate(result.Text[policy.Whole - 1]) ? policy.Whole - 1 : policy.Whole;
        return ended with { Result = result with { Text = result.Text[..head], Kept = $"{Results}/{path}" } };
    }

    /// <summary>An action the machine named, carried out.</summary>
    async Task CarryAsync(string id, Life life, Do action, Dictionary<SessionFact, long> seqs)
    {
        switch (action)
        {
            case Do.Prepare p:
                await PrepareAsync(id, life, p).ConfigureAwait(false);
                break;
            case Do.Admit:
                var provider = life.Cast!.Provider ?? throw new InvalidOperationException("no provider is cast for it");
                life.Driver = drivers.GetValueOrDefault(provider) ?? throw new InvalidOperationException($"no driver serves the provider {provider}");
                if (life.Harness == Harness.Restricted && !life.Driver.Describe().Restrictable)
                    throw new InvalidOperationException($"it is restricted, and the driver of {provider} cannot switch its provider's own tools off");
                var attempt = Table()[id].Attempt;
                await StepAsync(id, life, new Input.Admission(attempt, Admitted(life, attempt))).ConfigureAwait(false);
                break;
            case Do.Open:
                var at = Table()[id];
                var running = life.Open(at.Run + 1);
                running.Run = await life.Driver!.Open(new RunStart(id, life.Cast!, life.Harness, [.. at.Entries.Where(e => !at.Waiting.Contains(e.N))]), running, running.Token)
                    .ConfigureAwait(false);
                break;
            case Do.Turn t:
                life.Current!.Turning();
                life.Current.Call((run, ct) => run.Turn(t.Number, t.Input, ct));
                break;
            case Do.Say say:
                life.Current!.Call((run, ct) => run.Say(say.Running, say.Message, ct));
                break;
            case Do.Interrupt i:
                life.Current!.Call((run, ct) => run.Interrupt(i.Running, ct));
                if (i.Bounded) life.Current.Bound(policy.Ending, clock);
                break;
            case Do.Publish p:
                var (publishing, agent, act) = (life.Current!, life.Agent!, Publication(id, p.Intent, seqs[p.Intent]));
                publishing.Await(async ct => new Life.Published(publishing, p.Intent, await agent.CallAsync(act, cancel: ct).ConfigureAwait(false)));
                break;
            case Do.Decide d:
                life.Current?.Call((run, ct) => run.Decide(d.Act, d.Allow, d.Why, ct));
                break;
            case Do.Result r:
                life.Current?.Call((run, ct) => run.Result(r.Act, r.End, r.Text, ct));
                break;
            case Do.Close when life.Current is { } closing:
                life.Current = null;
                await closing.CloseAsync().ConfigureAwait(false);
                break;
            case Do.Release when life.Agent is { } releasing:
                Leave(life);
                (life.Agent, life.Cast, life.Driver) = (null, null, null);
                await releasing.DisposeAsync().ConfigureAwait(false);
                await Configured(ConfigurationService.Release, id, Table()[id].Attempt).ConfigureAwait(false);
                break;
            case Do.Answer:
                if (life.Answered() is { } answered) await Reply(answered, null).ConfigureAwait(false);
                break;
            case Do.Refuse f:
                if (life.Answered() is { } refused) await Reply(refused, f.Why).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>An attempt prepared by configuration, as the action names its role, its place and the cast asked; prepared, its consumer is attached and the
    /// cast in force kept, the start's where it asked one and the settings' otherwise; either way the machine is told.</summary>
    async Task PrepareAsync(string id, Life life, Do.Prepare p)
    {
        var prepared = await Configured(ConfigurationService.Prepare, id, p.Attempt, p.Role, p.Place, life.Token).ConfigureAwait(false);
        if (prepared.Reply?.Message is not { Kind: ConfigurationService.Prepared } reply)
        {
            await StepAsync(id, life, new Input.Unprepared(id, p.Attempt, prepared.Reply?.Message.Text ?? Why(prepared))).ConfigureAwait(false);
            return;
        }
        var given = Given.FromBody(reply.Body);
        (life.Agent, life.Cast, life.Harness) = (attach(given.Consumer!.Value), p.Asked ?? given.Cast, given.Harness);
        await StepAsync(id, life, new Input.Prepared(new SessionFact.Opened(id, p.Attempt, p.Role, p.Place, p.Asked, life.Agent.Consumer), p.Brief))
            .ConfigureAwait(false);
    }

    /// <summary>An act as the session's consumer publishes it for the gate to judge, following from its intent: for one of Daoris's doors the door's request,
    /// which the door's service takes; for one of the provider's own the message of its class, which nobody takes. Its answer is waited for beside the
    /// session's verbs, a person's among them, and the run's close withdraws it.</summary>
    Message Publication(string id, SessionFact.ActIntended intent, long seq) => intent.Door is { } door
        ? new Message(Act(door), id) { Request = true, Deadline = clock.GetUtcNow() + lease, Re = seq, Body = intent.Input }
        : new Message(Own(intent.Class), id) { Re = seq, Body = intent.Input };

    /// <summary>The runtime's stop: the session's run closed and told closed by the runtime, and its attempt released, its state left as it stands.</summary>
    async Task StoppedAsync(string id, Life life)
    {
        if (life.Current is { } running)
        {
            life.Current = null;
            await running.CloseAsync().ConfigureAwait(false);
        }
        if (Table().GetValueOrDefault(id) is { Resident: true } s) await Write(new SessionFact.RunClosed(id, s.Run, "closed by the runtime")).ConfigureAwait(false);
        await CarryAsync(id, life, new Do.Release(), []).ConfigureAwait(false);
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

    /// <summary>A held verb's take renewed, each half lease on the kernel's clock until it is answered, as the Hal service and configuration renew theirs.
    /// </summary>
    async Task Renew(long receipt)
    {
        try { await handle.Renew(receipt).ConfigureAwait(false); }
        catch (ObjectDisposedException) { }
    }

    /// <summary>A verb answered: done, or refused with the sentence given.</summary>
    Task<Sent> Reply(Asked asked, string? refused)
    {
        var m = asked.Read.Message.Message;
        return handle.Acknowledge(asked.Read.Receipt, refused is null ? new Message(CarriedOut, m.Subject) : Refusal(m, refused));
    }

    /// <summary>Whether an attempt's run may open now, fewer being resident than the policy allows; otherwise its life waits its turn, first in, first out, and
    /// is told when it comes.</summary>
    bool Admitted(Life life, int attempt)
    {
        lock (gate)
        {
            if (holding.Count < policy.Resident) return holding.Add(life);
            queued.Add((life, attempt));
            return false;
        }
    }

    /// <summary>A life's place let go as its attempt is released: a place it holds handed to the life that waited longest, which is told; one it waits for
    /// left.</summary>
    void Leave(Life life)
    {
        lock (gate)
        {
            queued.RemoveAll(q => q.Life == life);
            if (!holding.Remove(life) || queued.Count == 0) return;
            var (next, attempt) = queued[0];
            queued.RemoveAt(0);
            holding.Add(next);
            next.Admit(attempt);
        }
    }

    /// <summary>Configuration's answer to a request about the session's attempt, a prepare naming its role and its place, withdrawn where it is stopped; what a
    /// refusal leads to is slice 4's.</summary>
    Task<Answer> Configured(string kind, string id, int attempt, string? role = null, Place? place = null, CancellationToken stopped = default)
    {
        var attrs = Attrs.None.With("session", id).With("attempt", attempt);
        foreach (var (name, value) in (ReadOnlySpan<(string, string?)>)[("role", role), ("workspace", place?.Workspace), ("repository", place?.Repository),
            ("room", place?.Room)])
            if (value is not null) attrs = attrs.With(name, value);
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

    /// <summary>The kernel's word on a message, with why where it said.</summary>
    static string Why(Answer answer) => answer.Reason is null ? answer.Word ?? "" : $"{answer.Word}: {answer.Reason}";

    static Message Refusal(Message request, string why) => new(Refused, request.Subject) { Text = $"{request.Kind} is refused: {why}" };
}
