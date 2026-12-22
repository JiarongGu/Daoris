using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime;

public sealed record TakeLeases(TimeSpan Runtime, TimeSpan Queue, TimeSpan Direct);

/// <summary>The runtime's numbers (note 41), given when it opens: how long to wait for
/// any interrupted turn and for close, whole results, retries, the window reserve, compaction and parking.</summary>
public sealed record Policy(TimeSpan Ending, int Whole = Policy.WholeResult, int Retries = 2)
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
    Func<string, string> canonicalFolder = null!;
    Func<string, string, string> reportedFile = null!;
    ILease results = null!; // Acquired after claiming receipts, before OpenAsync returns.
    public delegate Task<string> ResultBlob(byte[] bytes, DateTimeOffset by, CancellationToken until);
    ResultBlob resultBlob = null!;
    readonly Func<long, CancellationToken, ValueTask<Handle>> attach;
    readonly Dictionary<string, (IDriver Driver, Card Card)> drivers = [];
    readonly Policy policy;
    readonly TakeLeases leases;
    readonly TimeProvider clock;
    readonly Lock gate = new();
    readonly ConcurrentDictionary<string, Life> living = new();
    readonly RunExits exits = new();
    readonly Admission.ProgramRunner programs;
    // How the system tells two variables apart, which a role's launch variables are looked up by.
    StringComparer variables = StringComparer.Ordinal;
    ProviderAccounts? logins;
    readonly CancellationTokenSource stop = new();
    DateTimeOffset recoveredUntil;
    RestartRequired? restart;
    SessionTable table = null!;

    public IReadOnlyDictionary<AccountScope, AccountUsage> Accounts
    {
        get { lock (gate) return table.Accounts; }
    }

    RuntimeService(RecordWrites writes, string home, Func<long, CancellationToken, ValueTask<Handle>> attach, Policy policy, TakeLeases leases)
    {
        this.writes = writes;
        programs = new(writes, stop, acknowledgeExitFirst: false);
        handle = writes.Handle;
        this.home = home;
        this.attach = attach;
        this.policy = policy;
        this.leases = leases;
        clock = writes.Clock;
    }

    /// <summary>Claim the runtime group's committed requests before any service reads history or opens files.
    /// The caller holds the claim while starting the other services, then opens the runtime through it. The wiring gives the system's rule for
    /// variable names (names as written where it gives none).</summary>
    public static async Task<Claim> ClaimAsync(Handle handle, string home, Func<long, CancellationToken, ValueTask<Handle>> attach, IEnumerable<IDriver> drivers, Policy policy,
        TakeLeases leases, TimeProvider clock, CancellationToken quit = default, StringComparer? variables = null)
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
        var service = new RuntimeService(writes, home.TrimEnd('/'), attach, policy, leases) { variables = variables ?? StringComparer.Ordinal };
        var (boot, held) = handle.AtOpen(new(Requests));
        var claim = new Claim(service, boot, quit);
        try
        {
            await writes.RetryAsync(() => claim.ResumeAsync(held), claim.Starting).ConfigureAwait(false);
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
        readonly List<Receipt> verbs = [];

        internal Claim(RuntimeService service, long boot, CancellationToken quit)
        {
            this.service = service;
            this.boot = boot;
            expiry = new(service.writes.Lease, service.clock);
            starting = CancellationTokenSource.CreateLinkedTokenSource(quit, expiry.Token);
            Starting = starting.Token;
        }

        public CancellationToken Starting { get; }
        public LaunchCheck? CheckLaunch(Given given) => service.CheckLaunch(given);

        public ProviderAccounts ConnectAccounts(Action<IReadOnlyList<ProviderReading>> publish, CancellationToken closing) =>
            service.logins = new(service.drivers, service.programs, service.clock, service.home, publish, closing);

        internal async Task ResumeAsync(IEnumerable<HeldRequest> held)
        {
            var remaining = held.ToList();
            while (true)
            {
                Starting.ThrowIfCancellationRequested();
                using var unit = service.handle.BeginUnit();
                unit.DeclareAndJoin(Requests, Served, int.MaxValue, service.leases.Runtime, startAtCommit: true);
                var calls = remaining.Select(r => (Hold: r, Call: unit.Call(ResumeTake(Requests, new(r.Seq, Requests)), cancel: Starting))).ToArray();
                var commit = unit.CommitAsync();
                await Task.WhenAll([commit, .. calls.Select(c => c.Call.Answer)]).WaitAsync(Starting).ConfigureAwait(false);
                var refused = Array.FindIndex(commit.Result, s => s.Verdict is not (Verdict.Admitted or Verdict.Undone));
                if (refused >= 0)
                {
                    // Expiry removes the previous taker's gate attributes. Only that resume can excuse a refusal.
                    if (!calls.Any(c => c.Call.Index == refused && c.Hold.Until <= unit.JudgedAt))
                        throw new InvalidOperationException($"runtime claim refused: {commit.Result[refused].Reason}");
                    remaining.RemoveAll(r => r.Until <= unit.JudgedAt);
                    continue;
                }
                foreach (var (_, call) in calls)
                {
                    if (call.Answer.Result.Resumed is not { } read) continue;
                    var timer = service.Renewing(service.handle, read);
                    if (timer is not null) Starting.Register(timer.Dispose);
                    verbs.Add(new(read, timer));
                }
                return;
            }
        }

        /// <summary>The wiring supplies Hal's printed path form for starts and folder comparison for both replay and live requests.
        /// After the other services have started, acquire the results lease and replay.
        /// Both the blob service and the runtime can replay a history spanning many renewals.
        /// Recovery writes have their own deadline.</summary>
        public async Task<RuntimeService> OpenAsync(Func<string, string> canonicalFolder, StringComparer folders, Func<string, string, string> reportedFile,
            Func<CancellationToken, Task<ResultBlob>> openBlobs)
        {
            Starting.ThrowIfCancellationRequested();
            service.canonicalFolder = canonicalFolder;
            service.reportedFile = reportedFile;
            service.table = new(folders);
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
                service.resultBlob = await openBlobs(Starting).ConfigureAwait(false);
                await service.ReplayAsync(boot, verbs, Starting).ConfigureAwait(false);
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
        try
        {
            // Detachment can end the loop before the host stops. Retire its callback before cleanup disposes stop.
            using var registration = stopping.Register(stop.Cancel);
            stopping = stop.Token;
            lock (gate)
                foreach (var (id, life) in living) Begin(id, life);
            while (await handle.ReadAsync(stopping).ConfigureAwait(false) is { } read)
            {
                var m = read.Message.Message;
                try
                {
                    if (!read.Request && m.Kind == HalProtocol.ProcEnded && m.Attrs[HalProtocol.AttrNames.For] is Value.Number consumer
                        && m.Attrs[HalProtocol.AttrNames.Tree] is Value.Text tree && m.Attrs[HalProtocol.AttrNames.Code] is Value.Number code)
                    {
                        if ((long)consumer.V == handle.Consumer) programs.Ended(m);
                        else exits.Ended((long)consumer.V, tree.V, (int)code.V);
                    }
                    await (!read.Request ? AnswerAsync(read)
                        : stopping.IsCancellationRequested ? ReturnAsync(read)
                        : m.Kind switch
                        {
                            Start when m.Attrs["onLimit"] is null => StartAsync(read, null),
                            Start or ChangeLimit when ReadSteps(m) is { } steps =>
                                m.Kind == Start ? StartAsync(read, steps) : AskAsync(read, new Verb.ChangeLimit(steps)),
                            Start or ChangeLimit => AnswerAsync(read, Refusal(m, "onLimit needs a nonempty list of limit steps")),
                            Context => AnswerAsync(read, ContextOf(m)),
                            Say => AskAsync(read, new Verb.Say(m.Body, Services.From(read.Sender!), m.Key)
                                { Seat = Services.Seat(read), NextTurn = m.Attrs["delivery"] is Value.Text { V: "next" } }),
                            Stop => AskAsync(read, new Verb.Stop()),
                            Interrupt => AskAsync(read, new Verb.Interrupt()),
                            Move => AskAsync(read, new Verb.Move()),
                            Resume => AskAsync(read, new Verb.Resume()),
                            _ when m.Kind == HandBack || m.Kind == Ask || m.Kind == HelperStart || m.Kind == HandOver => DoorAsync(read),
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

    void Begin(string id, Life life) => life.Ended = Task.Run(() => SuperviseAsync(id, life));

    Message ContextOf(Message request) => Table().TryGetValue(request.Subject, out var session)
        ? new Message(ContextShown, session.Id) { Body = SessionContext.Of(session, policy.Reserve, Describe) }
        : Refusal(request, "it names no session of the runtime's");

    internal Life? LifeOf(string id) => living.GetValueOrDefault(id);

    bool Post(string id, object item)
    {
        lock (gate) return LifeOf(id)?.Post(item) == true;
    }

    internal Task<Life.Attempt?> AttemptAsync(string id)
    {
        var ready = new Life.Lookup<Life.Attempt?>(async (life, session) =>
        {
            if (life.Agent is null && session.Listening)
                await PrepareAsync(id, life, Machine.Prepare(session)).ConfigureAwait(false);
            return life.Agent is { } agent ? new(agent, life.Given!) : null;
        });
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
            if (m.Kind == Ask) RunDoor.Ask.ReadInput(JsonElement.Parse(m.Body));
            if (m.Kind == HelperStart) RunDoor.HelperStart.ReadInput(JsonElement.Parse(m.Body));
            if (m.Kind == HandOver) RunDoor.HandOver.ReadInput(JsonElement.Parse(m.Body));
        }
        catch (JsonException error) { return AnswerAsync(read, Refusal(m, error.Message)); }
        // A hand-over is taken only while a cast is left to take the work; refused once otherwise, saying to finish.
        if (m.Kind == HandOver && (!living.TryGetValue(m.Subject, out var life) || life.Given is not { } given
            || !HandOffs.CanOffer(session!, given, session!.Runs.LastOrDefault()?.Cast ?? given.Cast, Describe)))
            return AnswerAsync(read, Refusal(m, HandOffs.None(session!.Role)));
        var result = m.Kind == HandBack ? "handed back" : m.Kind == HandOver ? HandOffs.Taken : read.Message.Seq.ToString(CultureInfo.InvariantCulture);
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
            await life.EndCommandAsync().ConfigureAwait(false);
            using var old = life;
            var s = Table()[id];
            var lost = !stop.IsCancellationRequested && !s.SettledFully;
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
        while (!Table()[id].SettledFully || life.Agent is not null)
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
            // A lost receipt or failed step can leave a choice without an opening or move.
            finally { lock (gate) table = table.Release(id); }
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
            item = new Input.Settled(run.Opened.Run, run.Request, run.End, policy.Retries, run.Machine.Usage);
        }
        if (item is Life.Lookup ready)
        {
            await ready.ResolveAsync(life, s).ConfigureAwait(false);
            return;
        }
        var input = item switch
        {
            Receipt { Read.Request: true } offer when s.Limits.Wait is null && life.Work is null => life.Offer(offer),
            Receipt { Read.Request: true } offer => new Input.Offer(offer.Read.Message.Message.Body),
            Receipt { Read.Message.Message: { Kind: Park } m } => JsonSerializer.Deserialize<Input.Park>(m.Body),
            Receipt { Read.Message.Message.Kind: WorkReady } => new Input.Wake(),
            Receipt { Read.Message.Message: { Kind: Reset } m } => ReadReset(s, m),
            SessionTable.Wake wake => wake.Read(s),
            Receipt => null,
            Life.FromRun sent => RunReports.Read(s, sent, clock.GetUtcNow(), reportedFile),
            _ => item,
        };
        var (before, transition) = await LimitInputAsync(s, life, input).ConfigureAwait(false);
        var step = transition is null ? Machine.Nothing :
            Machine.On(before, life.InHand?.Verb, transition, life.Provider.Card?.MidTurn ?? false, life.Agent is not null,
                WindowBudget.For(before, life.Provider.Card, life.Given, policy), life.Current?.Closing is not null, life.Take, life.Current is not null);
        if (input is Verb.Resume && before.Parent is null && step.Then is [Do.Prepare])
            await WithFolderAsync(before.Folder, id, denied =>
                ApplyAsync(before, life, denied is null ? step : new([], [denied]), input, null, null)).ConfigureAwait(false);
        else await ApplyAsync(before, life, step, input, item as Receipt, input is Input.Settled ? proof : null).ConfigureAwait(false);
    }

    async Task<Receipt?> ReadAsync(Handle agent, CancellationToken token) =>
        await agent.ReadAsync(token).ConfigureAwait(false) is { } read ? new(read, Renewing(agent, read)) : null;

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

    static Message Refusal(Message request, Do.Refuse denied) => denied.Holder is { } holder
        ? new(Refused, request.Subject) { Text = denied.Why, Attrs = Attrs.None.With(denied.Settling ? "settling" : "holder", holder) }
        : denied.Move is { } move ? Refusal(request, denied.Why) with { Attrs = Attrs.None.With("move", move) }
        : Refusal(request, denied.Why);
}
