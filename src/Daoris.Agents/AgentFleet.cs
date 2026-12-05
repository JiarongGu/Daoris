using System.ComponentModel;
using Daoris.Kernel;

namespace Daoris.Agents;

public sealed record AgentFleetOptions
{
    /// <summary>Where each kind's program is installed, read at every launch; null holds none (a kind that ships as a package then cannot start).</summary>
    public Toolchain? Toolchain { get; init; }
    /// <summary>The variables a launch may inherit; null is this process's own.</summary>
    public IReadOnlyDictionary<string, string>? Inherited { get; init; }
    /// <summary>The API an account of the OpenAI-compatible kind is held by; null when none is configured.</summary>
    public Func<AccountId, ApiEndpoint?> EndpointOf { get; init; } = _ => null;
    /// <summary>What admits a session (the machine's headroom); `Admit` refuses without one.</summary>
    public Scheduler? Scheduler { get; init; }
    public TimeSpan OpenTimeout { get; init; } = TimeSpan.FromMinutes(2);
    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>How long a sign-in may take, the owner's part in a browser included.</summary>
    public TimeSpan SignInTimeout { get; init; } = TimeSpan.FromMinutes(10);
    /// <summary>How long an agent whose `auth/status` says "unknown" is asked again before it is taken as not able to say.</summary>
    public TimeSpan StatusWait { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>How long a turn of an agent that says no end may be quiet, with no call open, before it is taken as ended.</summary>
    public TimeSpan QuietEnd { get; init; } = TimeSpan.FromSeconds(60);
    /// <summary>How often that quiet is looked for.</summary>
    public TimeSpan QuietPoll { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>How far apart starts on one account go while its sign-in is near expiry and could not be renewed first.</summary>
    public TimeSpan RefreshStagger { get; init; } = TimeSpan.FromSeconds(10);
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;
    /// <summary>Where the fleet says why a sign-in could not start its agent: the host's log.</summary>
    public Action<string> Log { get; init; } = _ => { };
}

/// <summary>The agents over the protocol door. It decides nothing about where a line goes next or whether a permission is granted.</summary>
public sealed class AgentFleet(Accounts accounts, HeldProcesses held, IClock clock, AgentFleetOptions? options = null) : IAgents, IDisposable
{
    static readonly TimeSpan AfterTurnEvery = TimeSpan.FromMinutes(5);

    readonly AgentFleetOptions o = options ?? new();
    readonly SignInGuard guard = new(clock, (options ?? new()).RefreshStagger);
    readonly object gate = new();
    // The fleet's own token: a read many callers wait on is not one caller's to cancel.
    readonly CancellationTokenSource life = new();
    readonly Dictionary<string, Task<Used?>> reading = [];
    readonly Dictionary<string, (int Fails, DateTimeOffset Until)> failures = [];
    readonly Dictionary<string, DateTimeOffset> afterTurn = [];

    public IReadOnlyList<AgentInfo> Known => [.. accounts.Adapters.Select(a => new AgentInfo(a.Id, a.Models, a.ChecksKey, a.Package, a.MachineHome is not null))];

    /// <summary>Whether the agent's program is here: a kind that ships as a package has its install in the toolchain, any other has nothing to install. A sign-in does not install a missing one: the provider list does.</summary>
    public bool Installed(AgentId id) => accounts.Adapters.FirstOrDefault(a => a.Id == id) is not { Package: not null } || o.Toolchain?.Program(id) is not null;

    public void Dispose() => life.Cancel();

    /// <summary>The scheduler's ticket for a session (the machine's room only: an account's limit is its caller's, a line's placement or a reader's refusal), never awaited here. What the
    /// start will be refused for is refused first, a start with no account named or owed and none of its agent open among it, as it would be at the start. The place is held until the
    /// process ends; the start given it gives it back where it fails.</summary>
    public Ticket Admit(StartRequest request, Seating seat)
    {
        var (_, lives) = Validate(request);
        if (request.Account is null && lives is null && accounts.Choose(request.Agent, request.Model) is null)
            throw new NoAccountReady(request.Agent);
        return (o.Scheduler ?? throw new InvalidOperationException("the fleet has no scheduler to admit a session")).Queue(new Ask(Ask.Session, seat.Session, $"{seat.Role}/{request.Agent.Value}", seat.Patience) { Repo = seat.Repo });
    }

    public async Task<Run> StartAsync(StartRequest request, CancellationToken ct)
    {
        var place = request.Admitted;
        try
        {
            var (adapter, lives) = Validate(request);
            if (place is { Squeezed: true }) o.Log($"a session of {request.Agent.Value} started on a busy machine after waiting {place.Waited.TotalSeconds:0} s");
            return await OpenAsync(request, adapter, lives, place, ct);
        }
        catch { if (place is not null) await place.DisposeAsync(); throw; }   // a start that does not run gives its place back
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
        if (accounts.Find(account.Value) is null) throw new InvalidOperationException($"account {account.Value} was removed");   // gone as one switched off is: refused, and the line that cast it goes elsewhere
        var fact = accounts.Fact(account);
        if (fact.Agent != adapter.AccountKey) throw new ArgumentException($"account {TagOf(fact)} belongs to {fact.Agent}, not {request.Agent.Value}", nameof(request));
        if (!fact.On) throw new InvalidOperationException($"account {TagOf(fact)} is switched off");
    }

    async Task<Run> OpenAsync(StartRequest request, AgentAdapter adapter, AccountId? lives, Place? place, CancellationToken ct)
    {
        var account = request.Account ?? lives ?? accounts.Choose(request.Agent, request.Model)
            ?? throw new NoAccountReady(request.Agent);   // a pin was judged by Validate, a chosen account is its agent's and on
        var fact = accounts.Fact(account);

        await guard.BeforeStartAsync(adapter, fact, () => ReadOnce(account, renewal: true), ct);
        var core = new RunCore(accounts, account, clock, token => ReadAfterTurn(account, token), place);
        var door = Door(adapter, request, fact, core);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(o.OpenTimeout);
        string conversation;
        try { conversation = await door.OpenAsync(request.Prompt, limit.Token); }
        catch (OperationCanceledException)
        {
            await door.ReapAsync();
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
                door.Say(words);
                return Task.CompletedTask;
            },
            async () =>
            {
                core.Close();
                await door.InterruptAsync();
                try { await door.ReapAsync(); }
                finally { core.End(EndKind.Cancelled, null); }   // the place goes back whatever the reaping did
            },
            async () =>
            {
                await core.Settled;
                core.Close();
                try { await door.ReapAsync(); }
                finally { core.End(EndKind.Done, null); }
            }, door.Mode, () => core.Ended);
    }

    /// <summary>Each caller waits with its own token; the read itself runs under the fleet's, so a caller that gives up does not fail the rest.</summary>
    public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct)
    {
        Task<Used?> shared;
        lock (gate)
        {
            if (!reading.TryGetValue(account.Value, out shared!) || shared.IsCompleted)
                reading[account.Value] = shared = Task.Run(() => ReadOnce(account));
        }
        return shared.WaitAsync(ct);
    }

    // The read that follows a turn: at most one in five minutes for an account, whoever asks.
    Task<Used?> ReadAfterTurn(AccountId account, CancellationToken ct)
    {
        lock (gate)
        {
            var now = clock.Now;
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
        if (adapter.ChecksKey && o.EndpointOf(account) is { } endpoint)
        {
            phase?.Invoke(SignInPhase.Starting);   // the key is checked before any agent starts, so the check is reported as the step this kind has
            phase?.Invoke(SignInPhase.Checking);
            if (await KeyCheck.AcceptedAsync(endpoint, ct) == false)
            {
                accounts.Record(account, new SignedOut(clock.Now, "the endpoint refused the key"));
                return false;
            }
        }
        if (adapter.Package is not null && o.Toolchain?.Program(adapter.Id) is null) throw new AgentUnstarted(adapter.Id, UnstartedKind.NotInstalled);   // a sign-in never installs: the provider list installs, then the card signs in
        var door = new AcpDoor(new DoorStart(held, new RunCore(accounts, account, clock, _ => Task.FromResult<Used?>(null)), adapter, o.Zone,
            () => LaunchEnvironment.Prepare(adapter, Input(adapter, fact, fact.Folder)), Owner(adapter, account), fact.Folder, null, null, null,
            (_, _) => Task.FromResult(PermissionVerdict.Deny("a sign-in asks for nothing")), o.QuietEnd, o.QuietPoll, StatusWait: o.StatusWait));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(o.SignInTimeout);
        bool? signedIn;
        try { signedIn = await door.SignInAsync(phase, asked, limit.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new SignInStopped(adapter.Id, SignInWhy.Timeout, limit: o.SignInTimeout); }   // nobody finished it in time; the door reaps its own process
        if (signedIn is { } known) accounts.Record(account, known ? new SignedIn(clock.Now) : new SignedOut(clock.Now, "the agent asked for authentication"));
        return signedIn;
    }

    // The door the agent is driven through (): its program is the one it names (Codex's own CLI) or the install the record names.
    IDoor Door(AgentAdapter adapter, StartRequest request, AccountFact fact, RunCore core) =>
        adapter.Door(new DoorStart(held, core, adapter, o.Zone, () => LaunchEnvironment.Prepare(adapter, Input(adapter, fact, request.WorkingDirectory) with { CommitAs = request.CommitAs }, adapter.Native),
            Owner(adapter, new AccountId(fact.Id)), request.WorkingDirectory, request.Model, request.Effort, request.ResumeConversation, request.AskPermission,
            o.QuietEnd, o.QuietPoll, o.EndpointOf(new AccountId(fact.Id))?.Key, ModeId(adapter, request.Mode), request.Tools, o.StatusWait,
            mode => adapter.Ran(mode, fact.Folder, request.WorkingDirectory, request.Mode), request.Mode));

    // The id of the mode a start sets: none for the agent's own, else the agent's mode of that kind (null where it has none).
    static string? ModeId(AgentAdapter adapter, RunMode mode) => mode switch { RunMode.Read => adapter.ReadModeId, RunMode.Full => adapter.FullModeId, RunMode.Ask => adapter.AskModeId, _ => null };

    LaunchInput Input(AgentAdapter adapter, AccountFact fact, string cwd) =>
        new(fact.Folder, cwd, o.Inherited ?? LaunchEnvironment.Own(), o.Toolchain?.Cli(adapter.Id), o.EndpointOf(new AccountId(fact.Id)), ProgramOf(adapter));

    // A kind that ships as a package runs the install the record names, and without one there is nothing to start.
    string? ProgramOf(AgentAdapter adapter) => o.Toolchain?.Program(adapter.Id) ?? (adapter.Package is null ? null
        : throw new InvalidOperationException($"{adapter.Id.Value} has no installed adapter: run `agent update {adapter.Id.Value}`"));

    // What names an account outside the window: its kind and number, never its label or who it is signed in as.
    string TagOf(AccountFact fact) => $"{accounts.AdapterOf(fact).DisplayName} {fact.Number}";

    string NameOf(AccountId id) => accounts.List().FirstOrDefault(a => a.Id == id)?.Tag ?? id.Value;

    // A read asks nothing that would make the agent refresh a near-expiry sign-in (a start renews it first, under the guard: `renewal`, whose
    // refresh is its own); and a sign-in file the agent emptied meanwhile is put back from the bytes seen before.
    async Task<Used?> ReadOnce(AccountId account, bool renewal = false)
    {
        var ct = life.Token;
        var fact = accounts.Fact(account);
        var now = clock.Now;
        if (accounts.AdapterOf(fact) is not { Usage: { } probe } adapter) return null;
        if (AccountJudge.State(fact, now) == AccountState.Limited) return null;
        if (!renewal && guard.Expiring(adapter, fact)) return null;
        lock (gate) if (failures.TryGetValue(account.Value, out var failed) && now < failed.Until) return null;

        (IReadOnlyList<WindowUse> Windows, string? Plan, Told? Who)? read = null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(o.ReadTimeout);
        var before = renewal || adapter.CredentialFile is not { } file ? null : StoredSignIn.Held(fact.Folder, file);
        var held = renewal || before is not null;   // a renewal runs only on a sign-in that holds tokens (the guard saw them expiring)
        PutResult? restored = null;
        try { read = await Probe(adapter, fact, probe, limit.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException) { }
        finally { restored = SignInGuard.Restore(adapter, fact, before); }
        // A file that holds no stored sign-in is a sign-out only where tokens were held before the read.
        if (held && adapter.CredentialFile is { } emptied && StoredSignIn.Read(fact.Folder, emptied) is { Cleared: true })
            accounts.Record(account, new SignedOut(clock.Now, restored == PutResult.Refused
                ? "the stored sign-in is empty, and its file is a link, so it was not put back" : "the stored sign-in is empty"));

        if (read?.Who is { } told) accounts.Told(account, told.Who);
        lock (gate)
        {
            if (read is not { Windows.Count: > 0 })
            {
                var fails = failures.GetValueOrDefault(account.Value).Fails;
                failures[account.Value] = (fails + 1, now + Backoff.After(fails));
                return null;
            }
            failures.Remove(account.Value);
        }
        var used = new Used(now, read.Value.Windows, read.Value.Plan);
        accounts.Record(account, used);
        return used;
    }

    async Task<(IReadOnlyList<WindowUse> Windows, string? Plan, Told? Who)?> Probe(AgentAdapter adapter, AccountFact fact, UsageProbe probe, CancellationToken ct)
    {
        await using var process = held.Start(LaunchEnvironment.Prepare(adapter, Input(adapter, fact, fact.Folder), probe.Command),
            Owner(adapter, new AccountId(fact.Id)));
        _ = new Stderr(process);
        foreach (var line in probe.Input) process.Input.WriteLine(line);
        // Both answers are waited for, in whatever order they come, within the read's bound; windows alone stand if that bound ends first.
        IReadOnlyList<WindowUse>? windows = null;
        string? plan = null;
        Told? who = null;
        try
        {
            await foreach (var line in process.Lines.WithCancellation(ct))
            {
                who ??= probe.Who?.Invoke(line);
                if (windows is null && probe.Read(line, clock.Now) is { } read) (windows, plan) = (read, probe.Plan(line));
                if (windows is not null && (who is not null || probe.Who is null)) break;
            }
        }
        catch (OperationCanceledException) when (windows is not null) { }
        return windows is null && who is null ? null : (windows ?? [], plan, who);
    }

    static string Owner(AgentAdapter adapter, AccountId account) => $"agent:{adapter.Id.Value}:{account.Value}";

    string Names() => string.Join(", ", accounts.Adapters.Select(a => a.Id.Value));
}
