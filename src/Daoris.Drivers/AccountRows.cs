using System.Diagnostics;
using System.Globalization;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Drivers;

/// <summary>Every catalogue key this unit emits; Words.json holds each in English and Chinese.</summary>
internal static class AccountWords
{
    public const string DetailReady = "agents.account.detail.ready", DetailNear = "agents.account.detail.near",
        DetailSpendCapped = "agents.account.detail.spend-capped", DetailLimited = "agents.account.detail.limited", DetailUnclear = "agents.account.detail.unclear",
        DetailSignedOut = "agents.account.detail.signed-out", DetailExtra = "agents.account.detail.extra",
        DetailOff = "agents.account.detail.off", DetailNotInstalled = "agents.account.detail.not-installed";
    public const string Plan = "agents.account.plan", SignedInAs = "agents.account.signed-in-as", WindowFive = "agents.window.five-hour", WindowWeek = "agents.window.seven-day", WindowExtra = "agents.window.extra",
        WindowOther = "agents.window.other", WindowUsed = "agents.window.used", WindowLimit = "agents.window.limit", WindowFamily = "agents.window.family";
    public const string WindowUnknown = "agents.window.unknown", WindowBucket = "agents.window.bucket", WindowDays = "agents.window.days",
        WindowHours = "agents.window.hours", WindowMinutes = "agents.window.minutes", WindowSeconds = "agents.window.seconds";
    public const string BalanceExtra = "agents.balance.extra", BalanceCurrency = "agents.balance.currency", BalanceCredits = "agents.balance.credits",
        BalanceCreditAmount = "agents.balance.credit-amount", BalanceUnlimited = "agents.balance.unlimited",
        BalancePrepaid = "agents.balance.prepaid", BalancePrepaidAmounts = "agents.balance.prepaid-amounts";
    public const string WaitsLimitUntil = "agents.account.waits.limit-until", WaitsLimit = "agents.account.waits.limit", WaitsUnclear = "agents.account.waits.unclear", WaitsSpendCap = "agents.account.waits.spend-cap",
        WaitsSignIn = "agents.account.waits.sign-in", WaitsExtra = "agents.account.waits.extra";
    public const string ActSwitchOn = "agents.account.act.switch-on", ActSwitchOff = "agents.account.act.switch-off",
        ActReadUsage = "agents.account.act.read-usage", ActAllowExtra = "agents.account.act.allow-extra",
        ActForbidExtra = "agents.account.act.forbid-extra";
    public const string RefusedVerb = "agents.account.refused.verb", RefusedRow = "agents.account.refused.row",
        RefusedSignIn = "agents.account.refused.sign-in",
        RefusedSignInUnasked = "agents.account.refused.sign-in-unasked", RefusedSignInBusy = "agents.account.refused.sign-in-busy", DoneSignIn = "agents.account.done.sign-in";
    public const string ActSignIn = "agents.account.act.sign-in", ActSignInAgain = "agents.account.act.sign-in-again", ActRemove = "agents.account.act.remove",
        AskRemove = "agents.account.ask.remove", AskRemoveMachine = "agents.account.ask.remove-machine", RefusedRemove = "agents.account.refused.remove", RefusedSignInCancelled = "agents.account.refused.sign-in-cancelled", DetailSigningIn = "agents.account.detail.signing-in", DetailSignInFailed = "agents.account.detail.sign-in-failed";
    public const string PhaseStart = "agents.signin.phase.start", PhaseBrowser = "agents.signin.phase.browser", PhaseCheck = "agents.signin.phase.check";
    public const string StepLink = "agents.signin.step.link", StepCode = "agents.signin.step.code", ActOpenLink = "agents.account.act.open-link";
    public const string StoppedNoMethod = "agents.account.stopped.no-method", StoppedDeviceOff = "agents.account.stopped.device-off", StoppedLogin = "agents.account.stopped.login",
        StoppedEnded = "agents.account.stopped.ended", StoppedTimeout = "agents.account.stopped.timeout", StoppedBusy = "agents.account.stopped.busy",
        StoppedKeyRefused = "agents.account.stopped.key-refused", StoppedModelOutOfTier = "agents.account.stopped.model-out-of-tier", StoppedKeyLimited = "agents.account.stopped.key-limited",
        StoppedModelUnknown = "agents.account.stopped.model-unknown", StoppedNoKey = "agents.account.stopped.no-key", StoppedRegion = "agents.account.stopped.region",
        FormKey = "agents.account.form.key";
    public const string Title = "agents.account.title", NameRow = "agents.account.name", ActRename = "agents.account.act.rename",
        RefusedLabel = "agents.account.refused.label", RefusedLabelEmpty = "agents.account.refused.label-empty";
    public const string ProviderClaude = "agents.provider.claude-code", ProviderClaudeAbout = "agents.provider.claude-code.about", ProviderCodex = "agents.provider.codex-acp",
        ProviderCodexAbout = "agents.provider.codex-acp.about", ProviderGemini = "agents.provider.gemini-cli", ProviderGeminiAbout = "agents.provider.gemini-cli.about", ProviderOther = "agents.provider.other", ProviderOtherAbout = "agents.provider.other.about",
        ProviderVersion = "agents.provider.version", ProviderMissing = "agents.provider.missing", ProviderInstalling = "agents.provider.installing", ProviderUpdating = "agents.provider.updating",
        AdapterFailed = "agents.provider.failed", CodexSandboxPreparing = "agents.codex.sandbox-preparing";
    public const string ActReadAll = "agents.account.act.read-all", Reading = "agents.account.reading", ReadFailed = "agents.account.read-failed",
        WindowFree = "agents.window.free", AgeNow = "agents.window.age.now", AgeMinutes = "agents.window.age.minutes", AgeHours = "agents.window.age.hours", AgeDays = "agents.window.age.days";
    public const string WindowResets = "agents.window.resets", WindowReset = "agents.window.reset", WindowResetUnknown = "agents.window.reset-unknown",
        InSoon = "agents.reset.in.soon", InMinutes = "agents.reset.in.minutes", InHours = "agents.reset.in.hours", InHoursMinutes = "agents.reset.in.hours-minutes",
        InDays = "agents.reset.in.days", InDaysHours = "agents.reset.in.days-hours", AtToday = "agents.reset.today", AtWeekday = "agents.reset.weekday", AtDate = "agents.reset.date",
        Sun = "agents.weekday.sun", Mon = "agents.weekday.mon", Tue = "agents.weekday.tue", Wed = "agents.weekday.wed", Thu = "agents.weekday.thu", Fri = "agents.weekday.fri", Sat = "agents.weekday.sat";
    public const string RefusedNotInstalled = "agents.account.refused.not-installed", RefusedNotStarted = "agents.account.refused.not-started";
}

/// <summary>A provider as the window lists it: its name and the line that says what it is, in catalogue words.</summary>
public static class Providers
{
    public static Words Name(AgentId id) => AgentAdapter.For(id)?.ProviderWords is { } own ? new(own.Name) : new(AccountWords.ProviderOther, new Dictionary<string, string> { ["agent"] = id.Value });

    public static Words About(AgentId id) => new(AgentAdapter.For(id)?.ProviderWords?.About ?? AccountWords.ProviderOtherAbout);

    /// <summary>Where an adapter stands: its version once installed, else not installed; while a job runs, what it does; after one failed, that it did.</summary>
    public static Words State(string? version, AdapterJob? job) => job switch
    {
        { Failed: { } failed } => failed,
        { Update: false } => new(AccountWords.ProviderInstalling),
        { Update: true } => new(AccountWords.ProviderUpdating, new Dictionary<string, string> { ["version"] = version ?? "" }),
        _ => version is null ? new(AccountWords.ProviderMissing) : new(AccountWords.ProviderVersion, new Dictionary<string, string> { ["version"] = version }),
    };
}

/// <summary>What a sign-in came to: signed in or not, said in catalogue words.</summary>
public sealed record SignInResult(bool SignedIn, Words Words, bool Busy = false);

/// <summary>The accounts as rows (kind "account"), one per account. State, wait and deadline are judged here from the account's
/// facts; a press names a verb the row offered or is refused. Of the account's folder only who its agent's profile says it is signed in as is shown, and nothing
/// the agent's raw words hold.</summary>
public sealed class AccountRows : IRowSource
{
    public const string RowKind = "account";

    readonly Accounts accounts;
    readonly IAgents agents;
    readonly TimeProvider clock;
    readonly RowFeed feed;
    readonly object gate;   // the feed's, so a build reads the sign-ins and a press is judged and done at one moment
    readonly HashSet<string> signingIn = [];
    readonly Dictionary<string, List<PhaseFact>> phases = [];
    readonly Dictionary<string, SignInAsk> asks = [];   // under the gate: what the agent of a sign-in in flight asked of root
    readonly Dictionary<string, (Task Done, CancellationTokenSource Cancel)> running = [];   // under the gate: the sign-in in flight of an account, which a switch-off or a remove ends
    readonly Dictionary<string, int> reading = [];   // under the gate: the reads in flight of each account, so the mark stays until the last ends
    readonly SemaphoreSlim readers = new(AtOnce);   // a few reads at a time, across sweeps
    Task? sweeping;   // under the gate: the look-driven sweep in flight, of which there is one
    readonly Dictionary<string, Words> failed = [];   // under the gate: the accounts whose usage is being read, and those whose last read gave nothing (their reading stays, marked stale)
    bool looking;   // the owner has the accounts page in front
    DateTimeOffset swept;   // when the page last looked for stale readings

    public AccountRows(Accounts accounts, IAgents agents, TimeProvider clock)
    {
        this.accounts = accounts;
        this.agents = agents;
        this.clock = clock;
        feed = new(clock.GetUtcNow().ToUnixTimeMilliseconds(), Current);
        gate = feed.Gate;
        accounts.Changed += () => _ = Task.Run(RefreshSafe);   // never inside the writer's call
    }

    public string Kind => RowKind;

    /// <summary>Whether the program of an agent is installed here (its adapter ships as a package and the toolchain holds none, or not); unset, every agent reads as installed. A signed-out account of one that is not says so and offers no sign-in: the provider list installs.</summary>
    public Func<AgentId, bool>? Installed { get; init; }

    /// <summary>Opens an address of the agent's own sign-in in root's browser, where the desktop gives a way to; unset, the card offers none and shows the address in its step.</summary>
    public Action<string>? OpenLink { get; init; }

    /// <summary>The zone reset times are said in: the machine's own.</summary>
    internal TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

    /// <summary>How often a lapsed limit is looked for while someone watches; the clock changes a row with no write.</summary>
    internal TimeSpan Poll { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Where a refresh that failed is said; the next refresh and the timer go on.</summary>
    internal Action<Exception> Log { get; init; } = e => Trace.TraceError(e.ToString());

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        using var ticking = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ = Tick(ticking.Token);
        try
        {
            await foreach (var change in feed.Watch(ct)) yield return change;
        }
        finally { ticking.Cancel(); }
    }

    async Task Tick(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(Poll, clock);   // on the units' clock, keeping its cadence: a refresh that runs past a beat is followed by it at once
            while (await timer.WaitForNextTickAsync(ct))
            {
                RefreshSafe();
                SweepIfDue();
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>A reading older than this is stale: the page reads it when opened and on each sweep. Orca reads about every 15 minutes while focused; a reading younger than
    /// that is as good as its own cadence, and the quota windows are hours and days long.</summary>
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    /// <summary>The least time between two sweeps for stale readings (Orca's own minimum refetch), so a read that fails is not asked again at every beat. Each read starts an agent's process,
    /// so a few at a time (<see cref="AtOnce"/>).</summary>
    internal static readonly TimeSpan SweepEvery = TimeSpan.FromMinutes(5);
    const int AtOnce = 3;

    /// <summary>The owner has the accounts page in front (true) or not, or has left the window: only then are stale readings looked for, now and at each beat. Nothing reads while nobody looks,
    /// beyond the reads that already happen. The returned task ends with the reads of the opening.</summary>
    public Task Look(bool open)
    {
        lock (gate)
        {
            looking = open;
            return open ? LookSweep() : Task.CompletedTask;
        }
    }

    void SweepIfDue()
    {
        lock (gate) { if (looking) _ = LookSweep(); }
    }

    // One look-driven sweep at a time, and none within the interval of the last (the page's first open excepted): leaving the window and coming back starts no read. Under the gate.
    Task LookSweep()
    {
        if (sweeping is { IsCompleted: false } running) return running;
        if (clock.GetUtcNow() - swept < SweepEvery) return Task.CompletedTask;
        swept = clock.GetUtcNow();
        return sweeping = Task.Run(() => SweepAsync(onlyStale: true));
    }

    // Reads the accounts that can be read, a few at a time; stale ones only, or all. A read that threw is logged and leaves the others to go on.
    async Task SweepAsync(bool onlyStale)
    {
        var now = clock.GetUtcNow();
        // The owner's *Read all* reads the limited too; an automatic sweep leaves them (the fleet would refuse).
        // A kind with no usage probe has nothing to read, so no sweep asks it.
        var due = accounts.List().Where(a => CanRead(a.State) && a.Provider is { } kind && accounts.Adapter(new AgentId(kind))?.Usage is not null
            && (!onlyStale || a.State != AccountState.Limited) && (!onlyStale || a.ReadAt is not { } at || now - at >= StaleAfter)).Select(a => a.Id);
        await Task.WhenAll(due.Select(async id =>
        {
            await readers.WaitAsync();
            try { await ReadAsync(id, CancellationToken.None, owner: !onlyStale); }
            catch (Exception e) { Log(e); }
            finally { readers.Release(); }
        }));
    }

    // One read of an account's usage, shown as reading while it runs; one that gave nothing leaves the last reading, marked stale.
    async Task<UsageRead> ReadAsync(AccountId id, CancellationToken ct, bool owner = false)
    {
        lock (gate) { reading[id.Value] = reading.GetValueOrDefault(id.Value) + 1; RefreshSafe(); }
        UsageRead? result = null;
        try { return result = await agents.ReadAsync(id, owner, ct); }
        finally
        {
            lock (gate)
            {
                if (reading[id.Value] <= 1) reading.Remove(id.Value); else reading[id.Value]--;
                if (result?.Why is { } why) failed[id.Value] = why;
                else if (result is not null) failed.Remove(id.Value);
                RefreshSafe();
            }
        }
    }

    static bool CanRead(AccountState state) => state is not (AccountState.Off or AccountState.SignedOut);

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        var id = new AccountId(press.RowId);
        try
        {
            if (press.Verb == "read-usage")
            {
                if (Check(press) is { } no) return no;
                if (await ReadAsync(id, ct, owner: true) is { Why: { } why }) return new Answer(null, why);
            }
            else if (press.Verb == "read-all")
            {
                if (Check(press) is { } no) return no;
                await SweepAsync(onlyStale: false);
            }
            else if (press.Verb == "rename")
            {
                if (Check(press) is { } no) return no;
                if (press.Payload is not { ValueKind: System.Text.Json.JsonValueKind.Object } p || !p.TryGetProperty("label", out var label) || label.ValueKind != System.Text.Json.JsonValueKind.String) return Refuse(AccountWords.RefusedLabel);
                var given = label.GetString() ?? "";
                if (given.Trim().Length > 0 && Accounts.Cleaned(given).Length == 0) return Refuse(AccountWords.RefusedLabelEmpty);   // all of it was control or direction marks
                lock (gate) accounts.Rename(id, given);
            }
            else if (press.Verb == "switch-off")
            {
                if (Check(press) is { } no) return no;
                lock (gate) accounts.Switch(id, false);
                await EndSignInAsync(id);   // a sign-in under way is cancelled cleanly: its process ends and its steps clear
            }
            else if (press.Verb == "remove")
            {
                if (Check(press) is { } no) return no;
                var last = feed.Find(press.RowId)!;
                await EndSignInAsync(id);
                try { lock (gate) { accounts.Remove(id); phases.Remove(id.Value); asks.Remove(id.Value); Refresh(); } }
                catch (InvalidOperationException) { return Refuse(AccountWords.RefusedRemove); }   // its folder is held: the account stays, and part of its sign-in may be gone, which the words say
                return new Answer(last, null);   // done: the card as it stood, which the window no longer shows
            }
            else if (press.Verb == "open-link")
            {
                // The address is the agent's own, kept here from what it said; the press carries none, so no press can open an address of its own choosing.
                if (Check(press) is { } no) return no;
                string? url;
                lock (gate) url = asks.TryGetValue(press.RowId, out var ask) ? ask.Url : null;
                if (url is not null) OpenLink?.Invoke(url);
            }
            else if (press.Verb == "sign-in")
            {
                // The agent's own authentication, the one the host's `account sign-in` runs; where it needs root it opens a browser.
                if (Check(press) is { } no) return no;
                // A card that takes a key (its form's send): a key given replaces the account's, kept as any key is and never on a row; none checks the one it has again.
                if (press.Payload is { ValueKind: System.Text.Json.JsonValueKind.Object } given && given.TryGetProperty("key", out var key) && key.ValueKind == System.Text.Json.JsonValueKind.String
                    && key.GetString() is { } pasted && pasted.Trim().Length > 0 && feed.Find(press.RowId)?.Form is not null)
                    accounts.GiveKey(id, pasted);
                // A sign-in that did not come to pass says its sentence once, in the step it stopped at; only a refusal before any step is the press's.
                if (await StartSignInAsync(id) is { } busy) return new Answer(null, busy);
            }
            else
                lock (gate)   // offered and done under one hold, so no refresh slips between
                {
                    if (Check(press) is { } no) return no;
                    switch (press.Verb)
                    {
                        case "switch-on": accounts.Switch(id, true); break;
                        case "allow-extra": accounts.AllowExtra(id, true); break;
                        case "forbid-extra": accounts.AllowExtra(id, false); break;
                    }
                }
        }
        catch (KeyNotFoundException) { return Gone(press); }
        return feed.Find(press.RowId) is { } now ? new Answer(now, null) { Made = press.Verb == "sign-in" ? press.RowId : null } : Gone(press);   // a sign-in changes the account: the window shows it
    }

    // A refusal when the row is not shown now or does not offer the verb now (among its acts or as its form's send); null when it does.
    Answer? Check(Press press) => feed.Find(press.RowId) is not { } row ? Gone(press)
        : row.Offers(press.Verb) ? null : Refuse(AccountWords.RefusedVerb, ("verb", press.Verb));

    /// <summary>The sign-in the press and the Daoris assistant's yes start, answered at once: an adapter's install and each step after it are the card's phases, and it
    /// runs on, bounded by the fleet's own timeouts (a fault leaves its step failed on the card). What refuses it before any step (one in flight) is returned;
    /// an account not known throws <see cref="KeyNotFoundException"/>.</summary>
    public async Task<Words?> StartSignInAsync(AccountId id)
    {
        var signing = SignInAsync(id, CancellationToken.None);
        if (signing.IsCompleted) return await signing is { Busy: true } busy ? busy.Words : null;
        _ = signing.ContinueWith(t => t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return null;
    }

    /// <summary>The one sign-in of an account, for the press and for the host's verb: the agent's own authentication (where it needs root it opens a
    /// browser, and root completes it there), judged here with its words. A second one for an account while one is in flight is refused.
    /// An account that is not known throws <see cref="KeyNotFoundException"/>.</summary>
    public async Task<SignInResult> SignInAsync(AccountId id, CancellationToken ct)
    {
        var who = ("account", accounts.List().FirstOrDefault(a => a.Id == id)?.Tag ?? throw new KeyNotFoundException(id.Value));   // the words leave the window (the console, the assistant): the tag, never the label
        var cancelled = false;
        using var own = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (!signingIn.Add(id.Value)) return new(false, Say(AccountWords.RefusedSignInBusy, who), Busy: true);
            running[id.Value] = (done.Task, own);
            phases[id.Value] = [.. Enum.GetValues<SignInPhase>().Select(p => new PhaseFact(p, p == SignInPhase.Starting ? RowState.Working : RowState.Todo, clock.GetUtcNow()))];
            Refresh();
        }
        var verdict = new SignInResult(false, Say(AccountWords.RefusedSignInUnasked, who));   // what a sign-in that was cut short comes to
        try
        {
            verdict = await agents.SignInAsync(id, own.Token, phase => Reach(id, phase), ask => Asked(id, ask)) switch
            {
                true => new(true, Say(AccountWords.DoneSignIn, who)),
                false => new(false, Say(AccountWords.RefusedSignIn, who)),
                null => verdict,
            };
        }
        catch (OperationCanceledException)   // the owner's own: a switch-off or a remove ended it, the agent's process with it; no step is left failed
        {
            cancelled = true;
            verdict = new(false, Say(AccountWords.RefusedSignInCancelled, who));
        }
        catch (AgentUnstarted e)   // a short cause in catalogue words on the step it stopped at; the whole text, which may name a machine path, is the log's (the fleet wrote it)
        {
            verdict = new(false, Say(e.Kind == UnstartedKind.NotInstalled ? AccountWords.RefusedNotInstalled : AccountWords.RefusedNotStarted, who, ("agent", e.Agent.Value)));
        }
        catch (SignInStopped e)   // the agent said nothing of why: Daoris says which of the ways a sign-in ends with no word it was (the agent's own text is the log's)
        {
            verdict = new(false, Say(e.Why switch
            {
                SignInWhy.NoMethod => AccountWords.StoppedNoMethod, SignInWhy.DeviceCodeOff => AccountWords.StoppedDeviceOff, SignInWhy.LoginFailed => AccountWords.StoppedLogin,
                SignInWhy.Ended => AccountWords.StoppedEnded, SignInWhy.Busy => AccountWords.StoppedBusy, SignInWhy.KeyRefused => AccountWords.StoppedKeyRefused,
                SignInWhy.ModelOutOfTier => AccountWords.StoppedModelOutOfTier, SignInWhy.KeyLimited => AccountWords.StoppedKeyLimited, SignInWhy.ModelUnknown => AccountWords.StoppedModelUnknown,
                SignInWhy.NoKey => AccountWords.StoppedNoKey, SignInWhy.RegionRefused => AccountWords.StoppedRegion,
                _ => AccountWords.StoppedTimeout,
            }, who, ("agent", e.Agent.Value), ("model", e.Model ?? ""), ("minutes", Math.Max(1, (int)Math.Round((e.Limit ?? TimeSpan.Zero).TotalMinutes)).ToString())));
        }
        finally { Settle(id, verdict, cancelled); done.TrySetResult(); }
        // Signed in, the plan and windows are read once, now, through the usage probe: the card shows them at the sign-in's end.
        if (verdict.SignedIn) await ReadAsync(id, ct);
        return verdict;
    }

    // Ends the sign-in of an account that is under way and waits, bounded, for it to have ended (its process reaped, its steps cleared).
    async Task EndSignInAsync(AccountId id)
    {
        (Task Done, CancellationTokenSource Cancel) run;
        lock (gate) if (!running.TryGetValue(id.Value, out run)) return;
        try { run.Cancel.Cancel(); }
        catch (ObjectDisposedException) { return; }   // it ended as the cancel came
        try { await run.Done.WaitAsync(TimeSpan.FromSeconds(15)); }
        catch (TimeoutException) { }
    }

    static Answer Gone(Press press) => Refuse(AccountWords.RefusedRow, ("id", press.RowId));

    void RefreshSafe()
    {
        try { Refresh(); }
        catch (Exception e) { Log(e); }
    }

    /// <summary>Reads the accounts again and sends each row that differs from the one last sent, with a higher version.</summary>
    public void Refresh() => feed.Refresh();

    /// <summary>Every account's row and the rows under it, built under the feed's lock.</summary>
    List<Row> Current()
    {
        var current = new List<Row>();
        var shown = accounts.Shown();
        var now = clock.GetUtcNow();
        // Where a limit would move to: the one choice the starts use, among the accounts of a kind that has more than one to move between.
        var next = shown.GroupBy(s => s.View.Agent).Where(g => g.Count(s => s.View.On && s.View.SignedIn) > 1)
            .Select(g => accounts.Choose(KindOf(g.First().View), null)).OfType<AccountId>().ToHashSet();
        foreach (var (account, who) in shown)
        {
            var steps = PhaseRows(account).ToList();
            var under = Read(account, who, now, reading.ContainsKey(account.Id.Value), failed.GetValueOrDefault(account.Id.Value)).Concat(steps).ToList();
            var kind = KindOf(account);
            current.Add(Build(account, now, signingIn.Contains(account.Id.Value) ? Standing.InFlight : steps.Any(s => s.State == RowState.Failed) ? Standing.Failed : Standing.None, Installed?.Invoke(kind) != false, agents.Known.FirstOrDefault(k => k.Id == kind)?.Package, OpenLink is not null && asks.ContainsKey(account.Id.Value), next.Contains(account.Id)) with { Children = [.. under.Select(s => s.Id)] });
            current.AddRange(under);
        }
        return current;
    }

    static Answer Refuse(string key, params (string, string)[] args) =>
        new(null, new Words(key, args.Length == 0 ? null : args.ToDictionary(a => a.Item1, a => a.Item2)));

    // Where a limit holds the account: until its clock time, with the countdown, said in the catalogue (the unit words every time of its rows).
    Words Until(DateTimeOffset? at, DateTimeOffset now) => new(AccountWords.WaitsLimitUntil, null, ResetWords.Of(at, now, Zone).Parts);

    static Words Say(string key, params (string, string)[] args) =>
        new(key, args.Length == 0 ? null : args.ToDictionary(a => a.Item1, a => a.Item2));

    enum Standing { None, InFlight, Failed }

    // The agent of an account as the fleet knows it (an account is kept under its kind's key, which is not always the agent's id).
    AgentId KindOf(AccountView a) => accounts.Adapters.FirstOrDefault(x => x.AccountKey == a.Agent.Value)?.Id ?? a.Agent;

    Row Build(AccountView a, DateTimeOffset now, Standing standing, bool installed, string? package, bool linked, bool next)
    {
        var agent = ("agent", a.Agent.Value);
        var (state, detail, waits) = a.State switch
        {
            AccountState.Off => (RowState.Off, Say(AccountWords.DetailOff, agent), (string?)null),
            AccountState.SignedOut => (RowState.NeedsYou, Say(AccountWords.DetailSignedOut, agent), AccountWords.WaitsSignIn),
            AccountState.ExtraBilling => (RowState.NeedsYou, Say(AccountWords.DetailExtra, agent), AccountWords.WaitsExtra),
            AccountState.SpendCapped => (RowState.NeedsYou, Say(AccountWords.DetailSpendCapped, agent), AccountWords.WaitsSpendCap),
            AccountState.Limited => (RowState.Waiting, Say(AccountWords.DetailLimited, agent), AccountWords.WaitsLimit),
            AccountState.Unclear => (RowState.Waiting, Say(AccountWords.DetailUnclear, agent), AccountWords.WaitsUnclear),
            AccountState.NearLimit => (RowState.Idle,
                Say(AccountWords.DetailNear, agent, ("share", Math.Round(a.Used * 100).ToString(CultureInfo.InvariantCulture))), null),
            _ => (RowState.Idle, Say(AccountWords.DetailReady, agent), null),
        };
        var waiting = a.State is AccountState.Limited or AccountState.Unclear;
        var newest = a.Windows.Count == 0 ? null : a.Windows.MaxBy(w => w.ObservedAt);
        var canRead = CanRead(a.State);
        List<RowAction> acts =
        [
            a.On ? new("switch-off", Say(AccountWords.ActSwitchOff), false) : new("switch-on", Say(AccountWords.ActSwitchOn), false),
        ];
        if (canRead) acts.AddRange([new("read-usage", Say(AccountWords.ActReadUsage), false), new("read-all", Say(AccountWords.ActReadAll), false)]);
        acts.Add(a.AllowExtra ? new("forbid-extra", Say(AccountWords.ActForbidExtra), true) : new("allow-extra", Say(AccountWords.ActAllowExtra), true));
        if (!a.On) acts.RemoveAll(x => x.Verb is "allow-extra" or "forbid-extra" or "read-usage" or "read-all");
        // A card whose sign-in never came to pass (switched off, stopped midway, abandoned) always offers a way on: sign in again, or remove. A sign-in only signs in: the adapter is installed from the provider list.
        // An account signed in by a key signs in through a form on its card: the key again, confidential (masked, never shown back, emptied however the send ends), whose
        // send is its one Sign in; left empty, the key it has is checked again.
        FormSpec? keyForm = null;
        if (!a.SignedIn && standing != Standing.InFlight && installed)
        {
            var signIn = new RowAction("sign-in", Say(a.On && standing != Standing.Failed ? AccountWords.ActSignIn : AccountWords.ActSignInAgain), false);
            if (accounts.Adapters.FirstOrDefault(x => x.AccountKey == a.Agent.Value)?.TakesKey == true) keyForm = new FormSpec(signIn, "key", Say(AccountWords.FormKey), 1, Confidential: true);
            else acts.Insert(0, signIn);
        }
        acts.Add(new("remove", Say(AccountWords.ActRemove), true, Tip: Say(a.Machine ? AccountWords.AskRemoveMachine : AccountWords.AskRemove)));
        if (linked && a.On && standing == Standing.InFlight) acts.Insert(0, new("open-link", Say(AccountWords.ActOpenLink), false));   // the address the agent gave root to open
        // A sign-in in flight reads as work, not as a wait on root (its browser step is the phase's own), whoever looks.
        if (standing == Standing.InFlight && a.On) (state, detail, waits) = (RowState.Working, Say(AccountWords.DetailSigningIn, agent), null);
        else if (standing == Standing.Failed && a.State == AccountState.SignedOut) detail = Say(AccountWords.DetailSignInFailed, agent);
        else if (!installed && a.State == AccountState.SignedOut && a.On) detail = Say(AccountWords.DetailNotInstalled, agent, ("package", package ?? agent.Item2));   // says what installs and why, before anything runs
        acts.Add(new("rename", Say(AccountWords.ActRename), false, true));

        var evidence = newest is null ? new Evidence("guessed", a.Added, null) : new Evidence(newest.Source is null ? "said" : "read", newest.ObservedAt, null);
        if (a.Balances is { } balances && balances.At >= evidence.AsOf) evidence = new Evidence("read", balances.At, null);
        if (a.SignedInAt is { } signed && signed > evidence.AsOf) evidence = new Evidence("read", signed, null);   // the agent said it is signed in, then
        return new Row(a.Id.Value, RowKind, 0, Text.Of(AccountWords.Title, new Dictionary<string, string> { ["tag"] = a.Tag }), new Text(detail, null), state,
            waits is null ? null : new Text(a.State == AccountState.Limited && a.LimitedUntil > now ? Until(a.LimitedUntil, now) : new Words(waits), null), waiting ? newest?.ObservedAt : null,
            a.State == AccountState.Limited ? a.LimitedUntil : null, acts, evidence, [], Shape.Account, Form: keyForm,
            Class: state is RowState.NeedsYou or RowState.Working || standing == Standing.Failed ? "fold-open" : "fold",   // what needs the owner, signs in or failed arrives open; the owner's own press on a line stands until the class changes
            Figures: new Dictionary<string, long> { ["rank"] = !a.On ? 2 : a.SignedIn ? 0 : 1, ["used"] = (long)Math.Round(a.Used * 100), ["at"] = (a.SignedInAt ?? a.Added).ToUnixTimeMilliseconds() }
                .Concat(next ? [KeyValuePair.Create("next", 1L)] : []).ToDictionary());   // where the window stands the card: signed in, then not, then off; within a rank the least used first (a window past its reset counts as free), then newest first
    }

    /// <summary>What was last read of an account, under its card: its name (the owner's label, else the display name or address of who it is signed in as), then who it is signed in as whole, where its agent's profile says (in the detail alone, authored, with no
    /// Subject: the command line's rows print titles and the session rail reads the account's facts by Subject, so the address stays on the card), the plan its
    /// usage probe names, then each window that holds now with its share and reset (a limit the agent said is one too, worded as a limit), rows of the account,
    /// Subject its id, so the session rail and its ring show the windows of the account a session runs on. A window past its reset is a row that reads free, since its reset. Each says when it resets in its WaitsOn (a countdown and the clock in the machine's zone, worded by `ResetWords`), and the account says once how long ago it was read (the `age` row); a read in flight,
    /// a read that failed is a row of its own; the account a limit moves to carries a `next` figure on its row.</summary>
    IEnumerable<Row> Read(AccountView a, AccountIdentity? who, DateTimeOffset now, bool reading, Words? failed)
    {
        // The name the card shows: the owner's label, else the display name (else the address) of who the agent's profile says it is signed in as (a private reading: only on the card, whose title is the provider's alone).
        if ((a.Label ?? who?.Label) is { } name)
            yield return new Row($"{a.Id.Value}/name", "name", 0, Text.Of(AccountWords.NameRow), Text.Written(name), RowState.Idle, null, null, null, [],
                new Evidence(a.Label is null ? "read" : "said", who?.At ?? a.Added, null), [], Shape.Fact);
        if (who is not null)
            yield return new Row($"{a.Id.Value}/identity", "identity", 0, Text.Of(AccountWords.SignedInAs), Text.Written(who.Said), RowState.Idle, null, null, null, [],
                new Evidence("read", who.At, null), [], Shape.Fact);
        if (a.Plan is { } plan)
            yield return new Row($"{a.Id.Value}/plan", "plan", 0, new Text(Say(AccountWords.Plan, ("plan", plan)), null), null, RowState.Idle, null, null, null, [],
                new Evidence("read", a.Windows.Count == 0 ? a.Balances?.At ?? a.Added : a.Windows.Max(w => w.ObservedAt), null), [], Shape.Fact, a.Id.Value, Class: "glance");
        // How long ago the account was read, said once for its windows (they come from one reading) and drawn beside the plan.
        if (a.ReadAt is { } read)
            yield return new Row($"{a.Id.Value}/age", "age", 0, new Text(Age(read, now), null), null, RowState.Idle, null, null, null, [], new Evidence("read", read, null), [], Shape.Fact, a.Id.Value, Class: "glance");
        // What the account's reading is doing now: being made, failed (the last one stands, marked stale, with the reason) or the one a limit moves to.
        if (reading) yield return Status(a, "reading", AccountWords.Reading, null, RowState.Working, now);
        else if (failed is not null) yield return Status(a, "read-failed", AccountWords.ReadFailed, failed, RowState.Idle, now);
        if (a.Balances is { } balances)
            foreach (var row in BalanceRows(a.Id, balances)) yield return row;
        // A window past its reset is free since then, whatever was read; its row says when it reset and that nothing has been read since.
        var windows = a.Windows.Concat(a.Lapsed ?? []).ToList();
        var glance = AccountJudge.Glanced(windows, now);
        foreach (var window in windows)
        {
            var (id, title) = (AccountJudge.Name(window), WindowTitle(window));
            var reset = window.Window.ResetsAt;
            var lapsed = reset <= now;
            var share = lapsed ? 0 : (int)Math.Round(window.Window.UsedShare * 100);
            var said = lapsed ? Say(AccountWords.WindowFree) : Say(AccountWords.WindowUsed, ("share", share.ToString(CultureInfo.InvariantCulture)));
            yield return new Row($"{a.Id.Value}/window/{id}", "window", 0, new Text(title, null), new Text(said, null),
                share >= 100 ? RowState.Waiting : RowState.Idle, new Text(ResetWords.Of(reset, now, Zone), null), null, lapsed ? null : reset, [],
                new Evidence(window.Source is null ? "said" : "read", window.ObservedAt, null), [], Shape.Fact, a.Id.Value,
                Class: AccountJudge.GlanceClass(glance, window), Figures: new Dictionary<string, long> { ["share"] = share });
        }
    }

    static Words WindowTitle(WindowFact fact)
    {
        var window = fact.Window;
        if (fact.Source is null)
            return window.Bucket is { } family ? Say(AccountWords.WindowFamily, ("family", family.Name)) : Say(AccountWords.WindowLimit);
        if (window.Extra) return Say(AccountWords.WindowExtra);

        var title = window.Length switch
        {
            var length when length == WindowUse.FiveHours => Say(AccountWords.WindowFive),
            var length when length == WindowUse.Week => Say(AccountWords.WindowWeek),
            { } length => WindowLength(length),
            _ when window.Label is { } label => Say(AccountWords.WindowOther, ("name", label)),
            _ => Say(AccountWords.WindowUnknown),
        };
        if (window.Bucket is not { } bucket) return title;
        // The existing Claude rows keep their wording: a per-model week reads by its name.
        if (bucket.Group == UsageReads.ClaudeModelGroup && window.Length is { } span && (span == WindowUse.FiveHours || span == WindowUse.Week))
            return Say(AccountWords.WindowOther, ("name", AccountJudge.Name(fact)));
        return new Words(AccountWords.WindowBucket, new Dictionary<string, string> { ["name"] = bucket.Name }, new Dictionary<string, Words> { ["window"] = title });
    }

    static Words WindowLength(TimeSpan length)
    {
        var ticks = length.Ticks;
        var (units, size) = ticks % TimeSpan.TicksPerDay == 0 ? (AccountWords.WindowDays, TimeSpan.TicksPerDay)
            : ticks % TimeSpan.TicksPerHour == 0 ? (AccountWords.WindowHours, TimeSpan.TicksPerHour)
            : ticks % TimeSpan.TicksPerMinute == 0 ? (AccountWords.WindowMinutes, TimeSpan.TicksPerMinute)
            : (AccountWords.WindowSeconds, TimeSpan.TicksPerSecond);
        return Say(units, ("n", ((decimal)ticks / size).ToString("0.#######", CultureInfo.InvariantCulture)));
    }

    static IEnumerable<Row> BalanceRows(AccountId account, AccountBalances balances)
    {
        Row Fact(string id, string kind, string title, Words detail) =>
            new($"{account.Value}/{id}", kind, 0, Text.Of(title), new Text(detail, null), RowState.Idle, null, null, null, [],
                new Evidence("read", balances.At, null), [], Shape.Fact);
        static string Amount(decimal? amount) => amount?.ToString("G29", CultureInfo.InvariantCulture) ?? "—";

        if (balances.Extra is CurrencyBalance money)
            yield return Fact("balance", "balance", AccountWords.BalanceExtra, Say(AccountWords.BalanceCurrency,
                ("currency", money.CurrencyCode), ("balance", Amount(money.Balance)), ("spent", Amount(money.Spent)), ("limit", Amount(money.Limit))));
        else if (balances.Extra is CreditBalance credits)
            yield return Fact("balance", "balance", AccountWords.BalanceCredits, credits.Unlimited ? Say(AccountWords.BalanceUnlimited)
                : Say(AccountWords.BalanceCreditAmount, ("balance", Amount(credits.Balance))));
        if (balances.Prepaid is { } entries)
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                yield return Fact($"prepaid/{i.ToString(CultureInfo.InvariantCulture)}", "prepaid", AccountWords.BalancePrepaid, Say(AccountWords.BalancePrepaidAmounts,
                    ("currency", entry.CurrencyCode), ("total", Amount(entry.Total)), ("granted", Amount(entry.Granted)), ("toppedUp", Amount(entry.ToppedUp))));
            }
    }

    static Row Status(AccountView a, string key, string title, Words? detail, RowState state, DateTimeOffset now) =>
        new($"{a.Id.Value}/{key}", key, 0, Text.Of(title), detail is null ? null : new Text(detail, null), state, null, null, null, [], new Evidence("measured", now, null), [], Shape.Fact);

    /// <summary>How long ago a reading was made, in whole minutes, hours or days: the catalogue says each in its own words.</summary>
    static Words Age(DateTimeOffset at, DateTimeOffset now)
    {
        var ago = now - at;
        Words In(string key, double n) => Say(key, ("n", ((long)n).ToString(CultureInfo.InvariantCulture)));
        return ago < TimeSpan.FromMinutes(1) ? Say(AccountWords.AgeNow) : ago < TimeSpan.FromHours(1) ? In(AccountWords.AgeMinutes, ago.TotalMinutes)
            : ago < TimeSpan.FromHours(48) ? In(AccountWords.AgeHours, ago.TotalHours) : In(AccountWords.AgeDays, ago.TotalDays);
    }

    // One sign-in's step, as it stands: the sign-in that is in flight, or the one that failed (its in-flight step Failed, with the sentence).
    sealed record PhaseFact(SignInPhase Phase, RowState State, DateTimeOffset At, Words? Detail = null);

    static string KeyOf(SignInPhase phase) => phase switch { SignInPhase.Starting => "start", SignInPhase.Browser => "browser", _ => "check" };

    /// <summary>The phase rows of an account's sign-in, in their order: done ones, the one in flight (a wait for root's browser is a wait on them), the failed one, and those to come.</summary>
    IEnumerable<Row> PhaseRows(AccountView a)
    {
        if (!phases.TryGetValue(a.Id.Value, out var list)) return [];
        return list.Select(f => new Row($"{a.Id.Value}/phase/{KeyOf(f.Phase)}", "phase", 0, Text.Of(f.Phase switch { SignInPhase.Starting => AccountWords.PhaseStart, SignInPhase.Browser => AccountWords.PhaseBrowser, _ => AccountWords.PhaseCheck }, new Dictionary<string, string> { ["agent"] = a.Agent.Value }),
            f.Detail is null ? null : new Text(f.Detail, null), f.State, null, f.State is RowState.Todo ? null : f.At, null, [],
            new Evidence("measured", f.At, null), [], Shape.Phase));
    }

    // Each step before `reached` is done and `reached` is in flight, joining the list where it is not there (an install, which only some sign-ins have); a step
    // already failed or done is left as it is, and one in flight after it waits again. A finished install says how long it took.
    void Reach(AccountId id, SignInPhase reached)
    {
        lock (gate)
        {
            if (!phases.TryGetValue(id.Value, out var list)) return;
            if (reached == SignInPhase.Checking) asks.Remove(id.Value);
            phases[id.Value] = [.. list.Select(f => f.Phase < reached && f.State != RowState.Done ? f with { State = RowState.Done, At = clock.GetUtcNow(), Detail = f.Phase == SignInPhase.Browser ? null : f.Detail }   // what the agent asked of root is done with when its login is
                : f.Phase == reached && f.State is RowState.Todo ? f with { State = reached == SignInPhase.Browser ? RowState.NeedsYou : RowState.Working, At = clock.GetUtcNow() }
                : f.Phase > reached && f.State == RowState.Working ? f with { State = RowState.Todo } : f)];
            Refresh();
        }
    }

    // What the agent's own sign-in asks root to do, said on the browser step where root is waiting (its address and, where it gave one, its code); the card offers to open the address.
    void Asked(AccountId id, SignInAsk ask)
    {
        lock (gate)
        {
            if (!signingIn.Contains(id.Value) || !phases.TryGetValue(id.Value, out var list)) return;
            asks[id.Value] = ask;
            var (key, args) = ask.Code is not null ? (AccountWords.StepCode, new[] { ("url", ask.Url), ("code", ask.Code) }) : (AccountWords.StepLink, [("url", ask.Url)]);
            phases[id.Value] = [.. list.Select(f => f.Phase == SignInPhase.Browser ? f with { Detail = Say(key, args) } : f)];
            Refresh();
        }
    }

    // A sign-in over: signed in, its steps leave; not, the step in flight is the one that failed, and the steps stay until the next try.
    void Settle(AccountId id, SignInResult verdict, bool cancelled)
    {
        lock (gate)
        {
            signingIn.Remove(id.Value);
            asks.Remove(id.Value);
            running.Remove(id.Value);
            if (verdict.SignedIn || cancelled || !phases.TryGetValue(id.Value, out var list)) phases.Remove(id.Value);
            else phases[id.Value] = [.. list.Select(f => f.State is RowState.Working or RowState.NeedsYou ? f with { State = RowState.Failed, At = clock.GetUtcNow(), Detail = verdict.Words } : f)];
            Refresh();
        }
    }
}
