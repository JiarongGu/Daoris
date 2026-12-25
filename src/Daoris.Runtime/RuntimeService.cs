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
    public int Reserve { get; init; } = WindowRules.Default.Reserve;
    public int Threshold { get; init; } = WindowRules.Default.Threshold;
    public int Retain { get; init; } = WindowRules.Default.Retain;
    public int Head { get; init; } = WindowRules.Default.Head;
    /// <summary>How its windows are kept, by what the role says ahead of what holds for all.</summary>
    internal WindowRules Rules(CompactionSettings? role) => new(Reserve, role?.Threshold ?? Threshold, role?.Retain ?? Retain, Head);
    public Cast? CompactionCast { get; init; }
    public TimeSpan SummaryTimeout { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan Backoff { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>How long a run first sits out a passing outage no other cast can take over, and how often. Each pause is twice the one before. The
    /// provider's program has made its own quick retries by then.</summary>
    public TimeSpan Outage { get; init; } = TimeSpan.FromMinutes(1);
    public int Outages { get; init; } = 4;
    public TimeSpan Park { get; init; } = TimeSpan.FromMinutes(5);
    /// <summary>How long a question waits for someone to take it where the asker does not say.</summary>
    public TimeSpan Answering { get; init; } = TimeSpan.FromMinutes(10);
    /// <summary>When a question comes back to a session that still has another in hand.</summary>
    public TimeSpan Reoffer { get; init; } = TimeSpan.FromSeconds(15);
    /// <summary>How long a session may owe a sign of life before its silence goes on record (note 77), and how long while its programs
    /// use the processor, as a build does. Look is the time between the two readings that tell.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromMinutes(10);
    public TimeSpan SilenceAtWork { get; init; } = TimeSpan.FromHours(1);
    public TimeSpan Look { get; init; } = TimeSpan.FromMinutes(1);
}

/// <summary>The bus service for sessions (note 41). Each session has its own life and inbox.</summary>
public sealed partial class RuntimeService
{
    readonly Handle handle;
    readonly RecordWrites writes;
    readonly string home;
    Func<string, string> canonicalFolder = null!;
    FolderVariables? forFolder;
    Func<HalClient, string, DateTimeOffset, CancellationToken, Task<string?>>? otherCopies;
    /// <summary>The folder under Daoris's home for conversations that name none, each in one of its own by its id. Nothing here clears them: what an
    /// agent made there is the person's.</summary>
    public const string Conversations = "conversations";
    Func<string, string, string> reportedFile = null!;
    ILease results = null!, conversations = null!; // Acquired after claiming receipts, before OpenAsync returns.
    readonly Func<long, CancellationToken, ValueTask<Handle>> attach;
    readonly Dictionary<string, (IDriver Driver, Card Card)> drivers = [];
    readonly Policy policy;
    readonly TakeLeases leases;
    readonly TimeProvider clock;
    readonly Lock gate = new();
    readonly ConcurrentDictionary<string, Life> living = new();
    readonly RunExits exits = new();
    readonly Admission.ProgramRunner programs;
    readonly SiteEnvironments sites;
    // How the system tells two variables apart, which a role's launch variables are looked up by.
    readonly StringComparer variables;
    ProviderAccounts? logins;
    readonly CancellationTokenSource stop = new();
    DateTimeOffset recoveredUntil;
    RestartRequired? restart;
    SessionTable table = null!;

    public IReadOnlyDictionary<AccountScope, AccountUsage> Accounts
    {
        get { lock (gate) return table.Accounts; }
    }

    RuntimeService(RecordWrites writes, string home, Func<long, CancellationToken, ValueTask<Handle>> attach, Policy policy, TakeLeases leases,
        StringComparer variables)
    {
        this.writes = writes;
        this.variables = variables;
        programs = new(writes, stop, acknowledgeExitFirst: false);
        sites = new(writes, stop.Token);
        handle = writes.Handle;
        this.home = home;
        this.attach = attach;
        this.policy = policy;
        this.leases = leases;
        clock = writes.Clock;
        sources = new(clock);
    }

    /// <summary>Claim the runtime group's committed requests before any service reads history or opens files.
    /// The caller holds the claim while starting the other services, then opens the runtime through it. The wiring gives the system's rule for
    /// variable names.</summary>
    public static async Task<Claim> ClaimAsync(Handle handle, string home, Func<long, CancellationToken, ValueTask<Handle>> attach, IEnumerable<IDriver> drivers, Policy policy,
        TakeLeases leases, TimeProvider clock, StringComparer variables, CancellationToken quit = default)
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
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(policy.Outage, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(policy.Outages);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(policy.Park, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(policy.Look, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(policy.Silence, policy.Look);
        ArgumentOutOfRangeException.ThrowIfLessThan(policy.SilenceAtWork, policy.Silence);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leases.Runtime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leases.Queue, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leases.Direct, TimeSpan.Zero);
        var writes = new RecordWrites(handle, clock, leases.Runtime, policy.Backoff);
        var service = new RuntimeService(writes, home.TrimEnd('/'), attach, policy, leases, variables);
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
        public LaunchCheck CheckLaunch(Given given) => service.CheckLaunch(given);

        public ProviderAccounts ConnectAccounts(Action<IReadOnlyList<ProviderReading>> publish, CancellationToken closing) =>
            service.logins = new(service.drivers, new AccountPrograms(service.programs, service.sites, service.home, service.variables), service.clock, publish, closing);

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
        /// After the other services have started, acquire the leases on the runtime's own folders and replay.
        /// The runtime can replay a history spanning many renewals. Recovery writes have their own deadline.
        /// <paramref name="forFolder"/> has the last word on the variables of what a session starts.</summary>
        public async Task<RuntimeService> OpenAsync(Func<string, string> canonicalFolder, StringComparer folders, Func<string, string, string> reportedFile,
            FolderVariables? forFolder = null,
            Func<HalClient, string, DateTimeOffset, CancellationToken, Task<string?>>? otherCopies = null)
        {
            Starting.ThrowIfCancellationRequested();
            service.canonicalFolder = canonicalFolder;
            service.reportedFile = reportedFile;
            service.forFolder = forFolder;
            service.otherCopies = otherCopies;
            service.table = new(folders);
            var writes = service.writes;
            var hal = new HalClient(service.handle);
            var deadline = writes.Deadline;
            expiry.CancelAfter(writes.Lease);
            async Task<ILease> Own(string name)
            {
                var folder = $"{service.home}/{name}";
                var opened = await writes.RetryAsync(() => hal.OpenLeaseAsync(folder, deadline, write: true, cancel: Starting),
                    Starting, deadline).ConfigureAwait(false);
                if (opened.Value is { } lease) return lease;
                Starting.ThrowIfCancellationRequested();
                throw new InvalidOperationException($"the runtime's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
            }
            service.results = await Own(Results).ConfigureAwait(false);
            try
            {
                service.conversations = await Own(Conversations).ConfigureAwait(false);
                expiry.CancelAfter(Timeout.InfiniteTimeSpan);
                Starting.ThrowIfCancellationRequested();
                await service.ReplayAsync(boot, verbs, Starting).ConfigureAwait(false);
                return service;
            }
            catch
            {
                service.results.Dispose();
                service.conversations?.Dispose();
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
        var watching = Task.CompletedTask;
        try
        {
            // Detachment can end the loop before the host stops. Retire its callback before cleanup disposes stop.
            using var registration = stopping.Register(stop.Cancel);
            stopping = stop.Token;
            lock (gate)
                foreach (var (id, life) in living) Begin(id, life);
            watching = WatchAsync(stopping);
            while (await handle.ReadAsync(stopping).ConfigureAwait(false) is { } read)
            {
                if (read.Group == CardsWatch)
                {
                    lock (gate) cards.Fold(read.Message);
                    continue;
                }
                if (read.Group == GuidanceWatch)
                {
                    lock (gate) guidance.Fold(read.Message.Message);
                    continue;
                }
                var m = read.Message.Message;
                try
                {
                    if (!read.Request && m.Kind == HalProtocol.ProcEnded && m.Attrs[HalProtocol.AttrNames.For] is Value.Number consumer
                        && m.Attrs[HalProtocol.AttrNames.Tree] is Value.Text tree && m.Attrs[HalProtocol.AttrNames.Code] is Value.Number code)
                    {
                        if ((long)consumer.V == handle.Consumer) programs.Ended(m);
                        else exits.Ended((long)consumer.V, tree.V, (int)code.V);
                    }
                    try
                    {
                        await (!read.Request ? AnswerAsync(read)
                            : stopping.IsCancellationRequested ? ReturnAsync(read)
                            : InOrderAsync(read)).ConfigureAwait(false);
                    }
                    // Whoever sent it wrote it badly, and an extension's service may send these too. It costs that request, and no session.
                    catch (JsonException error) when (read.Request) { await AnswerAsync(read, Refusal(m, error.Message)).ConfigureAwait(false); }
                }
                catch (OperationCanceledException) when (stopping.IsCancellationRequested)
                {
                    if (read.Request) await ReturnAsync(read).ConfigureAwait(false);
                }
            }
            // The next start takes over whatever a group that could not be left in time still holds.
            if (stopping.IsCancellationRequested)
                try { await LeaveAsync(Requests).ConfigureAwait(false); }
                catch (RecordWrites.Expired) { }
            if (restart is not null) throw restart;
        }
        catch (ObjectDisposedException) { }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            Task[] tasks;
            lock (gate) tasks = [.. living.Values.Select(l => l.Ended), .. aside];
            try { await Task.WhenAll(tasks).ConfigureAwait(false); }
            finally
            {
                await watching.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                stop.Dispose();
                results.Dispose();
                conversations.Dispose();
            }
        }
    }

    // What still goes on beside the loop, by the session it opens, the folder it names and the chat it joins. Only the loop reads and writes this.
    readonly Dictionary<string, Task> opening = new(StringComparer.Ordinal);

    /// <summary>A start waits for its folder, and a share that sleeps or a site that has to come up can take minutes to answer. It goes on beside the loop, so
    /// whatever is asked of any other session is served at once. What is asked of the session it opens comes after it, and so do another start in the same
    /// folder and words in a chat that somebody is still joining, each in the order it was sent.</summary>
    Task InOrderAsync(Read read)
    {
        var m = read.Message.Message;
        // Stop and interrupt address the live speaker. A later message waiting for somebody else's
        // folder must not keep control of that speaker. An opening of the speaker itself still goes first.
        if (m.Kind is Stop or Interrupt && Table().ContainsKey(m.Subject)) return ServeAsync(read, stop.Token);
        var starts = m.Kind == Start;
        List<string> keys = [starts ? read.Message.Seq.ToString(CultureInfo.InvariantCulture) : m.Subject];
        if (starts && Text(m, "folder") is { } folder) keys.Add($"folder/{folder}");
        // The first commit also sends the invitations. They can arrive before the session is in the table that names their shared folder.
        if (starts && Text(m, OthersAttr) is not null) keys.Add($"chat/{keys[0]}");
        else if (starts ? Passed(read) && Text(m, CircleAttr) is not null : m.Kind == Say) keys.Add($"chat/{(starts ? Text(m, CircleAttr) : m.Subject)}");
        foreach (var done in opening.Where(o => o.Value.IsCompleted).Select(o => o.Key).ToArray()) opening.Remove(done);
        Task[] before = [.. keys.Select(k => opening.GetValueOrDefault(k)).OfType<Task>()];
        if (!starts && before.Length == 0) return ServeAsync(read, stop.Token);
        var prior = Task.WhenAll(before);
        var task = Aside(read, async ct =>
        {
            await prior.WaitAsync(ct).ConfigureAwait(false);
            await ServeAsync(read, ct).ConfigureAwait(false);
        });
        // Withdrawing a waiter ends its own take but cannot let a later message pass a start still in progress.
        var through = prior.IsCompletedSuccessfully ? task : Task.WhenAll(prior, task);
        foreach (var key in keys) opening[key] = through;
        return Task.CompletedTask;
    }

    Task ServeAsync(Read read, CancellationToken until)
    {
        var m = read.Message.Message;
        return m.Kind switch
        {
            Start when m.Attrs["onLimit"] is null => StartAsync(read, null, until),
            Start or ChangeLimit when ReadSteps(m) is { } steps =>
                m.Kind == Start ? StartAsync(read, steps, until) : AskAsync(read, new Verb.ChangeLimit(steps)),
            Start or ChangeLimit => AnswerAsync(read, Refusal(m, "onLimit needs a nonempty list of limit steps")),
            Context => AnswerAsync(read, ContextOf(m)),
            Keep => KeepAsync(read),
            Say when m.Attrs[ToAttr] is not null || m.Attrs[BringAttr] is not null => ConveneAsync(read),
            Say => AskAsync(read, Said(read)),
            Revise or Unsay or Advance => ChangeQueueAsync(read),
            Stop => AskAsync(read, new Verb.Stop()),
            Interrupt => AskAsync(read, new Verb.Interrupt()),
            Move when ConfigurationService.RequestedCast(m) is var to => to is { Provider: null }
                ? AnswerAsync(read, Refusal(m, "a cast to go on with names its provider")) : AskAsync(read, new Verb.Move(to)),
            RuntimeProtocol.Compact => AskAsync(read, new Verb.Compact()),
            Resume => AskAsync(read, new Verb.Resume()),
            _ when m.Kind == HandBack || m.Kind == Ask || m.Kind == HelperStart || m.Kind == HandOver || m.Kind == ReadSource => DoorAsync(read),
            _ => AnswerAsync(read, Refusal(m, "the runtime does not serve it yet")),
        };
    }

    void Begin(string id, Life life) => life.Ended = Task.Run(() => SuperviseAsync(id, life));

    // A service says whose words it passes on. From anyone else the name would only be the sender's claim.
    Verb.Say Said(Read read)
    {
        var (m, from) = (read.Message.Message, Services.From(read.Sender!));
        // Words that bring what others said have a turn of their own, so an answer still being written stays its author's alone.
        if (Passed(read))
        {
            var told = Carried<Heard>(m, HeardAttr);
            return new(m.Body, Person, Text(m, OperationAttr))
            {
                Lessons = Changed(m.Subject), Seat = Text(m, ThroughAttr) is { Length: > 0 } seat ? seat : null, NextTurn = told is { Lines.IsEmpty: false },
                Files = FilesOf(m), Round = RoundOf(m), Heard = told,
            };
        }
        if (from == Person && Missed(m.Subject) is { } missed)
            return new(m.Body, from, m.Key) { Lessons = Changed(m.Subject), Seat = Services.Seat(read), NextTurn = true, Files = FilesOf(m), Heard = missed };
        return new(m.Body, from, m.Key)
        {
            Lessons = from == Person ? Changed(m.Subject) : null,
            Seat = Services.Seat(read), NextTurn = Text(m, "delivery") == "next", Files = FilesOf(m),
            Notice = from.StartsWith(ServicePrefix, StringComparison.Ordinal) && Text(m, "delivery") == "notice",
            Author = from.StartsWith(ServicePrefix, StringComparison.Ordinal) ? Text(m, "author") : null,
        };
    }

    // A conversation the person opened directly can go on for months, and what holds at its place can be decided elsewhere meanwhile. The person's
    // next words there bring it, once. A task's writer keeps what it was assigned with, since its reader is given what holds then.
    IReadOnlyList<Lesson>? Changed(string id)
    {
        lock (gate)
        {
            if (!table.Sessions.TryGetValue(id, out var s) || s.Leased || s.Parent is not null) return null;
            var now = guidance.At(s.Place.Workspace, s.Place.Repository, s.Role, s.Companion);
            return now.Select(l => l.Id).SequenceEqual(s.Told.Select(l => l.Id)) ? null : now;
        }
    }

    Message ContextOf(Message request) => Table().TryGetValue(request.Subject, out var session)
        ? new Message(ContextShown, session.Id) { Body = SessionContext.Of(session, LifeOf(session.Id)?.Given, policy, Describe, ModelsAt(session)).Write() }
        : Refusal(request, "it names no session of the runtime's");

    WindowBudget? BudgetFor(Session session, Life life, bool asked = false) =>
        // A resting session may hold no attempt. Its last cast is enough to tell whether anything in its context could be shorter.
        life.Given is { } given ? Compaction.Budget(session, life.Provider.Card, given.Cast, policy.Rules(given.Compaction), asked || session.MakesRoom, given,
                ModelsAt(session)(given.Cast, given.AccountId))
            : asked && session.LastWork is { } last ? Compaction.Budget(session, Describe(last.Cast), last.Cast, policy.Rules(null), asked,
                account: ModelsAt(session)(last.Cast, last.AccountId)) : null;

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

    // Only the person changes what the person said. The number names the message in its own session, so another one can never be meant.
    Task ChangeQueueAsync(Read read)
    {
        var m = read.Message.Message;
        if (Services.From(read.Sender!) != Person) return AnswerAsync(read, Refusal(m, "only the person changes what they sent"));
        if (m.Attrs[EntryAttr] is not Value.Number { V: > 0 and <= int.MaxValue } number) return AnswerAsync(read, Refusal(m, "it names no message"));
        var entry = (int)number.V;
        return AskAsync(read, m.Kind switch
        {
            Revise => new Verb.Revise(entry, m.Body),
            Unsay => new Verb.Unsay(entry),
            _ => new Verb.Advance(entry),
        });
    }

    /// <summary>A verb no life will carry out, refused as the machine says its session's state gives.</summary>
    async Task Refuse(Asked asked, bool shutdown = false)
    {
        using var renewal = asked.Renewal;
        // The person was told that these words are on their way. The next start delivers them.
        if (shutdown && Passed(asked.Read)) { await ReturnAsync(asked.Read).ConfigureAwait(false); return; }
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
        if (m.Kind == Ask) RunDoor.Ask.ReadInput(JsonElement.Parse(m.Body));
        if (m.Kind == HelperStart) RunDoor.HelperStart.ReadInput(JsonElement.Parse(m.Body));
        if (m.Kind == HandOver) RunDoor.HandOver.ReadInput(JsonElement.Parse(m.Body));
        if (m.Kind == ReadSource)
        {
            RunDoor.ReadSource.ReadInput(JsonElement.Parse(m.Body));
            Copying(read, "read", (_, ct) => SourceAsync(read.Message, session!, ct));
            return Task.CompletedTask;
        }
        // A hand-over is taken only while a cast is left to take the work; refused once otherwise, saying to finish.
        if (m.Kind == HandOver && (!living.TryGetValue(m.Subject, out var life) || life.Given is not { } given
            || !HandOffs.CanOffer(session!, given, session!.Runs.LastOrDefault()?.Cast ?? given.Cast, Describe)))
            return AnswerAsync(read, Refusal(m, HandOffs.None(session!.Role)));
        if (m.Kind == HandBack && m.Attrs["files"] is Value.Texts { V.Length: > 0 } files)
        {
            Copying(read, "handed back", async (held, ct) =>
                KeptReply(m, await CopyAsync(read.Message, session!, [.. files.V], folders: true, held, ct).ConfigureAwait(false)));
            return Task.CompletedTask;
        }
        var result = m.Kind == HandBack ? RecordedResult : m.Kind == HandOver ? HandOffs.Taken : read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        var done = new Message(Done, m.Subject) { Text = result };
        if (m.Kind != Ask) return AnswerAsync(read, done);
        var question = Question.Read(m.Body);
        var (colleague, nobody) = Taker(session!, question, read.Sender);
        if (nobody is not null) return AnswerAsync(read, Refusal(m, nobody));
        if (colleague is not null) done = done with { Body = JsonSerializer.Serialize(colleague, SessionFact.Wire) };
        if (question.Materials is not { Count: > 0 } names) return AnswerAsync(read, done);
        var to = colleague is null ? question.Session : colleague.From?.Session;
        Copying(read, "asked", async (held, ct) => done with
        {
            Attrs = Handing.Write(Number(m, to, colleague is null && to is not null, await NamedAsync(read.Message, session!, names, held, ct).ConfigureAwait(false))),
        });
        return Task.CompletedTask;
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
            item = new Input.Settled(run.Opened.Run, run.Request, run.End, policy.Retries, run.Machine.Took);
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
        Machine.Step On(object at) =>
            Machine.On(before, life.InHand?.Verb, at, life.Provider.Card?.MidTurn ?? false, life.Agent is not null,
                // Live text and readings plan nothing, and a turn can bring thousands of them.
                at is Input.FromRun { What: SessionFact live } && !Session.MovesStatus(live) ? null : BudgetFor(before, life, asked: at is Verb.Compact), life.Current?.Closing is not null, life.Take, life.Current is not null);
        var step = transition is null ? Machine.Nothing : On(transition);
        if (step.Stranded is { } stranded)
            step = On(await PassOnAsync(stranded, life, transition!, item is Input.Settled ? proof!.From.Opened.Cast : null).ConfigureAwait(false));
        if (input is Verb.Resume or Verb.Move && before is { Parent: null, State: SessionState.Stopped } && step.Then is [.., Do.Prepare])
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
        : denied.Compact is { } left ? Refusal(request, denied.Why) with { Attrs = Attrs.None.With("compact", left) }
        : denied.Unfit is { } unfit ? Refusal(request, denied.Why) with { Attrs = Attrs.None.With("unfit", JsonSerializer.Serialize(unfit, SessionFact.Wire)) }
        : Refusal(request, denied.Why);
}
