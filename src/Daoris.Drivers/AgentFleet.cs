using System.ComponentModel;
using Daoris.Kernel;

namespace Daoris.Drivers;

public sealed record AgentFleetOptions
{
    /// <summary>Where each kind's program is installed, read at every launch; null holds none (a kind that ships as a package then cannot start).</summary>
    public Toolchain? Toolchain { get; init; }
    /// <summary>The variables a launch may inherit; null is this process's own.</summary>
    public IReadOnlyDictionary<string, string>? Inherited { get; init; }
    /// <summary>A folder Daoris owns, neither an account's home nor a copy, where a launch's own files are written (a policy or settings a driver hands its agent by flag or variable).</summary>
    /// A driver that writes one refuses a launch without it (the Host gives its home's run area; a test, its scratch).
    public string? Scratch { get; init; }
    /// <summary>What admits a session (the machine's headroom); `Admit` refuses without one.</summary>
    public Scheduler? Scheduler { get; init; }
    public TimeSpan OpenTimeout { get; init; } = TimeSpan.FromMinutes(2);
    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>How long a sign-in may take, the owner's part in a browser included.</summary>
    public TimeSpan SignInTimeout { get; init; } = TimeSpan.FromMinutes(10);
    /// <summary>How long an agent whose `auth/status` says "unknown" is asked again before it is taken as not able to say.</summary>
    public TimeSpan StatusWait { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>How long a session's first turn may show nothing before the transport says why where it knows (Codex preparing its Windows sandbox).</summary>
    public TimeSpan QuietWait { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>How far apart starts on one account go while its sign-in is near expiry and could not be renewed first.</summary>
    public TimeSpan RefreshStagger { get; init; } = TimeSpan.FromSeconds(10);
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;
    /// <summary>Where the fleet says why a sign-in could not start its agent: the host's log.</summary>
    public Action<string> Log { get; init; } = _ => { };
}

/// <summary>The agents over the protocol transport. It decides nothing about where a session goes next or whether a permission is granted.</summary>
public sealed class AgentFleet(Accounts accounts, IProcesses held, TimeProvider clock, AgentFleetOptions? options = null) : IAgents, IDisposable
{
    static readonly TimeSpan AfterTurnEvery = TimeSpan.FromMinutes(5), RecordBound = TimeSpan.FromSeconds(15);   // RecordBound: what a run's end gives its last facts to reach the account

    readonly AgentFleetOptions o = options ?? new();
    readonly SignInGuard guard = new(clock, (options ?? new()).RefreshStagger);
    readonly object gate = new();
    // The fleet's own token: a read many callers wait on is not one caller's to cancel.
    readonly CancellationTokenSource life = new();
    readonly Dictionary<string, Task<UsageRead>> reading = [];
    readonly Dictionary<string, (int Fails, DateTimeOffset Until, UsageFailure Why)> failures = [];
    readonly Dictionary<string, UsageFailure> why = [];   // under the gate: why each account's last read gave nothing
    readonly Dictionary<string, DateTimeOffset> afterTurn = [];
    readonly HashSet<string> signingIn = [];   // under `gate`: the kinds signing in one at a time whose sign-in runs now

    public IReadOnlyList<AgentInfo> Known => [.. accounts.Adapters.Select(a => new AgentInfo(a.Id, a.Models, a.Package, a.MachineHome is not null, a.TakesKey))];

    /// <summary>Whether the agent's program is here: a kind that ships as a package has its install in the toolchain, any other has nothing to install. A sign-in does not install a missing one: the provider list does.</summary>
    public bool Installed(AgentId id) => accounts.Adapters.FirstOrDefault(a => a.Id == id) is not { Package: not null } || o.Toolchain?.Program(id) is not null;

    public void Dispose() => life.Cancel();

    /// <summary>The scheduler's ticket for a session (the machine's room only: an account's limit is its caller's, a session's placement or a reader's refusal), never awaited here. What the
    /// start will be refused for is refused first, a start with no account named or owed and none of its agent open among it, as it would be at the start. The lease is held until the
    /// process ends; the start given it gives it back where it fails.</summary>
    public Ticket Admit(StartRequest request, Seating seat)
    {
        var (_, lives) = Validate(request);
        if (request.Account is null && lives is null && accounts.Choose(request.Agent, request.Model) is null)
            throw new NoAccountReady(request.Agent);
        return (o.Scheduler ?? throw new InvalidOperationException("the fleet has no scheduler to admit a session")).Queue(new AdmissionRequest(AdmissionRequest.Session, seat.Session, $"{seat.Role}/{request.Agent.Value}", seat.Patience) { Repo = seat.Repo });
    }

    public async Task<Run> StartAsync(StartRequest request, CancellationToken ct)
    {
        var lease = request.Admitted;
        try
        {
            var (adapter, lives) = Validate(request);
            if (lease is { Squeezed: true }) o.Log($"a session of {request.Agent.Value} started on a busy machine after waiting {lease.Waited.TotalSeconds:0} s");
            return await OpenAsync(request, adapter, lives, lease, ct);
        }
        catch { if (lease is not null) await lease.DisposeAsync(); throw; }   // a start that does not run gives its lease back
    }

    // What a start is refused for whatever the machine reads: an unknown agent, a model or mode not offered, a resume under another account, an account of another agent or one off.
    (AgentAdapter Adapter, AccountId? Lives) Validate(StartRequest request)
    {
        var adapter = accounts.Adapter(request.Agent) ?? throw new ArgumentException($"unknown agent '{request.Agent.Value}'; known: {Names()}", nameof(request));
        if (request.Model is { } model && adapter.Models.Count > 0 && !adapter.Models.Contains(model, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException($"{request.Agent.Value} does not offer model '{model}'; it offers: {string.Join(", ", adapter.Models)}", nameof(request));
        if (request.Mode != RunMode.Own && ModeId(adapter, request.Mode) is null)
            throw new ArgumentException($"{request.Agent.Value} has no {request.Mode switch { RunMode.Read => "read-only", RunMode.Full => "no-ask", _ => "ask" }} mode, so it cannot be started in one", nameof(request));
        var lives = request.ResumeConversation is { } resume ? accounts.OwnerOf(resume) : null;
        if ((request.Account ?? lives) is { } pin) Pinned(request, adapter, lives, pin);
        return (adapter, lives);
    }

    void Pinned(StartRequest request, AgentAdapter adapter, AccountId? lives, AccountId account)
    {
        if (lives is not null && lives != account)
            throw new ArgumentException($"conversation '{request.ResumeConversation}' lives in the home of account '{NameOf(lives)}', not '{NameOf(account)}'; "
                + "a conversation lives in its account's home and is resumed under that account only", nameof(request));
        if (accounts.Find(account.Value) is null) throw new InvalidOperationException($"account {account.Value} was removed");   // gone as one switched off is: refused, and the session that cast it goes elsewhere
        var fact = accounts.Fact(account);
        if (fact.Agent != adapter.AccountKey) throw new ArgumentException($"account {TagOf(fact)} belongs to {fact.Agent}, not {request.Agent.Value}", nameof(request));
        if (!fact.On) throw new InvalidOperationException($"account {TagOf(fact)} is switched off");
    }

    async Task<Run> OpenAsync(StartRequest request, AgentAdapter adapter, AccountId? lives, AdmissionLease? lease, CancellationToken ct)
    {
        var account = request.Account ?? lives ?? accounts.Choose(request.Agent, request.Model)
            ?? throw new NoAccountReady(request.Agent);   // a pin was judged by Validate, a chosen account is its agent's and on
        var fact = accounts.Fact(account);

        await guard.BeforeStartAsync(adapter, fact, () => ReadOnce(account, renewal: true), ct);
        if (adapter.MachineRefusal() is { } walled) throw new AgentUnstarted(adapter.Id, UnstartedKind.NotStarted, walled);   // the machine's own settings would undo the takeover
        var core = new RunCore(accounts, account, clock, token => ReadAfterTurn(account, token), lease);
        var transport = Transport(adapter, request, fact, core);
        using var deadline = new CancellationTokenSource(o.OpenTimeout, clock);   // on the units' clock, as every deadline of the fleet
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        string conversation;
        try { conversation = await transport.OpenAsync(request.Prompt, limit.Token); }
        catch (OperationCanceledException)
        {
            await transport.ReapAsync();
            if (ct.IsCancellationRequested) throw;
            core.Fail(new Failure(EndKind.Fatal, null, null, "the agent did not answer in time"));
            conversation = request.ResumeConversation ?? "";
        }
        if (conversation.Length > 0) accounts.Remember(conversation, account);
        return new Run(account, conversation, core.Reader,
            (words, token) =>
            {
                token.ThrowIfCancellationRequested();
                core.BeginTurn();
                transport.Say(words);
                return Task.CompletedTask;
            },
            async () =>
            {
                core.Close();
                await transport.InterruptAsync();
                try { await transport.ReapAsync(); }
                finally { core.End(EndKind.Cancelled, null); }   // the lease goes back whatever the reaping did
                await core.Drained(RecordBound);
            },
            async () =>
            {
                await core.Settled;
                core.Close();
                try { await transport.ReapAsync(); }
                finally { core.End(EndKind.Done, null); }
                await core.Drained(RecordBound);
            }, transport.Mode, () => core.EndedAtOpen);
    }

    /// <summary>Each caller waits with its own token; the read itself runs under the fleet's, so a caller that gives up does not fail the rest.</summary>
    public async Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct) => (await ReadAsync(account, owner: false, ct)).Used;

    /// <summary>The owner's press: the failure backoff and the limit do not refuse it (every automatic read keeps both).</summary>
    public async Task<Used?> ReadNowAsync(AccountId account, CancellationToken ct) => (await ReadAsync(account, owner: true, ct)).Used;

    public Task<UsageRead> ReadAsync(AccountId account, bool owner, CancellationToken ct) => Shared(owner ? "owner:" + account.Value : account.Value, () => Renewed(account, owner), ct);

    // Every read: a sign-in near expiry (an idle Claude account's almost always is) is renewed under the guard first, as a start does, never skipped; then read.
    async Task<UsageRead> Renewed(AccountId account, bool owner)
    {
        var fact = accounts.Fact(account);
        var adapter = accounts.AdapterOf(fact);
        var source = adapter.Usage?.Source;
        if (!owner && Skipped(fact) is { } skipped) return Nothing(fact, skipped, source, log: false);   // an automatic read at a limit or in backoff renews nothing, and says nothing more
        // Orca never refreshes a login from a usage read ("only a user-started Claude process may refresh"), because a Claude refresh token is single-use and a process it does not own may hold it.
        // That holds for the machine account (the owner's own Claude Code folder, which an interactive Claude Code shares and the guard does not serialize): it is read while its token is fresh, and
        // when it is expiring it is not renewed, not even by the owner's press; it updates the next time Claude runs. An account home Daoris owns is different: every Claude process on it goes
        // through the guard, which serializes renewals per account and puts back an emptied file, so an expiring login there is renewed under it, for every read (an idle account's login is
        // almost always expiring, and skipping it would leave every reading stale). A login that cannot be renewed is not retried: the account is signed out and says so.
        if (guard.Dead(adapter, fact))
        {
            accounts.Record(account, new SignedOut(clock.GetUtcNow(), "the stored sign-in can no longer be renewed"));
            return Nothing(fact, UsageFailure.Of(UsageFailureKind.StaleToken), source);
        }
        if (accounts.IsMachine(fact) && guard.Expiring(adapter, fact)) return Nothing(fact, UsageFailure.MachineExpiring, source);
        await guard.BeforeStartAsync(adapter, fact, () => ReadOnce(account, renewal: true), life.Token);
        return await ReadOnce(account, owner: owner);
    }

    // Why an automatic read is not made now: the account is at its limit, or it is in the failure backoff. The owner's read is neither.
    UsageFailure? Skipped(AccountFact fact)
    {
        var now = clock.GetUtcNow();
        if (AccountJudge.State(fact, now) == AccountState.Limited)
            return UsageFailure.Limited(AccountJudge.LimitedUntil(fact, now) ?? now);
        lock (gate)
            return failures.TryGetValue(fact.Id, out var failed) && now < failed.Until
                ? UsageFailure.BackingOff(failed.Fails, failed.Until, failed.Why)
                : null;
    }

    public UsageFailure? WhyNoUsage(AccountId account) { lock (gate) return why.GetValueOrDefault(account.Value); }

    Task<UsageRead> Shared(string key, Func<Task<UsageRead>> read, CancellationToken ct)
    {
        Task<UsageRead> shared;
        lock (gate)
        {
            if (!reading.TryGetValue(key, out shared!) || shared.IsCompleted)
                reading[key] = shared = Task.Run(read);
        }
        return shared.WaitAsync(ct);
    }

    // The read that follows a turn: at most one in five minutes for an account, whoever asks.
    Task<Used?> ReadAfterTurn(AccountId account, CancellationToken ct)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (afterTurn.TryGetValue(account.Value, out var last) && now - last < AfterTurnEvery) return Task.FromResult<Used?>(null);
            afterTurn[account.Value] = now;
        }
        return ReadUsageAsync(account, ct);
    }

    public async Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null)
    {
        var fact = accounts.Fact(account);
        try { return await SignInOnceAsync(account, fact, accounts.AdapterOf(fact), phase, asked, ct); }
        catch (Exception e) when (e is AgentUnstarted or SignInStopped)
        {
            o.Log($"the sign-in of account {TagOf(fact)} could not complete: {e.Message}");
            throw;
        }
    }

    async Task<bool?> SignInOnceAsync(AccountId account, AccountFact fact, AgentAdapter adapter, Action<SignInPhase>? phase, Action<SignInAsk>? asked, CancellationToken ct)
    {
        if (adapter.MachineRefusal() is { } walled) throw new AgentUnstarted(adapter.Id, UnstartedKind.NotStarted, walled);
        if (adapter.TakesKey)
        {
            // A kind signed in by a key has no other sign-in: with none pasted it says so, and no agent starts (Gemini's would offer Google's own login).
            if (accounts.Key(account) is not { } key) throw new SignInStopped(adapter.Id, SignInWhy.NoKey);
            phase?.Invoke(SignInPhase.Starting);   // the key is checked before any agent starts, so the check is reported as the step this kind has
            phase?.Invoke(SignInPhase.Checking);
            var model = accounts.CheckedModel(account) ?? adapter.Models.FirstOrDefault() ?? "";
            var (read, why) = await adapter.CheckKeyAsync(model, key, ct);
            if (read == KeyRead.Unread) return null;   // nobody could say: no agent is started on a key nothing checked (Gemini's `authenticate` takes any key unasked)
            if (read == KeyRead.Refused)   // said plainly on the card: the key, the key's tier for the model, its rate limit, the model or the region
            {
                // Only a refused key signs the account out: a rate limit now, a model past the key's tier, unknown or not served there leaves a working key as it was.
                if (why == SignInWhy.KeyRefused) accounts.Record(account, new SignedOut(clock.GetUtcNow(), "the API refused the key"));
                throw new SignInStopped(adapter.Id, why ?? SignInWhy.KeyRefused, model: model);
            }
        }
        if (adapter.Package is not null && o.Toolchain?.Program(adapter.Id) is null) throw new AgentUnstarted(adapter.Id, UnstartedKind.NotInstalled);   // a sign-in never installs: the provider list installs, then the card signs in
        var transport = adapter.Transport(new TransportStart(held, new RunCore(accounts, account, clock, _ => Task.FromResult<Used?>(null)), adapter, o.Zone,
            () => LaunchEnvironment.Prepare(adapter, Input(adapter, fact, fact.Folder), adapter.Native), Owner(adapter, account), fact.Folder, null, null, null,
            (_, _) => Task.FromResult(PermissionReply.Deny("a sign-in asks for nothing")), StatusWait: o.StatusWait, MachineSignIn: accounts.IsMachine(fact),
            Key: () => accounts.Key(account)));
        lock (gate) if (adapter.OneSignInAtATime && !signingIn.Add(adapter.Id.Value)) throw new SignInStopped(adapter.Id, SignInWhy.Busy);   // another account of the kind signs in now
        using var deadline = new CancellationTokenSource(o.SignInTimeout, clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        bool? signedIn;
        try { signedIn = await transport.SignInAsync(phase, asked, limit.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new SignInStopped(adapter.Id, SignInWhy.Timeout, limit: o.SignInTimeout); }   // nobody finished it in time; the transport reaps its own process
        finally { if (adapter.OneSignInAtATime) lock (gate) signingIn.Remove(adapter.Id.Value); }
        if (signedIn is { } known) accounts.Record(account, known ? new SignedIn(clock.GetUtcNow()) : new SignedOut(clock.GetUtcNow(), "the agent asked for authentication"));
        return signedIn;
    }

    // The transport the agent is driven through: its program is the one it names (Codex's own CLI) or the install the record names.
    ITransport Transport(AgentAdapter adapter, StartRequest request, AccountFact fact, RunCore core) =>
        adapter.Transport(new TransportStart(held, core, adapter, o.Zone, () => LaunchEnvironment.Prepare(adapter, Input(adapter, fact, request.WorkingDirectory) with { CommitAs = request.CommitAs, Model = request.Model }, adapter.Native),
            Owner(adapter, new AccountId(fact.Id)), request.WorkingDirectory, request.Model, request.Effort, request.ResumeConversation, request.AskPermission,
            ModeId(adapter, request.Mode), request.Tools, o.StatusWait,
            mode => adapter.Ran(mode, fact.Folder, request.WorkingDirectory, request.Mode), request.Mode, QuietWait: o.QuietWait, Key: () => accounts.Key(new AccountId(fact.Id))));

    // The id of the mode a start sets: none for the agent's own, else the agent's mode of that kind (null where it has none).
    static string? ModeId(AgentAdapter adapter, RunMode mode) => mode switch { RunMode.Read => adapter.ReadModeId, RunMode.Full => adapter.FullModeId, RunMode.Ask => adapter.AskModeId, _ => null };

    LaunchInput Input(AgentAdapter adapter, AccountFact fact, string cwd) =>
        new(fact.Folder, cwd, o.Inherited ?? LaunchEnvironment.Own(), o.Toolchain?.Cli(adapter.Id), ProgramOf(adapter), Scratch: o.Scratch);

    // A kind that ships as a package runs the install the record names, and without one there is nothing to start.
    string? ProgramOf(AgentAdapter adapter) => o.Toolchain?.Program(adapter.Id) ?? (adapter.Package is null ? null
        : throw new InvalidOperationException($"{adapter.Id.Value} has no installed adapter: run `agent update {adapter.Id.Value}`"));

    // What names an account outside the window: its kind and number, never its label or who it is signed in as.
    string TagOf(AccountFact fact) => $"{accounts.AdapterOf(fact).DisplayName} {fact.Number}";

    string NameOf(AccountId id) => accounts.List().FirstOrDefault(a => a.Id == id)?.Tag ?? id.Value;

    // A read asks nothing that would make the agent refresh a near-expiry sign-in (a start renews it first, under the guard: `renewal`, whose
    // refresh is its own); and a sign-in file the agent emptied meanwhile is put back from the bytes seen before.
    // A read that gets nothing says why (`WhyNoUsage`, and one line of the host's log). The owner's read (`owner`) is refused by neither the limit nor the backoff.
    async Task<UsageRead> ReadOnce(AccountId account, bool renewal = false, bool owner = false)
    {
        var ct = life.Token;
        var fact = accounts.Fact(account);
        var now = clock.GetUtcNow();
        var adapter = accounts.AdapterOf(fact);
        if (adapter.Usage is not { } probe) return Nothing(fact, UsageFailure.NoProbe);
        if (!renewal && !owner && Skipped(fact) is { } skipped) return Nothing(fact, skipped, probe.Source, log: false);
        if (!renewal && guard.Expiring(adapter, fact)) return Nothing(fact, UsageFailure.Of(UsageFailureKind.DelegatedRefreshRequired), probe.Source);   // the renewal before it did not mend it

        (Used? Used, Told? Who, UsageFailure? Failure) read = default;
        using var deadline = new CancellationTokenSource(o.ReadTimeout, clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        // The bytes held before the run, a renewal's too: a refused single-use refresh leaves the file emptied, and that is put back, never taken for a sign-out.
        var before = adapter.CredentialFile is not { } file ? null : StoredSignIn.Held(fact.Folder, file);
        var held = before is not null;
        PutResult? restored = null;
        try { read = await Probe(adapter, fact, probe, limit.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            read.Failure = UsageFailure.TimedOut(o.ReadTimeout);
        }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException)
        {
            o.Log($"the usage read of account {TagOf(fact)} could not start its agent ({e.GetType().Name})");   // the type alone: the message may hold a machine path
            read.Failure = UsageFailure.Of(UsageFailureKind.CliUnavailable);
        }
        finally { restored = SignInGuard.Restore(adapter, fact, before); }
        // A file that holds no stored sign-in is a sign-out only where tokens were held before the read.
        if (held && adapter.CredentialFile is { } emptied && StoredSignIn.Read(fact.Folder, emptied) is { Cleared: true })
            accounts.Record(account, new SignedOut(clock.GetUtcNow(), restored == PutResult.Refused
                ? "the stored sign-in is empty, and its file is a link, so it was not put back" : "the stored sign-in is empty"));

        if (read.Who is { } told) accounts.Told(account, told.Who);
        lock (gate)
        {
            if (read.Used is not { HasUsage: true })
            {
                var reason = read.Failure ?? UsageFailure.Of(UsageFailureKind.UsageUnavailable);
                if (!owner)   // the owner's press does not make the automatic backoff longer
                {
                    var fails = failures.GetValueOrDefault(account.Value).Fails;
                    failures[account.Value] = (fails + 1, now + Backoff.After(fails), reason);
                }
                return Nothing(fact, reason, probe.Source);
            }
            failures.Remove(account.Value);
            why.Remove(account.Value);
        }
        var used = read.Used with { At = now };
        accounts.Record(account, used);
        return new UsageRead(used);
    }

    // A read that gave nothing: its reason is kept for the card and written once to the log (key and arguments, which carry no path or credential).
    UsageRead Nothing(AccountFact fact, UsageFailure failure, UsageSource? source = null, bool log = true)
    {
        lock (gate) why[fact.Id] = failure;
        var reason = failure.Words;
        if (log) o.Log($"the usage read of account {TagOf(fact)} gave nothing: {reason.Key}"
            + string.Concat((reason.Args ?? new Dictionary<string, string>()).Select(a => $" {a.Key}={a.Value}"))
            + (reason.Times is { } times ? string.Concat(times.Select(t => $" {t.Key}={t.Value:O}")) : "")
            + (reason.Parts is { } parts ? string.Concat(parts.Select(p => $" {p.Key}={p.Value.Key}")) : ""));
        return new UsageRead(failure, source);
    }

    async Task<(Used? Used, Told? Who, UsageFailure? Failure)> Probe(AgentAdapter adapter, AccountFact fact, UsageProbe probe, CancellationToken ct)
    {
        await using var process = held.Start(LaunchEnvironment.Prepare(adapter, Input(adapter, fact, fact.Folder), probe.Command),
            Owner(adapter, new AccountId(fact.Id)));
        var stderr = new Stderr(process, new Seal(() => accounts.Secrets.Values()));
        foreach (var line in probe.Input) await process.Input.WriteLineAsync(line, ct);
        // Both answers are waited for in either order. Usage alone stands if the bound ends first.
        Used? used = null;
        Told? who = null;
        try
        {
            await foreach (var line in process.Lines.WithCancellation(ct))
            {
                who ??= probe.Who?.Invoke(line);
                used ??= probe.Read(line, clock.GetUtcNow());
                if (used is not null && (who is not null || probe.Who is null)) break;
            }
        }
        catch (OperationCanceledException) when (used is not null) { }
        if (used is null && who is null)
        {
            // It ended with no answer: a failed exit says its code and its last error line (scrubbed of machine paths); a clean one, that it said no usage.
            int? code = null;
            try { code = await process.Exited.WaitAsync(TimeSpan.FromSeconds(2), ct); }
            catch (Exception e) when (e is TimeoutException or OperationCanceledException) { }
            if (code is { } failed and not 0)
            {
                var last = (await stderr.TailAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
                return (null, null, UsageFailure.Exited(failed, last));
            }
        }
        return (used, who, null);
    }

    static string Owner(AgentAdapter adapter, AccountId account) => $"agent:{adapter.Id.Value}:{account.Value}";

    string Names() => string.Join(", ", accounts.Adapters.Select(a => a.Id.Value));
}
