using System.Collections.Immutable;
using System.Globalization;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>The runtime's numbers (note 41), given when it opens; slice 1 reads one: how many runs may be resident at once, admission's stand-in (D27).
/// </summary>
public sealed record Policy(int Resident);

/// <summary>The runtime on the bus (note 41), a charter member. At its start it declares and joins its taking group; then it serves `session.start`, each
/// session living beside its loop, and carries out the door `hand_back` as its service. A session is prepared by configuration, run by the driver of its
/// cast's provider and acts through the consumer configuration opened for it; what the runtime writes about it, it folds into its table as it writes.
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
    readonly Queue<TaskCompletionSource> queued = [];
    readonly Dictionary<string, Life> living = [];
    readonly CancellationTokenSource stop = new();
    ImmutableDictionary<string, Session> table = ImmutableDictionary<string, Session>.Empty;
    int resident;

    RuntimeService(Handle handle, Func<long, Handle> attach, IReadOnlyDictionary<string, IDriver> drivers, Policy policy, TimeSpan lease, TimeProvider clock) =>
        (this.handle, this.attach, this.drivers, this.policy, this.lease, this.clock) = (handle, attach, drivers, policy, lease, clock);

    /// <summary>The service at its start: its group declared, as at every start, and joined, taking one request at a time. <paramref name="attach"/> is the
    /// wiring's, which hands it a session's consumer by its id; each driver serves the provider its card names. <paramref name="lease"/> is how long a take of
    /// its group holds unrenewed and how soon configuration and a door's service must take its requests; <paramref name="clock"/> is the kernel's.</summary>
    public static async Task<RuntimeService> OpenAsync(Handle handle, Func<long, Handle> attach, IEnumerable<IDriver> drivers, Policy policy, TimeSpan lease,
        TimeProvider clock)
    {
        await handle.DeclareAndJoinAsync(Requests, Served, 1, lease).ConfigureAwait(false);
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

    /// <summary>The door `hand_back`, carried out as its service: done for a session the runtime holds, which closes with its result at its turn's end;
    /// refused for any other maker.</summary>
    Task HandBackAsync(Read read)
    {
        var m = read.Message.Message;
        var known = read.Message.From is { } from && Table().Values.Any(s => s.Consumer == from);
        return handle.Acknowledge(read.Receipt, known ? new Message(Done, m.Subject) { Text = "handed back" } : Refusal(m, "only a session the runtime holds hands back"));
    }

    /// <summary>A session's life: prepared by configuration at attempt 1, then lived and, whatever comes of it, released. A failure, its prepare refused
    /// among them, ends the session with its reason; the runtime's stop ends it quietly.</summary>
    async Task LiveAsync(string id, Message start, Life life)
    {
        try
        {
            var prepared = await Configured(ConfigurationService.Prepare, id, start, life.Token).ConfigureAwait(false);
            if (prepared.Reply?.Message is not { Kind: ConfigurationService.Prepared } reply)
            {
                await Write(new SessionFact.Closed(id, Failed: $"it is not prepared: {prepared.Reply?.Message.Text ?? prepared.Reason}")).ConfigureAwait(false);
                return;
            }
            try { await PreparedAsync(id, start, Given.FromBody(reply.Body), life).ConfigureAwait(false); }
            catch (Exception e) when (e is not (ObjectDisposedException or OperationCanceledException))
            {
                await Write(new SessionFact.Closed(id, Failed: e.Message)).ConfigureAwait(false);
            }
            finally { await Configured(ConfigurationService.Release, id, start).ConfigureAwait(false); }
        }
        catch (Exception e) when (e is ObjectDisposedException or OperationCanceledException) { }
    }

    /// <summary>A prepared session: its consumer attached; `session.opened`, then its entries, the instructions and the brief; then, where its cast names a
    /// provider a driver serves, a run once one may be resident, which does its turns.</summary>
    async Task PreparedAsync(string id, Message start, Given given, Life life)
    {
        Cast? asked = new Cast(Text(start, "provider"), Text(start, "model"), Text(start, "effort")) is var named && named != new Cast() ? named : null;
        var cast = asked ?? given.Cast;
        await using var agent = attach(given.Consumer!.Value);
        var place = new Place(Text(start, "workspace"), Text(start, "repository"), Text(start, "room"));
        await Write(new SessionFact.Opened(id, 1, Text(start, "role")!, place, asked, agent.Consumer)).ConfigureAwait(false);
        await Write(new SessionFact.Entered(id, new Entry(1, Entry.Instructions, "", Pinned: true))).ConfigureAwait(false);
        var brief = new Entry(2, Entry.Brief, start.Body, Pinned: true);
        await Write(new SessionFact.Entered(id, brief)).ConfigureAwait(false);
        var provider = cast.Provider ?? throw new InvalidOperationException("no provider is cast for it");
        var driver = drivers.GetValueOrDefault(provider) ?? throw new InvalidOperationException($"no driver serves the provider {provider}");
        await Admitted(life.Token).ConfigureAwait(false);
        try { await RunTurnsAsync(id, life, agent, driver, cast, brief).ConfigureAwait(false); }
        finally { Freed(); }
    }

    /// <summary>A run, opened from the entries before the brief, `run.opened` written once it reports it is ready; then one turn, the brief its input: each
    /// completed report written as it comes, what ran kept for `turn.ended`. Its calls take the life's token, and none is waited on: what the run reports is,
    /// so a call that stalls holds nothing up. A turn that ends with a hand-back closes the session, then its run. A run the runtime closes itself, as its
    /// session fails or the runtime stops, is told closed by the runtime.</summary>
    async Task RunTurnsAsync(string id, Life life, Handle agent, IDriver driver, Cast cast, Entry brief)
    {
        var run = await driver.Open(new RunStart(id, cast, [.. Table()[id].Entries.Remove(brief)]), life, life.Token).ConfigureAwait(false);
        var (number, turn) = (Table()[id].Run + 1, Table()[id].Turn + 1);
        var (open, resident) = (true, false);
        try
        {
            if (await life.Next().ConfigureAwait(false) is not Report.Ready ready) throw new InvalidOperationException("its run's first report was not Ready");
            await Write(new SessionFact.RunOpened(id, number, cast.Provider!, ready.Mark)).ConfigureAwait(false);
            resident = true;
            await Write(new SessionFact.TurnStarted(id, number, turn, brief.N)).ConfigureAwait(false);
            life.Calling(run.Turn(brief, life.Token));
            Report.Ran? ran = null;
            while (true)
                switch (await life.Next().ConfigureAwait(false))
                {
                    case Report.Ran r:
                        ran = r;
                        break;
                    case Report.Text t:
                        await Write(new SessionFact.Entered(id, new Entry(Table()[id].Entries.Count + 1, Entry.Said, t.Said))).ConfigureAwait(false);
                        break;
                    case Report.ActProposed a:
                        await ActAsync(id, life, agent, run, a).ConfigureAwait(false);
                        break;
                    case Report.TurnEnded e:
                        await Write(new SessionFact.TurnEnded(id, number, turn, ran!, e.Reason)).ConfigureAwait(false);
                        if (Table()[id].Result is not { } result) break;
                        await Write(new SessionFact.Closed(id, result)).ConfigureAwait(false);
                        open = false;
                        await run.DisposeAsync().ConfigureAwait(false);
                        break;
                    case Report.RunEnded e:
                        resident = false;
                        await Write(new SessionFact.RunClosed(id, number, e.Reason)).ConfigureAwait(false);
                        return;
                }
        }
        finally
        {
            if (open) await run.DisposeAsync().ConfigureAwait(false);
            if (resident) await Write(new SessionFact.RunClosed(id, number, "closed by the runtime")).ConfigureAwait(false);
        }
    }

    /// <summary>An act on one of Daoris's doors, written ahead: its intent; then its decision, the door's request published by the session's consumer, which
    /// the gate judges and the door's service takes, following from the intent; then its outcome, following from the request, and its result given to the
    /// run. A refusal, the gate's or the service's, is the act's result; the runtime's stop withdraws the request.</summary>
    async Task ActAsync(string id, Life life, Handle agent, IRun run, Report.ActProposed act)
    {
        var at = Table()[id];
        var intent = await Write(new SessionFact.ActIntended(id, at.Run, at.Turn, act.Act, act.Door, act.Input)).ConfigureAwait(false);
        var answer = await agent.CallAsync(new Message(Act(act.Door), id)
        {
            Request = true, Deadline = clock.GetUtcNow() + lease, Re = intent.Seq, Body = act.Input,
        }, cancel: life.Token).ConfigureAwait(false);
        var (end, text) = answer.Reply?.Message is { Kind: Done } done ? (ActEnd.Done, done.Text ?? "")
            : (ActEnd.Refused, answer.Reply?.Message.Text ?? $"{answer.Word}: {answer.Reason}");
        await Write(new SessionFact.ActEnded(id, act.Act, end, text), answer.Seq).ConfigureAwait(false);
        life.Calling(run.Result(act.Act, end, text, life.Token));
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

    /// <summary>A run may open while fewer are resident than the policy allows; otherwise its session waits its turn, first in, first out, until it is stopped.
    /// </summary>
    Task Admitted(CancellationToken stopped)
    {
        lock (gate)
        {
            if (resident < policy.Resident)
            {
                resident++;
                return Task.CompletedTask;
            }
            var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            queued.Enqueue(waiting);
            return waiting.Task.WaitAsync(stopped);
        }
    }

    /// <summary>A run gone: the session that waited longest opens its run in its place.</summary>
    void Freed()
    {
        lock (gate)
            if (queued.TryDequeue(out var next)) next.SetResult();
            else resident--;
    }

    /// <summary>Configuration's answer to a request about the session's first attempt, a prepare naming its role and its place as the start does, withdrawn
    /// where it is stopped; what a refusal leads to is slice 4's.</summary>
    Task<Answer> Configured(string kind, string id, Message start, CancellationToken stopped = default)
    {
        var attrs = Attrs.None.With("session", id).With("attempt", 1);
        if (kind == ConfigurationService.Prepare)
            foreach (var name in (string[])["role", "workspace", "repository", "room"])
                if (start.Attrs[name] is { } value) attrs = attrs.With(name, value);
        return handle.CallAsync(new Message(kind, id) { Request = true, Deadline = clock.GetUtcNow() + lease, Attrs = attrs }, cancel: stopped);
    }

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;

    static Message Refusal(Message request, string why) => new(Refused, request.Subject) { Text = $"{request.Kind} is refused: {why}" };
}
