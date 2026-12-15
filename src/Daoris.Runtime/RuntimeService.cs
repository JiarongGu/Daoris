using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed record TakeLeases(TimeSpan Runtime, TimeSpan Queue, TimeSpan Direct);

/// <summary>The runtime's numbers (note 41), given when it opens: how many runs may be resident at once, admission's stand-in (D27), how long to wait for
/// any interrupted turn and for close, whole results, retries, the window reserve, compaction and parking.</summary>
public sealed record Policy(int Resident, TimeSpan Ending, int Whole = Policy.WholeResult, int Retries = 2)
{
    public const int WholeResult = 16384;
    public int Reserve { get; init; } = 4096;
    public int Threshold { get; init; } = 80;
    public int Retain { get; init; } = 2;
    public int Head { get; init; } = 256;
    public Cast? CompactionCast { get; init; }
    public TimeSpan SummaryTimeout { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan Backoff { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan Park { get; init; } = TimeSpan.FromMinutes(5);
}

/// <summary>The bus service for sessions (note 41). Each session has its own life and inbox.</summary>
public sealed partial class RuntimeService
{
    public const string Requests = "runtime";
    /// <summary>A start carries the role and the place (`role`, `workspace`, and `repository` or `room`, as configuration's prepare takes them), the cast where
    /// it asks one (`provider`, `model`, `effort`, `account`; the settings' otherwise) and the brief as its body; it is answered started, `session` the session's id.
    /// A request the runtime's group takes and does not serve yet is answered refused, its text the sentence.</summary>
    public const string Start = "session.start@1", Started = "session.started@1", Refused = "runtime.refused@1";
    public const string Context = "session.context@1", ContextShown = "session.window@1";
    /// <summary>The person's verbs, each about the session its subject names: a message said to it, its body; its running turn interrupted; the session
    /// stopped; a stopped one resumed. Each is answered done once it is carried out, or refused with the sentence its session's state gives.</summary>
    public const string Say = "session.say@1", Interrupt = "session.interrupt@1", Stop = "session.stop@1", Resume = "session.resume@1",
        CarriedOut = "runtime.done@1";
    public const string Requested = "session.requested@1", Opened = "session.opened@1", Entered = "context.entry@1",
        RunOpened = "run.opened@1", TurnStarted = "turn.started@1",
        ActIntent = "act.intent@1", ActOutcome = "act.outcome@1", ActCutOff = "act.cutoff@1", TurnEnded = "turn.ended@1", Closed = "session.closed@1", RunClosed = "run.closed@1",
        Became = "session.state@1", Streamed = "session.stream@1", TurnRan = "turn.ran@1";
    public const string Taken = "context.taken@1", Deferred = "context.deferred@1", Used = "turn.usage@1", Filled = "context.fill@1",
        Compacted = "context.compacted@1", Limited = "account.limited@1", Malformed = "run.malformed@1";
    public const string Trimmed = "context.trimmed@1";
    public const string AccountUsed = "account.usage@1";
    public const string Moved = "session.moved@1";
    public const string Waiting = "session.waiting@1", ChangeLimit = "session.limit@1", LimitChanged = "session.limit.changed@1";
    /// <summary>A door's service answers its act done.</summary>
    public const string Done = "act.done@1";
    public const string Park = "runtime.park@1", WorkReady = "work.ready@1", Reset = "work.reset@1";
    public const string WorkAsk = "work.ask@1", WorkAnswer = "work.answer@1", WorkInterrupted = "work.interrupted@1", Answered = "session.answered@1";
    public const string QuestionSent = "session.asked@1";

    /// <summary>The request a session's consumer publishes for an act on one of Daoris's doors, by the door's name.</summary>
    public static string Act(string door) => $"act.{door}@1";

    /// <summary>The message a session's consumer publishes for an act of the provider's own, by its class, which nobody takes: being allowed to publish it is
    /// the permission.</summary>
    public static string Own(ActClass of) => $"act.own.{of.ToString().ToLowerInvariant()}@1";

    /// <summary>The door `hand_back`'s request, its body the result.</summary>
    public static readonly string HandBack = Act(Session.HandBack);
    public static readonly string Ask = Act(Session.Ask);
    public static readonly string HelperStart = Act(Session.HelperStart);

    /// <summary>Every request note 41 has the runtime take, named now, since a group's kinds never change under its name; never `session.*`, which would take
    /// the runtime's own facts.</summary>
    static readonly string[] Served = [Start, Resume, Stop, Interrupt, Say, ChangeLimit, "session.move@1", Context, "runtime.drain@1", HandBack, Ask, HelperStart];

    readonly Handle handle;
    readonly string home;
    readonly ILease results;
    readonly Func<long, Handle> attach;
    readonly Func<Place, string> folderOf;
    readonly IReadOnlyDictionary<string, IDriver> drivers;
    readonly Policy policy;
    readonly TakeLeases leases;
    readonly TimeProvider clock;
    readonly Lock gate = new();
    readonly Admission admission;
    readonly ConcurrentDictionary<string, Life> living = new();
    readonly CancellationTokenSource stop = new();
    readonly CancellationTokenSource detached = new();
    ImmutableDictionary<string, Session> table = ImmutableDictionary<string, Session>.Empty;

    RuntimeService(Handle handle, string home, ILease results, Func<long, Handle> attach, IReadOnlyDictionary<string, IDriver> drivers, Policy policy, TakeLeases leases,
        TimeProvider clock, Func<Place, string> folderOf)
    {
        this.handle = handle;
        this.home = home;
        this.results = results;
        this.attach = attach;
        this.folderOf = folderOf;
        this.drivers = drivers;
        this.policy = policy;
        this.leases = leases;
        this.clock = clock;
        admission = new Admission(policy.Resident);
    }

    /// <summary>The service at its start over Daoris's home (<paramref name="home"/>, a path as Hal's protocol takes one): its write lease on
    /// <see cref="Results"/>, its fold and its taking group, taking as many requests at once as come. <paramref name="attach"/> is the wiring's, which hands it a
    /// session's consumer by its id. The wiring resolves the place's working folder with <paramref name="folderOf"/>.
    /// Each driver serves the provider its card names. <paramref name="leases"/> gives the runtime group's lease (also the service request bound),
    /// configuration's queue lease and the kernel's direct lease. <paramref name="clock"/> is the kernel's. A lease Hal does not
    /// give is refused.</summary>
    public static async Task<RuntimeService> OpenAsync(Handle handle, string home, Func<long, Handle> attach, IEnumerable<IDriver> drivers, Policy policy,
        TakeLeases leases, TimeProvider clock, Func<Place, string> folderOf)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(policy.Retries);
        ArgumentOutOfRangeException.ThrowIfNegative(policy.Reserve);
        ArgumentOutOfRangeException.ThrowIfLessThan(policy.Threshold, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(policy.Threshold, 100);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(policy.Retain);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(policy.Head);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(policy.SummaryTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(policy.Ending, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(policy.Backoff, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(policy.Park, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leases.Queue, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leases.Direct, TimeSpan.Zero);
        home = home.TrimEnd('/');
        var folder = $"{home}/{Results}";
        var opened = await new HalClient(handle).OpenLeaseAsync(folder, clock.GetUtcNow() + leases.Runtime, write: true).ConfigureAwait(false);
        var results = opened.Value ?? throw new InvalidOperationException($"the runtime's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
        try
        {
            var service = new RuntimeService(handle, home, results, attach, drivers.ToDictionary(d => d.Describe().Provider), policy, leases, clock, folderOf);
            await service.ReplayAsync().ConfigureAwait(false);
            return service;
        }
        catch
        {
            results.Dispose();
            throw;
        }
    }

    Task LeaveAsync(string group) => handle.SendAdmittedAsync(new Message(Kinds.GroupLeave, group)
        { Body = JsonSerializer.Serialize(new { group, consumer = handle.Consumer }) });

    /// <summary>Serves until it is stopped or the handle's reads end, then closes the runs and lets its lease go.</summary>
    public async Task RunAsync(CancellationToken stopping = default)
    {
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = stopping.Register(() => requested.TrySetResult());
        Task? ending = null;
        try
        {
            lock (gate)
                foreach (var (id, life) in living) Begin(id, life);
            while (ending is not { IsCompleted: true })
            {
                var next = handle.ReadAsync();
                if (ending is null && await Task.WhenAny(requested.Task, next).ConfigureAwait(false) == requested.Task)
                {
                    await LeaveAsync(Requests).ConfigureAwait(false);
                    ending = StopAsync();
                }
                if (ending is not null && await Task.WhenAny(next, ending).ConfigureAwait(false) == ending) break;
                if (await next.ConfigureAwait(false) is not { } read) break;
                var m = read.Message.Message;
                try
                {
                    if (!read.Request && m.Kind == HalProtocol.ProcEnded && m.Attrs[HalProtocol.AttrNames.For] is Value.Number owner
                        && m.Attrs[HalProtocol.AttrNames.Tree] is Value.Text tree && m.Attrs[HalProtocol.AttrNames.Code] is Value.Number code)
                        living.Values.Select(l => l.Machine).FirstOrDefault(a => a?.Agent.Consumer == owner.V)?.Ended(tree.V, (int)code.V);
                    await (!read.Request ? handle.Acknowledge(read.Receipt)
                        : stopping.IsCancellationRequested ? handle.GiveBack(read.Receipt, clock.GetUtcNow())
                        : m.Kind switch
                        {
                            Start or ChangeLimit => WithPolicyAsync(read),
                            Context => handle.Acknowledge(read.Receipt, ContextOf(m)),
                            Say => AskAsync(read, new Verb.Say(m.Body)),
                            Stop => AskAsync(read, new Verb.Stop()),
                            Interrupt => AskAsync(read, new Verb.Interrupt()),
                            Resume => AskAsync(read, new Verb.Resume()),
                            _ when m.Kind == HandBack || m.Kind == Ask || m.Kind == HelperStart => DoorAsync(read),
                            _ => handle.Acknowledge(read.Receipt, Refusal(m, "the runtime does not serve it yet")),
                        }).ConfigureAwait(false);
                }
                catch (ObjectDisposedException) { }
            }
        }
        finally
        {
            detached.Cancel();
            await (ending ?? StopAsync()).ConfigureAwait(false);
            detached.Dispose();
        }
    }

    async Task StopAsync()
    {
        try
        {
            await stop.CancelAsync().ConfigureAwait(false);
            Task[] tasks;
            lock (gate) tasks = [.. living.Values.Select(l => l.Ended)];
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        finally
        {
            foreach (var life in living.Values) life.Dispose();
            stop.Dispose();
            results.Dispose();
        }
    }

    /// <summary>Record the start and give out its id, the start's seq, together.</summary>
    async Task StartAsync(Read read, ImmutableArray<LimitStep>? onLimit)
    {
        var id = read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        var m = read.Message.Message;
        var place = new Place(Text(m, "workspace"), Text(m, "repository"), Text(m, "room"));
        var start = new SessionFact.Requested(id, Text(m, "role")!, place, m.Body, ConfigurationService.RequestedCast(m), OnLimit: onLimit);
        var step = Machine.On(null, null, start).Following(read.Message.Seq);
        var reply = new Message(Started, id) { Attrs = Attrs.None.With("session", id) };
        try
        {
            if (await WriteAsync(step, (u, on) => on(u.Acknowledge(read.Receipt, reply), () => Task.CompletedTask)).ConfigureAwait(false))
                StartLife(id, step.Then);
        }
        catch (FactRefused e) { await handle.Acknowledge(read.Receipt, Refusal(m, e.Message)).ConfigureAwait(false); }
    }

    void StartLife(string id, ImmutableArray<Do> actions)
    {
        lock (gate)
        {
            if (stop.IsCancellationRequested) return;
            foreach (var (ended, gone) in living.Where(l => l.Value.Ended.IsCompleted).ToList())
            {
                living.TryRemove(ended, out _);
                gone.Dispose();
            }
            var life = living[id] = new Life(stop.Token, actions);
            Begin(id, life);
        }
    }

    void Begin(string id, Life life) => life.Ended = Task.Run(() => LiveAsync(id, life));

    Message ContextOf(Message request) => Table().TryGetValue(request.Subject, out var session)
        ? new Message(ContextShown, session.Id) { Body = SessionContext.Of(session) }
        : Refusal(request, "it names no session of the runtime's");

    Task AskAsync(Read read, Verb verb)
    {
        if (read.Group is null) return handle.Acknowledge(read.Receipt, Refusal(read.Message.Message, "send the verb as a broadcast so the runtime can recover it"));
        var asked = new Asked(read, verb, Renewing(handle, read, leases.Runtime));
        return living.TryGetValue(read.Message.Message.Subject, out var life) && life.Post(asked) ? Task.CompletedTask : Refuse(asked);
    }

    /// <summary>A verb no life will carry out, refused as the machine says its session's state gives.</summary>
    async Task Refuse(Asked asked, string? why = null)
    {
        using var renewal = asked.Renewal;
        var m = asked.Read.Message.Message;
        why ??= Machine.On(Table().GetValueOrDefault(m.Subject), asked.Verb, asked.Verb)
            .Then.OfType<Do.Refuse>().FirstOrDefault()?.Why ?? "its session could not record its failure";
        await handle.Acknowledge(asked.Read.Receipt, Refusal(m, why)).ConfigureAwait(false);
    }

    Task DoorAsync(Read read)
    {
        var m = read.Message.Message;
        var known = Table().TryGetValue(m.Subject, out var session) && (session.Consumer == read.Message.From
            || session.PendingActs.Any(a => a.Seq == m.Re && a.Intent.Door is { } door && Act(door) == m.Kind
                && ActKey(a.Intent) == m.Key && a.Intent.Input == m.Body));
        if (!known) return handle.Acknowledge(read.Receipt, Refusal(m,
            m.Kind == HandBack ? "only a session the runtime holds hands back" : "the request has no session"));
        try
        {
            if (m.Kind == Ask) Question.Read(m.Body);
            if (m.Kind == HelperStart) Helper.Read(m.Body);
        }
        catch (JsonException error) { return handle.Acknowledge(read.Receipt, Refusal(m, error.Message)); }
        var result = m.Kind == HandBack ? "handed back" : read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        return handle.Acknowledge(read.Receipt, new Message(Done, m.Subject) { Text = result });
    }

    /// <summary>A session's life: the actions of its start or recovery, then what comes to it fed to the machine in order, until it is done or
    /// failed and holds nothing. Shutdown refuses outstanding verbs and closes the run, leaving outstanding work for recovery.</summary>
    async Task LiveAsync(string id, Life life)
    {
        try
        {
            do
            {
                var item = await life.Next().ConfigureAwait(false);
                life.Token.ThrowIfCancellationRequested();
                try
                {
                    await StepAsync(id, life, item).ConfigureAwait(false);
                    if (Table()[id].Idle && life.Current?.Closing != true) life.Pull();
                }
                catch (Exception e) when (!life.Token.IsCancellationRequested && !Table()[id].Ended)
                {
                    await StepAsync(id, life, new Input.Failed(e.Message)).ConfigureAwait(false);
                }
            } while (Table()[id] is not { Ended: true, HasChildren: false } || life.Agent is not null);
        }
        catch (Exception e)
        {
            var stopping = life.Token.IsCancellationRequested;
            var cleanup = stopping ? Machine.On(Table()[id], null, new Input.Shutdown())
                : new Machine.Step([], [new Do.Close(), new Do.Release()]);
            if (stopping && e is ObjectDisposedException or OperationCanceledException)
            {
                try { await WriteAsync(cleanup).ConfigureAwait(false); }
                catch (Exception) { } // The record can be gone before the run.
            }
            foreach (var action in cleanup.Then)
                try { await CarryAsync(id, life, action).ConfigureAwait(false); }
                catch (Exception) { }
            if (!stopping)
            {
                var sessions = Table();
                var s = sessions[id];
                EndChildren(s);
                if (s is { Close: null, Parent: { } parent } && sessions[parent.Session].Open.ContainsKey(parent.Act))
                    living.GetValueOrDefault(parent.Session)?.Post(new Input.Returned(parent.Act, new(id, Failed: e.Message), null));
            }
        }
        foreach (var left in life.Left())
            try { await Refuse(left, life.Token.IsCancellationRequested ? "the runtime is stopping" : null).ConfigureAwait(false); }
            catch (Exception) { }
    }

    void EndChildren(Session s)
    {
        foreach (var act in s.Open.Values)
            if (act.Child is { } child) living.GetValueOrDefault(child)?.Post(new Input.ParentEnded());
    }

    async Task StepAsync(string id, Life life, object item)
    {
        if (item is Do first)
        {
            await CarryAsync(id, life, first).ConfigureAwait(false);
            return;
        }
        var s = Table()[id];
        if (item is Life.Lookup ready)
        {
            try
            {
                if (life.Agent is null && s.Listening) await PrepareAsync(id, life, Machine.Prepare(s)).ConfigureAwait(false);
            }
            finally { ready.TrySetResult(life.Agent is { } agent ? new(agent, life.Given!) : null); }
            return;
        }
        var input = item switch
        {
            Asked asked => life.Hold(asked),
            Read { Request: true } read when s.Wait is not null || life.Work is not null => new Input.Offer(read.Message.Message.Body),
            Read { Request: true } read => Offer(life, read),
            Read { Message.Message: { Kind: Park } m } => JsonSerializer.Deserialize<Input.Park>(m.Body),
            Read { Message.Message.Kind: WorkReady } => new Input.Wake(),
            Read { Message.Message: { Kind: Reset } m } when m.Subject == id && s.Wait is { } wait
                && m.Due?.ToUnixTimeMilliseconds() == wait.Next.ToUnixTimeMilliseconds() => ReadReset(m.Body),
            Read => null,
            Life.FromRun sent => RunReports.Read(s, sent, policy.Retries, clock.GetUtcNow(), life.Given!.OnLimit),
            _ => item,
        };
        if (input is Input.FromRun { What: SessionFact.TurnEnded { Reason: "limited" } end } report && s.Turning)
        {
            s = BeforeEnd(s);
            if (!s.Summarising && !s.Inactive && s.Result is null)
            {
                var decision = await ChooseAsync(Session.Fold(s, end), life, s.OnLimit ?? report.OnLimit, report.At).ConfigureAwait(false);
                input = report with { Move = decision.Move, Earlier = decision.Earlier };
            }
        }
        if (input is Verb.ChangeLimit change && s is { Wait: not null, Listening: true })
        {
            var decision = await ChooseAsync(s, life, change.Steps, clock.GetUtcNow()).ConfigureAwait(false);
            input = change with { Move = decision.Move, Earlier = decision.Earlier };
        }
        var step = input is null ? Machine.Nothing :
            Machine.On(s, life.InHand?.Verb, input, life.Provider.Card?.MidTurn ?? false, life.Agent is not null, life.Budget, life.Current?.Closing == true, life.Take);
        await ApplyAsync(s, life, step, input, item as Read).ConfigureAwait(false);
    }

    async Task CarryAsync(string id, Life life, Do action)
    {
        switch (action)
        {
            case Do.Prepare p:
                await PrepareAsync(id, life, p).ConfigureAwait(false);
                break;
            case Do.Start start:
                StartLife(start.Child, [Machine.Prepare(Table()[start.Child])]);
                break;
            case Do.Admit:
                life.Token.ThrowIfCancellationRequested();
                await StepAsync(id, life, Unavailable(life.Given!, life.Provider.Card) is { } unavailable
                    ? new Input.Failed(unavailable) : admission.Admit(life)).ConfigureAwait(false);
                break;
            case Do.Open opening:
                await OpenRunAsync(id, life, opening).ConfigureAwait(false);
                break;
            case Do.Reserve reserve:
                await StepAsync(id, life, reserve.Offer with { Reserved = admission.Reserve(life, wait: false) }).ConfigureAwait(false);
                break;
            case Do.GiveBack or Do.Reply:
                life.EndWork();
                if (action is Do.GiveBack { Pause: true }) life.PausePull(policy.Backoff, clock);
                break;
            case Do.Notify:
                life.ResumePull();
                break;
            case Do.Turn when Machine.BeforeTurn(life.Take) is { } lost:
                await StepAsync(id, life, lost).ConfigureAwait(false);
                break;
            case Do.Turn t:
                life.Current!.Call((run, ct) => run.Turn(t.Number, t.Input, ct));
                break;
            case Do.Say say:
                life.Current!.Call((run, ct) => run.Say(say.Running, say.Message, ct));
                break;
            case Do.Interrupt i:
                life.Current!.Call((run, ct) => run.Interrupt(i.Running, ct));
                life.Current.Bound(new Life.Due(i.Running), policy.Ending, clock);
                break;
            case Do.Ask q:
                _ = life.AwaitAsync(life.Agent!, RouteAsync(Table()[id], q.Question, life.Token));
                break;
            case Do.Decide d:
                life.Current?.Call((run, ct) => run.Decide(d.Act, d.Allow, d.Why, ct));
                break;
            case Do.Result r:
                life.Current?.Call((run, ct) => run.Result(r.Act, r.End, r.Text, ct));
                break;
            case Do.Close close when life.Current is { } closing:
                if (close.DropReports) life.Detach();
                try { await closing.CloseAsync(policy.Ending, clock).ConfigureAwait(false); }
                catch (Exception error)
                {
                    life.Detach();
                    if (!close.DropReports) await StepAsync(id, life, new Input.CloseFailed(error.Message)).ConfigureAwait(false);
                }
                break;
            case Do.Backoff b:
                life.Backoff(new Input.Retry(b.Attempt, b.Run), policy.Backoff, clock);
                break;
            case Do.Leave or Do.Release:
                life.Detach();
                admission.Leave(life);
                if (action is Do.Leave || life.Agent is not { } releasing) break;
                if (action is Do.Release { Drain: true } && life.Reading is { } reading && !life.Token.IsCancellationRequested
                    && await reading.WaitAsync(policy.Ending, clock).ConfigureAwait(false) is { } last)
                    await StepAsync(id, life, last).ConfigureAwait(false);
                life.Release();
                await releasing.DisposeAsync().ConfigureAwait(false);
                if (Table()[id].Parent is null) await Configured(ConfigurationService.Release, id, life.Prepared).ConfigureAwait(false);
                else await ConfigurationService.EndConsumerAsync(handle, releasing.Consumer, id, "released").ConfigureAwait(false);
                break;
        }
    }

    async Task<(Given? Given, Handle? Agent, string? Why)> OpenHelperAsync(string id, Parent parent, Cast? asked, CancellationToken opening)
    {
        Life.Attempt? attempt = null;
        if (!opening.IsCancellationRequested && living.TryGetValue(parent.Session, out var owner))
        {
            var lookup = owner.AttemptAsync();
            while (!opening.IsCancellationRequested)
                try
                {
                    attempt = await lookup.WaitAsync(leases.Runtime, clock, opening).ConfigureAwait(false);
                    break;
                }
                catch (TimeoutException) { }
                catch (OperationCanceledException) when (opening.IsCancellationRequested) { break; }
        }
        if (attempt is null || opening.IsCancellationRequested) return (null, null, "the parent has no consumer");
        var session = Table()[id];
        var given = attempt.Given;
        if (session.Selected is { } selected)
        {
            var (choice, error) = await ExplainAsync(session, selected.Cast, session.Moving?.Except, opening,
                automatic: selected is { Pinned: false, Cast.Account: not null }).ConfigureAwait(false);
            if (choice is null) return (null, null, error);
            given = given with { Cast = choice.Cast, Env = choice.Env, Pinned = choice.Pinned, Refusal = choice.Refusal };
        }
        else given = await given.ForRunAsync(asked, ExplainCast(session, opening)).ConfigureAwait(false);
        if (given.Refusal is { } why) return (null, null, why);
        var open = ConfigurationService.OpenConsumer(id, given.ConsumerAttrs("helper", id));
        var answer = await attempt.Agent.CallAsync(open, cancel: opening).ConfigureAwait(false);
        if (answer.Made is not { } consumer) return (null, null, Machine.Why(answer));
        return (given with { Consumer = consumer, Queues = given.Queues.Clear() }, opening.IsCancellationRequested ? null : attach(consumer), null);
    }

    Input.Offer Offer(Life life, Read read) => life.Offer(read, Renewing(life.Agent!, read, read.Group is null ? leases.Direct : leases.Queue));

    async Task PrepareAsync(string id, Life life, Do.Prepare p)
    {
        Given given;
        Handle agent;
        var session = Table()[id];
        var reuse = session.Moving is null ? null : life.Agent;
        if (session.Parent is { } parent && reuse is null)
        {
            var (opened, stopped) = await life.PrepareAsync(ct => OpenHelperAsync(id, parent, p.Asked, ct)).ConfigureAwait(false);
            if (stopped)
            {
                if (opened.Agent is { } late) await late.DisposeAsync().ConfigureAwait(false);
                if (opened.Given?.Consumer is { } consumer)
                    await ConfigurationService.EndConsumerAsync(handle, consumer, id, "the open was stopped").ConfigureAwait(false);
                life.Token.ThrowIfCancellationRequested();
                if (life.InHand?.Verb is Verb.Resume) await StepAsync(id, life, new Input.Unprepared("the open was stopped")).ConfigureAwait(false);
                return;
            }
            if (opened.Why is { } why)
            {
                await StepAsync(id, life, new Input.Unprepared(why)).ConfigureAwait(false);
                return;
            }
            (given, agent) = (opened.Given!, opened.Agent!);
        }
        else
        {
            var selected = session.Selected;
            var prepared = await Configured(ConfigurationService.Prepare, id, p.Attempt, p.Role, p.Place, life.Token, selected?.Cast ?? p.Asked,
                session.Moving?.Except ?? [], reuse?.Consumer, session.Parent is not null, selected is { Pinned: false, Cast.Account: not null }).ConfigureAwait(false);
            if (prepared.Reply?.Message is not { Kind: ConfigurationService.Prepared } reply)
            {
                if (prepared.Word == Kinds.Ended) life.Token.ThrowIfCancellationRequested();
                await StepAsync(id, life, new Input.Unprepared(prepared.Reply?.Message.Text ?? Machine.Why(prepared))).ConfigureAwait(false);
                return;
            }
            given = Given.FromBody(reply.Body);
            agent = reuse ?? attach(given.Consumer!.Value);
            if (session.Parent is not null)
                given = life.Given! with { Cast = given.Cast, Env = given.Env, Pinned = given.Pinned };
        }
        life.Prepared = p.Attempt;
        life.Summary = null;
        if (reuse is null) life.Machine = new RunMachine(agent, handle.Consumer, detached.Token, clock, leases.Runtime);
        if (reuse is null && p.Work is { } work)
        {
            var resume = ResumeTake(id, work);
            var (answer, _) = await life.PrepareAsync(ct => agent.CallAsync(resume, cancel: ct)).ConfigureAwait(false);
            if (answer.Resumed is { } read) Offer(life, read);
        }
        life.Given = given;
        life.Provider = Provider(given.Cast);
        life.Budget = life.Provider.Card is { } card ? WindowBudget.For(card, given, policy) : null;
        life.Token.ThrowIfCancellationRequested();
        await StepAsync(id, life, new Input.Prepared(new SessionFact.Opened(id, p.Attempt, p.Role, p.Place, p.Asked, agent.Consumer, !given.Queues.IsEmpty)))
            .ConfigureAwait(false);
    }

    (IDriver?, Card?) Provider(Cast cast) => cast.Provider is { } name && drivers.TryGetValue(name, out var driver)
        ? (driver, driver.Describe()) : default;

    async Task OpenRunAsync(string id, Life life, Do.Open opening)
    {
        var session = Table()[id];
        var given = life.Given!;
        if (opening.Summary is not null)
        {
            if (life.Summary is { } cached) given = cached;
            else
            {
                var (summary, stopped) = await life.PrepareAsync(ct => given.ForSummaryAsync(policy.CompactionCast, ExplainCast(session, ct))).ConfigureAwait(false);
                if (stopped) return;
                given = summary with { Doors = summary.Doors.Clear() };
                if (given.Refusal is null) life.Summary = given;
            }
        }
        var (driver, card) = opening.Summary is null ? life.Provider : Provider(given.Cast);
        var plan = Unavailable(given, card) is { } error ? new RunPlan.Failure(error)
            : RunPlan.Decide(session, card!, given, policy.Reserve, folderOf(session.Place), opening);
        if (plan is RunPlan.Seed { Opened: { Summary: not null, Cast: var cast } }
            && Excluded(cast, clock.GetUtcNow()).Any(a => a.Account == cast.Account && a.Reset.Last.Summary))
            plan = new RunPlan.Failure("the summary account is limited");
        if (plan is RunPlan.Failure failure)
        {
            await StepAsync(id, life, opening.Summary is { } pressure
                ? new Input.NoSummary(pressure, given.Cast, failure.Why) : new Input.Failed(failure.Why)).ConfigureAwait(false);
            return;
        }
        life.Open((RunPlan.Seed)plan, driver!, card!);
        if (opening.Summary is not null)
            life.Current!.Bound(new TimeoutException("the summary timed out"), policy.SummaryTimeout, clock);
    }

    static string? Unavailable(Given given, Card? card) => given.Refusal is { } why ? why
        : given.Cast.Provider is not { } provider ? "no provider is cast for it"
        : card is null ? $"no driver serves the provider {provider}"
        : given.Harness == Harness.Restricted && !card.Restrictable
            ? $"it is restricted, and the driver of {provider} cannot switch its provider's own tools off" : null;

    ITimer Renewing(Handle reader, Read read, TimeSpan lease) =>
        clock.CreateTimer(_ => _ = Renew(reader, read.Receipt), null, lease / 2, lease / 2);

    static async Task Renew(Handle reader, long receipt)
    {
        try { await reader.Renew(receipt).ConfigureAwait(false); }
        catch (ObjectDisposedException) { }
    }

    Func<Cast, Task<Answer>> ExplainCast(Session session, CancellationToken stopped) =>
        cast => Configured(ConfigurationService.Explain, session.Id, session.Attempt, session.Role, session.Place, stopped, cast);

    /// <summary>Configuration's answer to a request about the session's attempt, a prepare naming its role and its place, withdrawn where it is stopped.</summary>
    Task<Answer> Configured(string kind, string id, int attempt, string? role = null, Place? place = null, CancellationToken stopped = default, Cast? cast = null,
        IEnumerable<string>? except = null, long? reuse = null, bool helper = false, bool automatic = false)
    {
        var attrs = Attrs.None.With("session", id).With("attempt", attempt);
        foreach (var (name, value) in (ReadOnlySpan<(string, string?)>)[("role", role), ("workspace", place?.Workspace), ("repository", place?.Repository),
            ("room", place?.Room), ("provider", cast?.Provider), ("model", cast?.Model), ("effort", cast?.Effort), ("account", cast?.Account)])
            if (value is not null) attrs = attrs.With(name, value);
        if (except is not null) attrs = attrs.With("except", Value.List(except));
        if (automatic) attrs = attrs.With("selection", "automatic");
        if (reuse is { } consumer) attrs = attrs.With("reuse", consumer).With("kind", helper ? "helper" : "agent");
        return handle.CallAsync(new Message(kind, id) { Request = true, Deadline = clock.GetUtcNow() + leases.Runtime, Attrs = attrs }, cancel: stopped);
    }

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;

    static Message ResumeTake(string id, WorkItem work) => new(Kinds.TakeResume, id) { Body = JsonSerializer.Serialize(work, SessionFact.Wire) };

    internal static Message Refusal(Message request, string why) => new(Refused, request.Subject) { Text = $"{request.Kind} is refused: {why}" };
}
