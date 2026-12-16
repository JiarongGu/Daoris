using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Configuration.RuntimeProtocol;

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
    /// <summary>The message a session's consumer publishes for an act of the provider's own, by its class, which nobody takes: being allowed to publish it is
    /// the permission.</summary>
    public static string Own(ActClass of) => $"act.own.{of.ToString().ToLowerInvariant()}@1";

    readonly Handle handle;
    readonly RecordWrites writes;
    readonly string home;
    ILease results = null!; // Acquired after claiming receipts, before OpenAsync returns.
    readonly Func<long, Handle> attach;
    readonly Dictionary<string, (IDriver Driver, Card Card)> drivers = [];
    readonly Policy policy;
    readonly TakeLeases leases;
    readonly TimeProvider clock;
    readonly Lock gate = new();
    readonly Admission admission;
    readonly ConcurrentDictionary<string, Life> living = new();
    readonly RunExits exits = new();
    readonly CancellationTokenSource stop = new();
    DateTimeOffset recoveredUntil;
    RestartRequired? restart;
    SessionTable table = new();

    public IReadOnlyDictionary<(string Provider, string? Account), AccountUsage> Accounts
    {
        get { lock (gate) return table.Accounts; }
    }

    RuntimeService(RecordWrites writes, string home, Func<long, Handle> attach, Policy policy, TakeLeases leases)
    {
        this.writes = writes;
        handle = writes.Handle;
        this.home = home;
        this.attach = attach;
        this.policy = policy;
        this.leases = leases;
        clock = writes.Clock;
        admission = new Admission(policy.Resident, gate, Post);
    }

    /// <summary>Claim the runtime group's committed requests before any service reads history or opens files.
    /// The caller holds the claim while starting the other services, then opens the runtime through it.</summary>
    public static async Task<Claim> ClaimAsync(Handle handle, string home, Func<long, Handle> attach, IEnumerable<IDriver> drivers, Policy policy,
        TakeLeases leases, TimeProvider clock, CancellationToken quit = default)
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
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leases.Runtime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leases.Queue, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leases.Direct, TimeSpan.Zero);
        var writes = new RecordWrites(handle, clock, leases.Runtime, policy.Backoff);
        var service = new RuntimeService(writes, home.TrimEnd('/'), attach, policy, leases);
        var (boot, held) = handle.AtOpen(new(Requests));
        var claim = new Claim(service, boot, quit);
        try
        {
            // Resume calculates Until from the declared group. Change it before the first take
            // so that the first midpoint and all later renewals use the same lease.
            await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, leases.Runtime, startAtCommit: true),
                claim.Starting).WaitAsync(claim.Starting).ConfigureAwait(false);
            await claim.ResumeAsync(held).ConfigureAwait(false);
            foreach (var driver in drivers)
            {
                var card = driver.Describe();
                service.drivers.Add(card.Provider, (driver, card));
            }
            claim.Starting.ThrowIfCancellationRequested();
            return claim;
        }
        catch
        {
            claim.Dispose();
            throw;
        }
    }

    /// <summary>Owns the renewals until replay answers the reclaimed verbs. Disposing a failed
    /// start stops renewing even when the kernel remains open to drain other services.</summary>
    public sealed class Claim : IDisposable
    {
        readonly RuntimeService service;
        readonly long boot;
        readonly CancellationTokenSource expiry, starting;
        Receipt?[] verbs = [];

        internal Claim(RuntimeService service, long boot, CancellationToken quit)
        {
            this.service = service;
            this.boot = boot;
            expiry = new(service.writes.Lease, service.clock);
            starting = CancellationTokenSource.CreateLinkedTokenSource(quit, expiry.Token);
            Starting = starting.Token;
        }

        public CancellationToken Starting { get; }

        internal async Task ResumeAsync(IEnumerable<HeldRequest> held)
        {
            async Task<Receipt?> Resume(HeldRequest request)
            {
                var receipt = await service.ResumeAsync(service.handle, Requests, new(request.Seq, Requests), Starting).ConfigureAwait(false);
                if (receipt?.Renewal is { } timer) Starting.Register(timer.Dispose);
                return receipt;
            }
            verbs = await Task.WhenAll(held.Select(Resume)).WaitAsync(Starting).ConfigureAwait(false);
        }

        /// <summary>After the other services have started, acquire the results lease and replay.
        /// A long history may span many renewals. Recovery writes have their own deadline.</summary>
        public async Task<RuntimeService> OpenAsync()
        {
            Starting.ThrowIfCancellationRequested();
            var writes = service.writes;
            var folder = $"{service.home}/{Results}";
            var hal = new HalClient(service.handle);
            var deadline = writes.Deadline;
            expiry.CancelAfter(writes.Lease);
            var opened = await writes.RetryAsync(() => hal.OpenLeaseAsync(folder, deadline, write: true, cancel: Starting),
                Starting, deadline).ConfigureAwait(false);
            expiry.CancelAfter(Timeout.InfiniteTimeSpan);
            if (opened.Value is null)
            {
                Starting.ThrowIfCancellationRequested();
                throw new InvalidOperationException($"the runtime's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
            }
            service.results = opened.Value;
            try
            {
                Starting.ThrowIfCancellationRequested();
                await service.ReplayAsync(boot, verbs.OfType<Receipt>(), Starting).ConfigureAwait(false);
                return service;
            }
            catch
            {
                service.results.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            starting.Cancel();
            starting.Dispose();
            expiry.Dispose();
        }
    }

    Task LeaveAsync(string group) => writes.RetryAsync(() => handle.SendAdmittedAsync(new Message(Kinds.GroupLeave, group)
        { Body = JsonSerializer.Serialize(new { group, consumer = handle.Consumer }) }));

    Task AnswerAsync(Read read, Message? reply = null, CancellationToken? until = null) =>
        writes.RetryAsync(() => handle.Acknowledge(read.Receipt, reply), until ?? stop.Token);

    Task ReturnAsync(Read read) => writes.RetryAsync(() => handle.GiveBack(read.Receipt, clock.GetUtcNow()));

    public sealed class RestartRequired(string session, Exception? cause)
        : InvalidOperationException($"session {session} needs a runtime restart", cause);

    /// <summary>Stop the reads and lives and leave the request group. Hal drains the trees.
    /// A failed or exhausted recovery faults the service with <see cref="RestartRequired"/>.</summary>
    public async Task RunAsync(CancellationToken stopping = default)
    {
        using var registration = stopping.Register(stop.Cancel);
        stopping = stop.Token;
        try
        {
            lock (gate)
                foreach (var (id, life) in living) Begin(id, life);
            while (await handle.ReadAsync(stopping).ConfigureAwait(false) is { } read)
            {
                var m = read.Message.Message;
                try
                {
                    if (!read.Request && m.Kind == HalProtocol.ProcEnded && m.Attrs[HalProtocol.AttrNames.For] is Value.Number owner
                        && m.Attrs[HalProtocol.AttrNames.Tree] is Value.Text tree && m.Attrs[HalProtocol.AttrNames.Code] is Value.Number code)
                        exits.Ended((long)owner.V, tree.V, (int)code.V);
                    await (!read.Request ? AnswerAsync(read)
                        : stopping.IsCancellationRequested ? ReturnAsync(read)
                        : m.Kind switch
                        {
                            Start when m.Attrs["onLimit"] is null => StartAsync(read, null),
                            Start or ChangeLimit when ReadSteps(m) is { } steps =>
                                m.Kind == Start ? StartAsync(read, steps) : AskAsync(read, new Verb.ChangeLimit(steps)),
                            Start or ChangeLimit => AnswerAsync(read, Refusal(m, "onLimit needs a nonempty list of limit steps")),
                            Context => AnswerAsync(read, ContextOf(m)),
                            Say => AskAsync(read, new Verb.Say(m.Body)),
                            Stop => AskAsync(read, new Verb.Stop()),
                            Interrupt => AskAsync(read, new Verb.Interrupt()),
                            Resume => AskAsync(read, new Verb.Resume()),
                            _ when m.Kind == HandBack || m.Kind == Ask || m.Kind == HelperStart => DoorAsync(read),
                            _ => AnswerAsync(read, Refusal(m, "the runtime does not serve it yet")),
                        }).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stopping.IsCancellationRequested)
                {
                    if (read.Request) await ReturnAsync(read).ConfigureAwait(false);
                }
            }
            if (stopping.IsCancellationRequested) await LeaveAsync(Requests).ConfigureAwait(false);
            if (restart is not null) throw restart;
        }
        catch (ObjectDisposedException) { }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            Task[] tasks;
            lock (gate) tasks = [.. living.Values.Select(l => l.Ended)];
            await Task.WhenAll(tasks).ConfigureAwait(false);
            stop.Dispose();
            results.Dispose();
        }
    }

    /// <summary>Record the start and give out its id, the start's seq, together.</summary>
    async Task StartAsync(Read read, ImmutableArray<LimitStep>? onLimit)
    {
        var id = read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        var m = read.Message.Message;
        var folder = Text(m, "folder")?.Trim();
        if (string.IsNullOrEmpty(folder))
        {
            await AnswerAsync(read, Refusal(m, "a start needs a folder")).ConfigureAwait(false);
            return;
        }
        var place = new Place(Text(m, "workspace"), Text(m, "repository"), Text(m, "room"));
        var start = new SessionFact.Requested(id, Text(m, "role")!, place, folder, m.Body, ConfigurationService.RequestedCast(m), OnLimit: onLimit);
        var step = Machine.On(null, null, start).Following(read.Message.Seq);
        var reply = new Message(Started, id) { Attrs = Attrs.None.With("session", id) };
        try
        {
            await WriteAsync(step, (u, on) => on(u.Acknowledge(read.Receipt, reply), () => Task.CompletedTask)).ConfigureAwait(false);
        }
        catch (FactRefused e) { await AnswerAsync(read, Refusal(m, e.Message)).ConfigureAwait(false); }
    }

    void Begin(string id, Life life) => life.Ended = Task.Run(() => SuperviseAsync(id, life));

    Message ContextOf(Message request) => Table().TryGetValue(request.Subject, out var session)
        ? new Message(ContextShown, session.Id) { Body = SessionContext.Of(session, policy.Reserve) }
        : Refusal(request, "it names no session of the runtime's");

    internal Life? LifeOf(string id) => living.GetValueOrDefault(id);

    bool Post(string id, object item)
    {
        lock (gate) return LifeOf(id)?.Post(item) == true;
    }

    internal Task<Life.Attempt?> AttemptAsync(string id)
    {
        var ready = new Life.Lookup();
        return Post(id, ready) ? ready.Task : Task.FromResult<Life.Attempt?>(null);
    }

    Task AskAsync(Read read, Verb verb)
    {
        if (read.Group is null) return AnswerAsync(read, Refusal(read.Message.Message, "send the verb as a broadcast so the runtime can recover it"));
        var asked = new Asked(read, verb, Renewing(handle, read));
        return Post(read.Message.Message.Subject, asked) ? Task.CompletedTask : Refuse(asked);
    }

    /// <summary>A verb no life will carry out, refused as the machine says its session's state gives.</summary>
    async Task Refuse(Asked asked, bool shutdown = false)
    {
        using var renewal = asked.Renewal;
        using var retry = CancellationTokenSource.CreateLinkedTokenSource(asked.Read.Ended, shutdown ? default : stop.Token);
        var m = asked.Read.Message.Message;
        var why = shutdown ? "the runtime is stopping" : Machine.On(Table().GetValueOrDefault(m.Subject), asked.Verb, asked.Verb)
            .Then.OfType<Do.Refuse>().FirstOrDefault()?.Why ?? "its session could not record its failure";
        try { await AnswerAsync(asked.Read, Refusal(m, why), retry.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (asked.Read.Ended.IsCancellationRequested) { }
    }

    Task DoorAsync(Read read)
    {
        var m = read.Message.Message;
        var known = Table().TryGetValue(m.Subject, out var session) && (session.Consumer == read.Message.From
            || session.PendingActs.Any(a => a.Seq == m.Re && a.Intent.Door is { } door && Act(door) == m.Kind
                && ActKey(a.Intent) == m.Key && a.Intent.Input == m.Body));
        if (!known) return AnswerAsync(read, Refusal(m,
            m.Kind == HandBack ? "only a session the runtime holds hands back" : "the request has no session"));
        try
        {
            if (m.Kind == Ask) Question.Read(m.Body);
            if (m.Kind == HelperStart) Helper.Read(m.Body);
        }
        catch (JsonException error) { return AnswerAsync(read, Refusal(m, error.Message)); }
        var result = m.Kind == HandBack ? "handed back" : read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        return AnswerAsync(read, new Message(Done, m.Subject) { Text = result });
    }

    async Task SuperviseAsync(string id, Life life)
    {
        Session? recovered = null;
        while (true)
        {
            Exception? failure = null;
            try { await LiveAsync(id, life).ConfigureAwait(false); }
            catch (Exception e) { failure = e; life.Current?.Abandon(); }
            life.Cancel();
            using var old = life;
            var s = Table()[id];
            var lost = !stop.IsCancellationRequested && (!s.Ended || s.Busy || s.HasChildren);
            Life? next = null;
            Asked[] left;
            lock (gate)
            {
                if (lost && !ReferenceEquals(s, recovered) && clock.GetUtcNow() >= recoveredUntil)
                {
                    recoveredUntil = writes.Deadline;
                    next = new Life(stop.Token, old);
                }
                left = old.Left(s, next);
                if (next is not null) living[id] = next;
            }
            var pending = old.Reading is { } reading ? await reading.ConfigureAwait(false) : null;
            using var returning = pending is { Read.Started: false } ? pending.Renewal : null;
            try
            {
                if ((pending?.Read ?? old.Work) is { Started: false } take && old.Agent is { } reader)
                    await writes.RetryAsync(() => reader.GiveBack(take.Receipt, clock.GetUtcNow()), stop.Token).ConfigureAwait(false);
                if (next is not null)
                {
                    life = next;
                    if (old.HeldWork is { Read.Started: true } held && s.TakenQuestion is not null) life.Offer(held);
                    if (pending is { Read: { Started: true, Request: true, Group: null } }) life.Direct.Restore(pending);
                    else if (pending is { Read.Started: true }) life.SeedRead(pending);
                    await RecoverAsync([id], left, previous: old).ConfigureAwait(false);
                    recovered = Table()[id];
                    continue;
                }
            }
            catch (Exception e)
            {
                failure = e;
                if (next is not null) { left = [.. left, .. next.Left(s)]; next.Dispose(); }
            }
            if (lost && !stop.IsCancellationRequested)
            {
                Interlocked.CompareExchange(ref restart, new RestartRequired(id, failure), null);
                await stop.CancelAsync().ConfigureAwait(false);
            }
            if (old.Agent is { } agent && !old.Direct.HasLeases && old.Work is not { Started: true } && pending is not { Read: { Started: true, Request: true } })
                await agent.DisposeAsync().ConfigureAwait(false);
            foreach (var ask in left)
                if (!s.Accepted(ask.Read.Message)) try { await Refuse(ask, shutdown: stop.IsCancellationRequested).ConfigureAwait(false); }
                    catch (Exception) { }
            living.TryRemove(id, out _);
            return;
        }
    }

    async Task LiveAsync(string id, Life life)
    {
        while (Table()[id] is not { Ended: true, HasChildren: false, Busy: false } || life.Agent is not null)
        {
            var item = await life.Next().ConfigureAwait(false);
            try
            {
                await StepAsync(id, life, item).ConfigureAwait(false);
                if (life.Agent is { } agent && life.CanPull(Table()[id]))
                    life.Pull(agent, ReadAsync);
            }
            catch (Exception e) when (!life.Token.IsCancellationRequested && !Table()[id].Ended)
            {
                if (item is Life.FromRun { What: SessionFact.RunWaiting }) continue;
                if (e is RecordWrites.Expired || item is Life.FromRun { What: Life.Proved } end && end.From == life.Current
                    || item is Input.Returned child && Table()[id].Open.ContainsKey(child.Act)) throw;
                await StepAsync(id, life, new Input.Failed(e.Message)).ConfigureAwait(false);
            }
        }
    }

    void EndChildren(Session s)
    {
        foreach (var act in s.Open.Values)
            if (act.Child is { } child) Post(child, new Input.ParentEnded());
    }

    async Task StepAsync(string id, Life life, object item)
    {
        var s = Table()[id];
        switch (item)
        {
            case Do first:
                await CarryAsync(id, life, first).ConfigureAwait(false);
                return;
            case Life.FromRun { What: RecordWrites.Expired expired }:
                throw expired;
            case Life.FromRun { From: var owner, What: RunMachine.Registration request }:
                await owner.Machine.RegisterAsync(request, s, owner.Opened.Run, fact => WriteAsync(new([fact], []), until: life.Token)).ConfigureAwait(false);
                return;
            case Life.FromRun { From: var warm, What: RunPlan.Seed cold }:
                _ = warm.Close(policy, clock, cold: cold);
                return;
            case Life.FromRun { What: SessionFact.RunWaiting waiting } notice:
                await WriteAsync(new([waiting], []), until: life.Token, retry: notice).ConfigureAwait(false);
                return;
        }
        var proof = item as Life.FromRun;
        if (proof is { From: var run, What: Life.Proved })
        {
            await run.Closing!.ConfigureAwait(false);
            if (run.Request is null && run.Cold is { } seed)
            {
                life.Detach();
                StartRun(life, seed, life.Provider.Driver!, run.Card);
                return;
            }
            item = new Input.Settled(run.Opened.Run, run.Request, run.End, policy.Retries);
        }
        if (item is Life.Lookup ready)
        {
            if (life.Agent is null && s.Listening) await PrepareAsync(id, life, Machine.Prepare(s)).ConfigureAwait(false);
            ready.TrySetResult(life.Agent is { } agent ? new(agent, life.Given!) : null);
            return;
        }
        var input = item switch
        {
            Receipt { Read.Request: true } offer when s.Limits.Wait is null && life.Work is null => life.Offer(offer),
            Receipt { Read.Request: true } offer => new Input.Offer(offer.Read.Message.Message.Body),
            Receipt { Read.Message.Message: { Kind: Park } m } => JsonSerializer.Deserialize<Input.Park>(m.Body),
            Receipt { Read.Message.Message.Kind: WorkReady } => new Input.Wake(),
            Receipt { Read.Message.Message: { Kind: Reset } m } when m.Subject == id && s.Limits.Wait is { } wait
                && m.Due?.ToUnixTimeMilliseconds() == wait.Next.ToUnixTimeMilliseconds() => ReadReset(m.Body),
            Receipt => null,
            Life.FromRun sent => RunReports.Read(s, sent, clock.GetUtcNow()),
            _ => item,
        };
        var (before, transition) = await LimitInputAsync(s, life, input).ConfigureAwait(false);
        var step = transition is null ? Machine.Nothing :
            Machine.On(before, life.InHand?.Verb, transition, life.Provider.Card?.MidTurn ?? false, life.Agent is not null,
                WindowBudget.For(before, life.Provider.Card, life.Given, policy), life.Current?.Closing is not null, life.Take, life.Current is not null);
        await ApplyAsync(before, life, step, input, item as Receipt, input is Input.Settled ? proof : null).ConfigureAwait(false);
    }

    async Task CarryAsync(string id, Life life, Do action)
    {
        switch (action)
        {
            case Do.Prepare p:
                await PrepareAsync(id, life, p).ConfigureAwait(false);
                break;
            case Do.Admit:
                life.Token.ThrowIfCancellationRequested();
                await StepAsync(id, life, RunPlan.Unavailable(life.Given!, life.Provider.Card) is { } unavailable
                    ? new Input.Failed(unavailable) : admission.Admit(id, life.Prepared)).ConfigureAwait(false);
                break;
            case Do.Open opening:
                await OpenRunAsync(id, life, opening).ConfigureAwait(false);
                break;
            case Do.Reserve reserve:
                await StepAsync(id, life, reserve.Offer with { Reserved = admission.Reserve(id, wait: false) }).ConfigureAwait(false);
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
                life.Current!.Bound(new Life.Due(i.Running), policy.Ending, clock);
                life.Current.Call((run, ct) => run.Interrupt(i.Running, ct));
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
                _ = life.Current!.Close(policy, clock, close);
                break;
            case Do.Backoff b:
                life.After(new Input.Retry(b.Attempt, b.Run), Task.Delay(policy.Backoff, clock, life.Token));
                break;
            case Do.Leave or Do.Release:
                admission.Leave(id);
                if (action is Do.Leave || life.Agent is not { } releasing) break;
                if (life.Direct.HasLeases && Table()[id].Listening) break;
                if (life.Reading is { } reading && (action is Do.Release { Drain: true } || reading.IsCompletedSuccessfully)
                    && !life.Token.IsCancellationRequested
                    && await reading.WaitAsync(policy.Ending, clock).ConfigureAwait(false) is { } last)
                    await StepAsync(id, life, last).ConfigureAwait(false);
                life.Release();
                await releasing.DisposeAsync().ConfigureAwait(false);
                if (Table()[id].Parent is null) await Configured(ConfigurationService.Release, id, life.Prepared).ConfigureAwait(false);
                else await writes.RetryAsync(() => ConfigurationService.EndConsumerAsync(handle, releasing.Consumer, id, "released"), life.Token).ConfigureAwait(false);
                break;
        }
    }

    async Task<Receipt?> ReadAsync(Handle agent, CancellationToken token) =>
        await agent.ReadAsync(token).ConfigureAwait(false) is { } read ? new(read, Renewing(agent, read)) : null;

    (IDriver?, Card?) Provider(Cast cast) => cast.Provider is { } name ? drivers.GetValueOrDefault(name) : default;

    /// <summary>The same immutable card for preview, run planning and limit moves.</summary>
    public Card? Describe(Cast cast) => Provider(cast).Item2;

    async Task OpenRunAsync(string id, Life life, Do.Open opening)
    {
        var session = Table()[id];
        var given = life.Given!;
        if (opening.Summary is not null)
        {
            if (life.Summary is { } cached) given = cached;
            else
            {
                var (summary, stopped) = await life.PrepareAsync(opening, ct => given.ForSummaryAsync(policy.CompactionCast, ExplainCast(session, ct))).ConfigureAwait(false);
                if (stopped) return;
                given = summary with { Doors = summary.Doors.Clear() };
                if (given.Refusal is null) life.Summary = given;
            }
        }
        var (driver, card) = opening.Summary is null ? life.Provider : Provider(given.Cast);
        var plan = RunPlan.Unavailable(given, card) is { } error ? new RunPlan.Failure(error)
            : RunPlan.Decide(session, card!, given, policy.Reserve, opening);
        if (plan is RunPlan.Seed { Opened: { Summary: not null, Cast: var cast } }
            && Accounts.GetValueOrDefault((cast.Provider!, cast.Account))?.Limit is { Last.Summary: true } reset && reset.Next > clock.GetUtcNow())
            plan = new RunPlan.Failure("the summary account is limited");
        if (plan is RunPlan.Failure failure)
        {
            await StepAsync(id, life, opening.Summary is { } pressure
                ? new Input.NoSummary(pressure, given.Cast, failure.Why) : new Input.Failed(failure.Why)).ConfigureAwait(false);
            return;
        }
        StartRun(life, (RunPlan.Seed)plan, driver!, card!);
    }

    void StartRun(Life life, RunPlan.Seed seed, IDriver driver, Card card)
    {
        life.Open(seed, driver, card,
            send => new RunMachine(life.Agent!, exits, life.Token, writes, send, name => EndLaunchAsync(name, life.Token)));
        if (seed.Opened.Summary is not null)
            life.Current!.Bound(new Life.SummaryDue(), policy.SummaryTimeout, clock);
    }

    async Task EndLaunchAsync(string name, CancellationToken until, DateTimeOffset? recovery = null)
    {
        var hal = new HalClient(handle);
        var deadline = recovery ?? writes.Deadline;
        async Task<CallResult> End()
        {
            until.ThrowIfCancellationRequested();
            using var bound = new CancellationTokenSource(policy.Ending, clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(until, bound.Token);
            var token = linked.Token;
            try { return await hal.EndGroupAsync(name, deadline, token).WaitAsync(token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (bound.IsCancellationRequested) { return new(Fault.TimedOut); }
        }
        var result = await writes.RetryAsync(End, until, deadline,
            repeat: r => !r.Done && r.Fault is not (Fault.Refused or Fault.Denied or Fault.BadName)).ConfigureAwait(false);
        if (!result.Done) throw new FactRefused(result.Reason);
    }

    ITimer? Renewing(Handle reader, Read read)
    {
        if (!read.Request) return null;
        var lease = reader == handle ? leases.Runtime : read.Group is null ? leases.Direct : leases.Queue;
        var timer = clock.CreateTimer(_ => _ = Renew(reader, read), null, read.RenewAfter(clock.GetUtcNow()), lease / 2);
        read.Ended.Register(timer.Dispose);
        return timer;
    }

    async Task Renew(Handle reader, Read read)
    {
        try { await writes.RetryAsync(() => reader.Renew(read.Receipt), read.Ended).ConfigureAwait(false); }
        catch (OperationCanceledException) when (read.Ended.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }
    }

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;

    internal static Message Refusal(Message request, string why) => new(Refused, request.Subject) { Text = $"{request.Kind} is refused: {why}" };
}
