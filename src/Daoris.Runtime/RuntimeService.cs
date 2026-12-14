using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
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

/// <summary>The runtime on the bus (note 41), a charter member. At its start it joins its taking group, then folds the record before taking requests.
/// Then it serves `session.start`, each session living beside its loop, hands each of the person's verbs to its session's life, and
/// serves `hand_back`, `ask` and `helper.start`. A session's life reads what comes to it in order, gives each to the machine, writes the facts the machine
/// names, folding each into the table as it writes, and carries out its actions: preparing each attempt with configuration or its parent, the run of its cast's
/// provider's driver, and acts published through the attempt's consumer, whose answers it reads as they come, beside the verbs.
/// </summary>
public sealed class RuntimeService
{
    public const string Requests = "runtime";
    /// <summary>A start carries the role and the place (`role`, `workspace`, and `repository` or `room`, as configuration's prepare takes them), the cast where
    /// it asks one (`provider`, `model`, `effort`; the settings' otherwise) and the brief as its body; it is answered started, `session` the session's id.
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
    /// <summary>A door's service answers its act done.</summary>
    public const string Done = "act.done@1";
    public const string Park = "runtime.park@1", WorkReady = "work.ready@1", Reset = "work.reset@1";
    public const string WorkAsk = "work.ask@1", WorkAnswer = "work.answer@1", WorkInterrupted = "work.interrupted@1", Answered = "session.answered@1";

    /// <summary>The request a session's consumer publishes for an act on one of Daoris's doors, by the door's name.</summary>
    public static string Act(string door) => $"act.{door}@1";

    /// <summary>The message a session's consumer publishes for an act of the provider's own, by its class, which nobody takes: being allowed to publish it is
    /// the permission.</summary>
    public static string Own(ActClass of) => $"act.own.{of.ToString().ToLowerInvariant()}@1";

    /// <summary>The folder under Daoris's home where results too large for their entries are kept, each as `results/session/intent-seq.txt`.</summary>
    public const string Results = "results";

    /// <summary>The door `hand_back`'s request, its body the result.</summary>
    public static readonly string HandBack = Act(Session.HandBack);
    public static readonly string Ask = Act(Session.Ask);
    public static readonly string HelperStart = Act(Session.HelperStart);

    /// <summary>Every request note 41 has the runtime take, named now, since a group's kinds never change under its name; never `session.*`, which would take
    /// the runtime's own facts.</summary>
    static readonly string[] Served = [Start, Resume, Stop, Interrupt, Say, "session.move@1", Context, "runtime.drain@1", HandBack, Ask, HelperStart];

    readonly Handle handle;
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

    RuntimeService(Handle handle, ILease results, Func<long, Handle> attach, IReadOnlyDictionary<string, IDriver> drivers, Policy policy, TakeLeases leases,
        TimeProvider clock, Func<Place, string> folderOf)
    {
        this.handle = handle;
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
        var folder = $"{home.TrimEnd('/')}/{Results}";
        var opened = await new HalClient(handle).OpenLeaseAsync(folder, clock.GetUtcNow() + leases.Runtime, write: true).ConfigureAwait(false);
        var results = opened.Value ?? throw new InvalidOperationException($"the runtime's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
        try
        {
            var service = new RuntimeService(handle, results, attach, drivers.ToDictionary(d => d.Describe().Provider), policy, leases, clock, folderOf);
            await service.ReplayAsync().ConfigureAwait(false);
            return service;
        }
        catch
        {
            results.Dispose();
            throw;
        }
    }

    async Task ReplayAsync()
    {
        await handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, leases.Runtime).ConfigureAwait(false);
        const string watch = "runtime.facts";
        var through = await handle.DeclareAndJoinAsync(watch, SessionFact.Watched, fromStart: true).ConfigureAwait(false);
        var last = new Dictionary<string, SessionFact>();
        while (await handle.ReadThroughAsync(watch, through).ConfigureAwait(false) is { } read)
        {
            var fact = SessionFact.Read(read.Message.Message);
            Fold(fact, read.Message.Seq);
            last[fact.Session] = fact;
        }
        var recovered = new List<(string Id, ImmutableArray<Do> Actions)>();
        var parentsFirst = last.Keys.OrderBy(id => table[id].RequestedAt).ToArray();
        foreach (var id in parentsFirst)
        {
            var step = Machine.On(table[id], null, last[id]);
            await WriteAsync(step, null).ConfigureAwait(false);
            var s = table[id];
            if (s.State is SessionState.Done or SessionState.Failed) continue;
            if (s.Parent is { } parent && table[parent.Session].State is SessionState.Stopped or SessionState.Done or SessionState.Failed)
                await WriteAsync(Machine.On(s, null, new Input.ParentEnded()), null).ConfigureAwait(false);
            else if (s.Parent is { } owner && !table[owner.Session].Open.ContainsKey(owner.Act))
                await WriteAsync(Machine.On(s, null, new Input.Failed("the parent act already ended")), null).ConfigureAwait(false);
            else recovered.Add((id, step.Then));
        }
        foreach (var id in parentsFirst.Reverse())
        {
            var returns = table[id].Open.Values.Where(a => a.Child is not null).Select(a => Returned(table[a.Child!]));
            foreach (var result in returns.OfType<Input.Returned>().OrderBy(r => r.Seq))
                await WriteAsync(Machine.On(table[id], null, result), result.Seq).ConfigureAwait(false);
        }
        foreach (var (id, actions) in recovered.OrderBy(pair => table[pair.Id].QueuedAt))
        {
            var life = living[id] = new Life(stop.Token, actions);
            if (!table[id].Listening && actions.Any(action => action is Do.Prepare)) admission.Reserve(life);
        }
    }

    /// <summary>Serves until it is stopped or the handle's reads end, then stops the sessions it holds, each releasing what it was given while the handle
    /// lives, waits for them, and lets its lease go.</summary>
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
                    var body = JsonSerializer.Serialize(new { group = Requests, consumer = handle.Consumer });
                    await handle.SendAdmittedAsync(new Message(Kinds.GroupLeave, Requests) { Body = body }).ConfigureAwait(false);
                    ending = StopAsync();
                }
                if (ending is not null && await Task.WhenAny(next, ending).ConfigureAwait(false) == ending) break;
                if (await next.ConfigureAwait(false) is not { } read) break;
                if (read.Receipt == 0) continue;
                var m = read.Message.Message;
                try
                {
                    if (!read.Request && m.Kind == HalProtocol.ProcEnded && m.Attrs[HalProtocol.AttrNames.For] is Value.Number owner
                        && m.Attrs[HalProtocol.AttrNames.Tree] is Value.Text tree && m.Attrs[HalProtocol.AttrNames.Code] is Value.Number code)
                        living.Values.Select(l => l.Machine).FirstOrDefault(a => a?.Agent.Consumer == owner.V)?.Ended(tree.V, (int)code.V);
                    await (!read.Request ? handle.Acknowledge(read.Receipt)
                        : ending is not null ? handle.GiveBack(read.Receipt, clock.GetUtcNow())
                        : m.Kind == Start ? StartAsync(read)
                        : m.Kind == Context ? handle.Acknowledge(read.Receipt, ContextOf(m))
                        : m.Kind == HandBack || m.Kind == Ask || m.Kind == HelperStart ? DoorAsync(read)
                        : VerbOf(m) is { } verb ? AskAsync(read, verb)
                        : handle.Acknowledge(read.Receipt, Refusal(m, "the runtime does not serve it yet"))).ConfigureAwait(false);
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

    /// <summary>Record the start before giving out its id, the start's seq. A refused answer ends it before prepare.</summary>
    async Task StartAsync(Read read)
    {
        var id = read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        var m = read.Message.Message;
        var place = new Place(Text(m, "workspace"), Text(m, "repository"), Text(m, "room"));
        var cast = new Cast(Text(m, "provider"), Text(m, "model"), Text(m, "effort"));
        var start = new SessionFact.Requested(id, Text(m, "role")!, place, m.Body, cast == new Cast() ? null : cast);
        var step = Machine.On(null, null, start);
        await WriteAsync(step, read.Message.Seq).ConfigureAwait(false);
        var answered = await handle.Acknowledge(read.Receipt, new Message(Started, id) { Attrs = Attrs.None.With("session", id) }).ConfigureAwait(false);
        if (answered.Verdict != Verdict.Admitted)
        {
            await WriteAsync(Machine.On(Table()[id], null, new Input.Failed($"its start was not answered: {answered.Reason}")), null).ConfigureAwait(false);
            return;
        }
        StartLife(id, step.Then);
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

    /// <summary>A verb, handed to its session's life; one about a session no life holds, ended or never started, is refused as its state gives.</summary>
    Task AskAsync(Read read, Verb verb)
    {
        var asked = new Asked(read, verb, Renewing(handle, read, leases.Runtime));
        return living.TryGetValue(read.Message.Message.Subject, out var life) && life.Post(asked) ? Task.CompletedTask : Refuse(asked);
    }

    /// <summary>A verb no life will carry out, refused as the machine says its session's state gives.</summary>
    Task<Sent> Refuse(Asked asked) =>
        Reply(asked, Machine.On(Table().GetValueOrDefault(asked.Read.Message.Message.Subject), asked.Verb, asked.Verb)
            .Then.OfType<Do.Refuse>().FirstOrDefault()?.Why ?? "its session could not record its failure");

    Task DoorAsync(Read read)
    {
        var m = read.Message.Message;
        var known = read.Message.From is { } from && Table().Values.Any(s => s.Consumer == from);
        if (known)
        {
            try
            {
                if (m.Kind == Ask) Question.Read(m.Body);
                if (m.Kind == HelperStart) Helper.Read(m.Body);
            }
            catch (JsonException error) { return handle.Acknowledge(read.Receipt, Refusal(m, error.Message)); }
        }
        var result = m.Kind == HandBack ? "handed back" : read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        var why = m.Kind == HandBack ? "only a session the runtime holds hands back" : "the request has no session";
        return handle.Acknowledge(read.Receipt, known ? new Message(Done, m.Subject) { Text = result } : Refusal(m, why));
    }

    /// <summary>A session's life: the actions of its start or recovery, then what comes to it fed to the machine in order, until it is done or
    /// failed and holds nothing. The runtime's stop refuses outstanding verbs, closes the run and releases the attempt, leaving the state for recovery.</summary>
    async Task LiveAsync(string id, Life life)
    {
        string? failure = null;
        try
        {
            while (Table()[id] is not { State: SessionState.Done or SessionState.Failed, HasChildren: false } || life.Agent is not null)
            {
                var item = await life.Next().ConfigureAwait(false);
                try
                {
                    await StepAsync(id, life, item).ConfigureAwait(false);
                    if (Table()[id].Idle && life.Current?.Closing != true) life.Pull();
                }
                catch (Exception e) when (e is not (ObjectDisposedException or OperationCanceledException)
                    && Table()[id].Close is null)
                {
                    await StepAsync(id, life, new Input.Failed(e.Message)).ConfigureAwait(false);
                }
            }
        }
        catch (Exception e)
        {
            failure = e.Message;
            var shutdown = Machine.On(Table()[id], null, new Input.Shutdown());
            if (e is ObjectDisposedException or OperationCanceledException)
            {
                try { await WriteAsync(shutdown, null).ConfigureAwait(false); }
                catch (Exception) { } // The record can be gone before the run.
            }
            foreach (var action in shutdown.Then)
                try { await CarryAsync(id, life, action).ConfigureAwait(false); }
                catch (Exception) { }
        }
        finally
        {
            var sessions = Table();
            var s = sessions[id];
            EndChildren(s);
            if (s.Parent is { } parent && sessions[parent.Session].Open.ContainsKey(parent.Act))
                living.GetValueOrDefault(parent.Session)?.Post(Returned(s) ?? new(parent.Act, new(id, Failed: failure), null));
        }
        foreach (var left in life.Left())
            try { await (life.Token.IsCancellationRequested ? Reply(left, "the runtime is stopping") : Refuse(left)).ConfigureAwait(false); }
            catch (Exception) { }
    }

    void EndChildren(Session s)
    {
        foreach (var act in s.Open.Values)
            if (act.Child is { } child) living.GetValueOrDefault(child)?.Post(new Input.ParentEnded());
    }

    /// <summary>One step: what came made the machine's input, a verb taken into hand first; the facts the machine names written in their order, the first
    /// following from the message given, an act's publish where its answer came; then its actions carried out. The start's first prepare is an action
    /// carried out as it is. An act the card does not call decided is written seen.</summary>
    async Task StepAsync(string id, Life life, object item)
    {
        if (item is Read pulled)
        {
            await ReadWorkAsync(id, life, pulled).ConfigureAwait(false);
            return;
        }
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
        if (item is Asked asked) life.Hold(asked);
        var input = item switch
        {
            Asked a => a.Verb,
            Life.FromRun sent => RunReports.Read(s, sent, policy.Retries),
            _ => item,
        };
        if (input is Input.Admission or Input.FromRun { What: SessionFact.RunOpened } && life.Work is { Ended.IsCancellationRequested: true })
            input = new Input.Withdrawn();
        var step = Machine.On(s, life.InHand?.Verb, input, life.Card?.MidTurn ?? false, life.Agent is not null, life.Budget, life.Current?.Closing == true);
        await WriteAsync(step, item switch { Input.Published p => p.Answer.Seq, Input.Returned r => r.Seq, _ => null }).ConfigureAwait(false);
        if (step.Written.Any(f => f is SessionFact.Became { State: SessionState.Stopped or SessionState.Done or SessionState.Failed })) EndChildren(s);
        var ended = s.Summarising ? null : step.Written.OfType<SessionFact.TurnEnded>().FirstOrDefault();
        if (life.Work is { } work && (ended is not null || input is Input.Withdrawn
            || input is Verb.Stop && (!s.Turning || s.Summarising) && Table()[id].State == SessionState.Stopped))
        {
            life.EndWork();
            if (ended is null && work.Message.Message.About is null || work.Ended.IsCancellationRequested || input is Input.Withdrawn)
                await life.Agent!.GiveBack(work.Receipt, clock.GetUtcNow()).ConfigureAwait(false);
            else
            {
                var reply = ended?.Reason == "yielded" ? new Message(WorkAnswer, work.Message.Message.Subject) { Body = s.LastText }
                    : new Message(WorkInterrupted, work.Message.Message.Subject);
                await life.Agent!.Acknowledge(work.Receipt, reply).ConfigureAwait(false);
            }
        }
        foreach (var action in step.Then) await CarryAsync(id, life, action).ConfigureAwait(false);
        if (!s.Parkable && Table()[id] is { Parkable: true } idle)
            await handle.SendAsync(new Message(Park, id)
            {
                About = idle.Consumer, Due = clock.GetUtcNow() + policy.Park, Body = JsonSerializer.Serialize(new Input.Park(idle.Run, idle.Turn)),
            }).ConfigureAwait(false);
    }

    static Input.Returned? Returned(Session s) => s is { Parent: { } parent, Close: { } close }
        ? new(parent.Act, close.Fact, close.Seq) : null;

    async Task ReadWorkAsync(string id, Life life, Read read)
    {
        var agent = life.Agent!;
        var m = read.Message.Message;
        if (read.Request)
        {
            if (Table()[id] is not { Idle: true, Waiting.IsEmpty: true } idle || life.Current?.Closing == true || read.Ended.IsCancellationRequested)
            {
                await agent.GiveBack(read.Receipt, clock.GetUtcNow()).ConfigureAwait(false);
                await StepAsync(id, life, new Input.Wake()).ConfigureAwait(false);
                return;
            }
            if (m.About is null && !idle.Resident && !admission.Reserve(life, wait: false))
            {
                await agent.GiveBack(read.Receipt, clock.GetUtcNow()).ConfigureAwait(false);
                life.PausePull(policy.Backoff, clock);
                return;
            }
            life.Take(read, Renewing(agent, read, m.About is null ? leases.Queue : leases.Direct));
            await StepAsync(id, life, new Input.Wake(Entry.Question, m.Body)).ConfigureAwait(false);
            return;
        }
        await agent.Acknowledge(read.Receipt).ConfigureAwait(false);
        Input? input = m.Kind switch
        {
            Park => JsonSerializer.Deserialize<Input.Park>(m.Body),
            WorkReady => new Input.Wake(),
            Reset => new Input.Wake(Entry.Reset, m.Body),
            _ => null,
        };
        if (input is not null) await StepAsync(id, life, input).ConfigureAwait(false);
    }

    async Task WriteAsync(Machine.Step step, long? re)
    {
        foreach (var fact in step.Written)
        {
            var kept = await Kept(fact).ConfigureAwait(false);
            var sent = await handle.SendAdmittedAsync(kept.ToMessage(re)).ConfigureAwait(false);
            lock (gate) Fold(kept, sent.Seq);
            re = null;
        }
    }

    /// <summary>A fact as it is written: an act's result longer than the policy holds whole kept whole in a file through the runtime's lease, its entry
    /// holding its head and the path or the reason the write failed. Other facts pass through unchanged.</summary>
    async Task<SessionFact> Kept(SessionFact fact)
    {
        if (fact is not SessionFact.ActEnded { Result: var result } ended || result.Text.Length <= policy.Whole) return fact;
        var path = $"{ended.Session}/{Table()[ended.Session].Open[ended.Act].Seq}.txt";
        var head = result.Head(policy.Whole);
        try
        {
            await results.CreateFolderAsync(ended.Session).ConfigureAwait(false);
            await results.WriteWholeAsync(path, Encoding.UTF8.GetBytes(result.Text)).ConfigureAwait(false);
            return ended with { Result = head with { Kept = $"{Results}/{path}" } };
        }
        catch (HalFault fault)
        {
            return ended with { Result = head with { NotKept = fault.Message } };
        }
    }

    /// <summary>An action the machine named, carried out.</summary>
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
                await AdmitAsync(id, life).ConfigureAwait(false);
                break;
            case Do.Open opening:
                await OpenRunAsync(id, life, opening).ConfigureAwait(false);
                break;
            case Do.Turn t:
                if (life.Work is { Ended.IsCancellationRequested: true })
                {
                    var at = Table()[id];
                    await StepAsync(id, life, new Input.FromRun(at.Run, at.EndTurn("interrupted"))).ConfigureAwait(false);
                }
                else life.Current!.Call((run, ct) => run.Turn(t.Number, t.Input, ct));
                break;
            case Do.Notify:
                life.ResumePull();
                await handle.SendAdmittedAsync(new Message(WorkReady, id) { About = life.Agent!.Consumer }).ConfigureAwait(false);
                break;
            case Do.Say say:
                life.Current!.Call((run, ct) => run.Say(say.Running, say.Message, ct));
                break;
            case Do.Interrupt i:
                life.Current!.Call((run, ct) => run.Interrupt(i.Running, ct));
                life.Current.Bound(new Life.Due(i.Running), policy.Ending, clock);
                break;
            case Do.Publish p:
                var (publishing, agent, act) = (life.Current!, life.Agent!, Publication(Table()[id].Open[p.Act]));
                publishing.Await(async ct => new Input.Published(p.Act, await agent.CallAsync(act, cancel: act.Request ? life.Token : ct).ConfigureAwait(false)));
                break;
            case Do.Ask q:
                var asker = life.Agent!;
                var asking = Table()[id];
                var question = asking.Questions[q.Question];
                var target = question.Session is { } sessionId ? living.GetValueOrDefault(sessionId) : null;
                Task<Answer> Explain(string role) => Configured(ConfigurationService.Explain, id, asking.Attempt, role, asking.Place, life.Token);
                _ = life.AwaitAsync(asker, question.AskAsync(q.Question, asker, target, Explain, clock, life.Token));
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
                if (life.Reading is { } reading && !life.Token.IsCancellationRequested && Table()[id] is { Serves: true, State: SessionState.Stopped })
                {
                    if (!reading.IsCompleted) await CarryAsync(id, life, new Do.Notify()).ConfigureAwait(false);
                    if (await reading.WaitAsync(policy.Ending, clock).ConfigureAwait(false) is { } last)
                        await ReadWorkAsync(id, life, last).ConfigureAwait(false);
                }
                life.Release();
                await releasing.DisposeAsync().ConfigureAwait(false);
                if (Table()[id].Parent is null) await Configured(ConfigurationService.Release, id, Table()[id].Attempt).ConfigureAwait(false);
                else await ConfigurationService.EndConsumerAsync(handle, releasing.Consumer, id, "released").ConfigureAwait(false);
                break;
            case Do.Answer or Do.Refuse:
                if (life.Answered() is { } asked) await Reply(asked, (action as Do.Refuse)?.Why).ConfigureAwait(false);
                break;
        }
    }

    async Task<(Given? Given, Handle? Agent, string? Why)> OpenHelperAsync(string id, Parent parent, CancellationToken opening)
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
        var open = new Message(Kinds.ConsumerOpen, id) { Body = """{"attrs":{"kind":"helper"}}""" };
        var answer = await attempt.Agent.CallAsync(open, cancel: opening).ConfigureAwait(false);
        if (answer.Made is not { } consumer) return (null, null, Machine.Why(answer));
        var given = attempt.Given with { Consumer = consumer, Queues = attempt.Given.Queues.Clear() };
        return (given, opening.IsCancellationRequested ? null : attach(consumer), null);
    }

    async Task PrepareAsync(string id, Life life, Do.Prepare p)
    {
        Given given;
        Handle agent;
        if (Table()[id].Parent is { } parent)
        {
            var (opened, stopped) = await life.PrepareAsync(ct => OpenHelperAsync(id, parent, ct)).ConfigureAwait(false);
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
            var prepared = await Configured(ConfigurationService.Prepare, id, p.Attempt, p.Role, p.Place, life.Token).ConfigureAwait(false);
            if (prepared.Reply?.Message is not { Kind: ConfigurationService.Prepared } reply)
            {
                if (prepared.Word == Kinds.Ended) life.Token.ThrowIfCancellationRequested();
                await StepAsync(id, life, new Input.Unprepared(prepared.Reply?.Message.Text ?? Machine.Why(prepared))).ConfigureAwait(false);
                return;
            }
            given = Given.FromBody(reply.Body);
            agent = attach(given.Consumer!.Value);
        }
        life.Machine = new RunMachine(agent, handle.Consumer, detached.Token, clock, leases.Runtime);
        var cast = p.Asked ?? given.Cast;
        life.Driver = cast.Provider is { } provider ? drivers.GetValueOrDefault(provider) : null;
        life.Given = given with { Cast = cast };
        life.Budget = life.Card is { } card ? WindowBudget.For(card, life.Given, policy) : null;
        await StepAsync(id, life, new Input.Prepared(new SessionFact.Opened(id, p.Attempt, p.Role, p.Place, p.Asked, agent.Consumer, !given.Queues.IsEmpty)))
            .ConfigureAwait(false);
    }

    async Task OpenRunAsync(string id, Life life, Do.Open opening)
    {
        var given = life.Given!;
        var driver = life.Driver;
        var card = life.Card;
        if (opening.Summary is not null)
        {
            given = given with { Cast = life.Budget!.SummaryCast, Doors = given.Doors.Clear() };
            driver = given.Cast.Provider is { } provider ? drivers.GetValueOrDefault(provider) : null;
            card = driver?.Describe();
        }
        var session = Table()[id];
        var plan = Unavailable(given, card) is { } error ? new RunPlan.Failure(error)
            : RunPlan.Decide(session, card!, given, policy.Reserve, folderOf(session.Place), opening);
        if (plan is RunPlan.Seed seed)
        {
            life.Open(seed, driver!, card!);
            if (opening.Summary is not null)
                life.Current!.Bound(new TimeoutException("the summary timed out"), policy.SummaryTimeout, clock);
        }
        else
        {
            var why = ((RunPlan.Failure)plan).Why;
            await StepAsync(id, life, opening.Summary is { } pressure
                ? new Input.NoSummary(pressure, given.Cast, why) : new Input.Failed(why)).ConfigureAwait(false);
        }
    }

    static string? Unavailable(Given given, Card? card) => given.Cast.Provider is not { } provider ? "no provider is cast for it"
        : card is null ? $"no driver serves the provider {provider}"
        : given.Harness == Harness.Restricted && !card.Restrictable
            ? $"it is restricted, and the driver of {provider} cannot switch its provider's own tools off" : null;

    async Task AdmitAsync(string id, Life life)
    {
        life.Token.ThrowIfCancellationRequested();
        if (Unavailable(life.Given!, life.Card) is { } error) throw new InvalidOperationException(error);

        var attempt = Table()[id].Attempt;
        var given = admission.Admit(life, attempt);
        await StepAsync(id, life, new Input.Admission(attempt, given)).ConfigureAwait(false);
    }

    /// <summary>An act as the session's consumer publishes it for the gate to judge, following from its intent: for one of Daoris's doors the door's request,
    /// which the door's service takes; for one of the provider's own the message of its class, which nobody takes. Its answer is waited for beside the
    /// session's verbs. A door's request lives with the attempt, the provider's own with the run.</summary>
    Message Publication(OpenAct open) => open.Intent.Door is { } door
        ? new Message(Act(door), open.Intent.Session) { Request = true, Deadline = clock.GetUtcNow() + leases.Runtime, Re = open.Seq, Body = open.Intent.Input }
        : new Message(Own(open.Intent.Class), open.Intent.Session) { Re = open.Seq, Body = open.Intent.Input };

    void Fold(SessionFact fact, long seq)
    {
        if (fact is SessionFact.Requested { Parent: { } parent })
            table = table.SetItem(parent.Session, Session.Fold(table[parent.Session], fact, seq));
        table = table.SetItem(fact.Session, Session.Fold(table.GetValueOrDefault(fact.Session), fact, seq));
    }

    ImmutableDictionary<string, Session> Table()
    {
        lock (gate) return table;
    }

    ITimer Renewing(Handle reader, Read read, TimeSpan lease) =>
        clock.CreateTimer(_ => _ = Renew(reader, read.Receipt), null, lease / 2, lease / 2);

    static async Task Renew(Handle reader, long receipt)
    {
        try { await reader.Renew(receipt).ConfigureAwait(false); }
        catch (ObjectDisposedException) { }
    }

    /// <summary>A verb answered: done, or refused with the sentence given.</summary>
    async Task<Sent> Reply(Asked asked, string? refused)
    {
        using var renewal = asked.Renewal;
        var m = asked.Read.Message.Message;
        var answer = refused is null ? new Message(CarriedOut, m.Subject) : Refusal(m, refused);
        return await handle.Acknowledge(asked.Read.Receipt, answer).ConfigureAwait(false);
    }

    /// <summary>Configuration's answer to a request about the session's attempt, a prepare naming its role and its place, withdrawn where it is stopped.</summary>
    Task<Answer> Configured(string kind, string id, int attempt, string? role = null, Place? place = null, CancellationToken stopped = default)
    {
        var attrs = Attrs.None.With("session", id).With("attempt", attempt);
        foreach (var (name, value) in (ReadOnlySpan<(string, string?)>)[("role", role), ("workspace", place?.Workspace), ("repository", place?.Repository),
            ("room", place?.Room)])
            if (value is not null) attrs = attrs.With(name, value);
        return handle.CallAsync(new Message(kind, id) { Request = true, Deadline = clock.GetUtcNow() + leases.Runtime, Attrs = attrs }, cancel: stopped);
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
