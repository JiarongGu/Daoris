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
        RunOpening = "run.opening@1", RunOpened = "run.opened@1", TurnStarted = "turn.started@1",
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
    readonly RunExits exits = new();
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
                        exits.Ended((long)owner.V, tree.V, (int)code.V);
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
                try
                {
                    if (life.Current is { } run) await run.Machine.SettleAsync().ConfigureAwait(false);
                    await WriteAsync(cleanup).ConfigureAwait(false);
                }
                catch (Exception) { } // The record can be gone before the run.
            }
            foreach (var action in cleanup.Then)
                try { await CarryAsync(id, life, action).ConfigureAwait(false); }
                catch (Exception) { }   // A lost runtime handle leaves any unproved opening for replay.
            // Detaching returns unstarted takes, including a read still on its way to the inbox.
            // A started question stays attached for recovery unless we were releasing it anyway.
            if (life.Agent is { } agent && (cleanup.Then.Any(a => a is Do.Release)
                || life.Work is { Started: false } || life.Work is null && life.Reading is not null))
            {
                life.Release();
                await agent.DisposeAsync().ConfigureAwait(false);
            }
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
        if (item is Life.FromRun { From: var owner, What: RunMachine.Registration request })
        {
            await owner.Machine.RegisterAsync(request, s, owner.Opened.Run, fact => WriteAsync(new([fact], []))).ConfigureAwait(false);
            return;
        }
        if (item is Life.FromRun { From: var warm, What: RunPlan.Seed cold })
        {
            await warm.ReseedAsync(cold).ConfigureAwait(false);
            return;
        }
        if (item is Life.Lookup ready)
        {
            try
            {
                if (life.Agent is null && s.Listening) await PrepareAsync(id, life, Machine.Prepare(s)).ConfigureAwait(false);
            }
            finally { ready.TrySetResult(life.Agent is { } agent ? new(agent, life.Given!) : null); }
            return;
        }
        if (!s.Resident && item is Life.FromRun { What: Life.SummaryDue, From: var opening })
            await opening.CloseAsync(policy.Ending, clock).ConfigureAwait(false);
        var input = item switch
        {
            Asked asked => life.Hold(asked),
            Read { Request: true } read when s.Limits.Wait is not null || life.Work is not null => new Input.Offer(read.Message.Message.Body),
            Read { Request: true } read => Offer(life, read),
            Read { Message.Message: { Kind: Park } m } => JsonSerializer.Deserialize<Input.Park>(m.Body),
            Read { Message.Message.Kind: WorkReady } => new Input.Wake(),
            Read { Message.Message: { Kind: Reset } m } when m.Subject == id && s.Limits.Wait is { } wait
                && m.Due?.ToUnixTimeMilliseconds() == wait.Next.ToUnixTimeMilliseconds() => ReadReset(m.Body),
            Read => null,
            Life.FromRun sent => RunReports.Read(s, sent, policy.Retries, clock.GetUtcNow()),
            _ => item,
        };
        var (before, transition) = await LimitInputAsync(s, life, input).ConfigureAwait(false);
        var step = transition is null ? Machine.Nothing :
            Machine.On(before, life.InHand?.Verb, transition, life.Provider.Card?.MidTurn ?? false, life.Agent is not null, life.Budget, life.Current?.Closing == true, life.Take);
        if (step.PendingClose is { } pending)
        {
            var run = life.Current!;
            await run.CloseAsync(policy.Ending, clock).ConfigureAwait(false);
            step = step.CheckExit(before, life.InHand?.Verb, life.Take, pending with { Exit = run.End?.Exit, LastLines = run.End?.LastLines });
        }
        await ApplyAsync(before, life, step, input, item as Read).ConfigureAwait(false);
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
                await StepAsync(id, life, RunPlan.Unavailable(life.Given!, life.Provider.Card) is { } unavailable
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
            case Do.Close close:
                await CloseRunAsync(id, life, close.DropReports).ConfigureAwait(false);
                break;
            case Do.Backoff b:
                life.Backoff(new Input.Retry(b.Attempt, b.Run), policy.Backoff, clock);
                break;
            case Do.Leave or Do.Release:
                await CloseRunAsync(id, life, true).ConfigureAwait(false);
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

    Input.Offer Offer(Life life, Read read) => life.Offer(read, Renewing(life.Agent!, read, read.Group is null ? leases.Direct : leases.Queue));

    (IDriver?, Card?) Provider(Cast cast) => cast.Provider is { } name && drivers.TryGetValue(name, out var driver)
        ? (driver, driver.Describe()) : default;

    async Task OpenRunAsync(string id, Life life, Do.Open opening)
    {
        // A replacement cannot depend on the machine having issued a matching Close first.
        await CloseRunAsync(id, life, true).ConfigureAwait(false);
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
        var plan = RunPlan.Unavailable(given, card) is { } error ? new RunPlan.Failure(error)
            : RunPlan.Decide(session, card!, given, policy.Reserve, folderOf(session.Place), opening);
        if (plan is RunPlan.Seed { Opened: { Summary: not null, Cast: var cast } }
            && Accounts.GetValueOrDefault((cast.Provider!, cast.Account))?.Limit is { Last.Summary: true } reset && reset.Next > clock.GetUtcNow())
            plan = new RunPlan.Failure("the summary account is limited");
        if (plan is RunPlan.Failure failure)
        {
            await StepAsync(id, life, opening.Summary is { } pressure
                ? new Input.NoSummary(pressure, given.Cast, failure.Why) : new Input.Failed(failure.Why)).ConfigureAwait(false);
            return;
        }
        life.Open((RunPlan.Seed)plan, driver!, card!,
            send => new RunMachine(life.Agent!, handle.Consumer, exits, detached.Token, clock, leases.Runtime, send, name => EndLaunchAsync(name, life.Token)));
        if (opening.Summary is not null)
            life.Current!.Bound(new Life.SummaryDue(), policy.SummaryTimeout, clock);
    }

    async Task CloseRunAsync(string id, Life life, bool drop)
    {
        if (life.Current is not { } run) return;
        if (drop) run.Detach();
        Exception? failed = null;
        if (!run.Closing)
        {
            try { await run.CloseAsync(policy.Ending, clock).ConfigureAwait(false); }
            catch (Exception error) { failed = error; }
        }
        // A driver failure is an input. Failure to prove the group empty must never take that path.
        await run.Machine.SettleAsync().ConfigureAwait(false);
        if (!drop)
        {
            if (failed is not null) await StepAsync(id, life, new Input.CloseFailed(failed.Message)).ConfigureAwait(false);
            return;
        }
        life.Detach();
        // A cancelled opening can have a group but no Ready or RunEnded to close it.
        var session = Table()[id];
        if (!session.Launches.IsEmpty && !life.Token.IsCancellationRequested)
            await WriteAsync(new([new SessionFact.RunClosed(id, run.Opened.Run, "closed by the runtime", RunCause.Cancelled)
                { Summary = run.Opened.Summary is not null }], [])).ConfigureAwait(false);
    }

    async Task EndLaunchAsync(string name, CancellationToken until, DateTimeOffset? recovery = null)
    {
        var hal = new HalClient(handle);
        while (true)
        {
            if (recovery is not null) until.ThrowIfCancellationRequested();
            try
            {
                // Shutdown still gets one bounded attempt. Replay has one lease for all calls and waits.
                using var bound = new CancellationTokenSource(policy.Ending, clock);
                using var linked = recovery is null ? null : CancellationTokenSource.CreateLinkedTokenSource(until, bound.Token);
                var token = linked?.Token ?? bound.Token;
                var result = await hal.EndGroupAsync(name, recovery ?? clock.GetUtcNow() + leases.Runtime, token)
                    .WaitAsync(token).ConfigureAwait(false);
                if (result.Done) return;
            }
            catch (Exception) { }   // A failed send leaves the same launch outstanding as a failed reply.
            await Task.Delay(policy.Backoff, clock, until).ConfigureAwait(false);
        }
    }

    ITimer Renewing(Handle reader, Read read, TimeSpan lease) =>
        clock.CreateTimer(_ => _ = Renew(reader, read.Receipt), null, lease / 2, lease / 2);

    static async Task Renew(Handle reader, long receipt)
    {
        try { await reader.Renew(receipt).ConfigureAwait(false); }
        catch (ObjectDisposedException) { }
    }

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;

    internal static Message Refusal(Message request, string why) => new(Refused, request.Subject) { Text = $"{request.Kind} is refused: {why}" };
}
