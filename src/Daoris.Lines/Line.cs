using Daoris.Agents;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Work;
using AgentAsking = Daoris.Agents.Asking;
using AgentSaid = Daoris.Agents.Said;
using AgentTurnEnded = Daoris.Agents.TurnEnded;
using DeliverySubmitted = Daoris.Delivery.Submitted;
using DeliveryStopped = Daoris.Delivery.Stopped;


namespace Daoris.Lines;

/// <summary>One line: its fact log, its open part and the landing it watches. Every decision runs under one gate, so a word, a turn's end and a
/// red are answered one at a time; a fact is written before anyone is told what it records. A failure is a `Waits` with its reason, and its timer
/// wakes the line to do again what it left undone, 1, 4 and 16 minutes after the fault, then every 16.</summary>
internal sealed class Line(Lines lines, string id, SessionWords opened, CopyLease copy, FactLog<LineFact> log)
{
    SessionId Session => new(id);
    internal SessionWords Opened => opened;
    const int LastCap = 4_000, FindingsCap = 4_000, TurnBudget = 28_000, FailureCap = 300;
    internal const string StallWait = "stalled";
    internal const string NudgeWords = "The session is waiting for a commit of your work on this branch. Commit what you have and end your turn.";
    /// <summary>What the nudge reminds the builder of, which its story entry words (`lines.story.nudge.commit`); the words above are told as written.</summary>
    internal const string NudgeKey = "nudge.commit";
    internal const string PlaceWait = "place", TransientWait = "retry";
    const string GoOnStart = "The last request failed on the provider's side";

    /// <summary>What a try after a provider failure is told: the provider's own sentence, and that an effect whose result the failure cut off is checked before it is repeated.</summary>
    internal static string GoOnWords(string? failure) =>
        $"{GoOnStart} ({(string.IsNullOrWhiteSpace(failure) ? "no words" : failure)}). Go on where you stopped, after anything said above. "
        + "Before you repeat a step whose result you did not see, check whether it already took effect.";
    /// <summary>What root's *Finish* has Daoris tell the builder, once, at the end of a turn (*Stop the turn* tells it nothing).</summary>
    internal const string FinishWords = "Root is finishing this line. Commit what you have and end your turn; take up nothing new.";
    internal const string ResetWords = "The limit on your account has lifted. Go on with the work.";
    internal const string RestartWords = "Daoris restarted and your conversation goes on here. Look at the repository, then go on with the work.";
    internal const string AskedOfSupervisor = "The builder ended two turns in a row with no commit while the session waits for one.";

    sealed class Part(int id, Run run, string name)
    {
        public Actor? Actor;
        public int Id = id;
        public Run Run = run;
        public string Name = name;
        public readonly System.Text.StringBuilder Last = new();
        public bool Superseded, Wrote, Resumed, TurnSeen, Quiet, Broke = true;   // Broke: the next chunk begins a new message; Quiet: its last turn was ended by the quiet bound, not the agent
        public string Sent = "";
        public Spent? Turn;   // what the agent reported spending that no fact holds yet: the next turn's end or the part's end writes it
        public readonly TaskCompletionSource Ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    readonly SemaphoreSlim gate = new(1, 1);
    Part? current;

    Asking? asking;
    Asking Asks => asking ??= new Asking(lines, id, () => State, Append, () => copy.Path, part => Hear(part, () => HeardPartAsync(part)));

    /// <summary>The tools one part's builder is served over its own connection: `ask` to a role (the `panel` a brainstorm), `ask_part` for another
    /// repository, `say` to the line's supervisor, and Daoris's own tools (`OwnTools`). They speak as that part's actor from this line: none takes a line, a session or a sender, so
    /// nothing in a call says who calls.</summary>
    IReadOnlyList<Tool> ToolsOf(Actor actor) => [
        new("ask", "Ask the holder of a role a question about your work and wait for its YES or NO and its words; the role `panel` brainstorms it, "
            + "each panel holder listing proposals on its own and the supervisor synthesising them.", ["role", "words"],
            (a, ct) => Asks.AskRoleAsync(a["role"], a["words"], actor, ct)),
        new("ask_part", "Ask another repository this home knows for a part of your own ask: its title and its brief, which its builder "
            + "starts from. It is judged first. This returns at once; how the part ended (what landed, or why it was given up) comes to you later as a word.", ["repository", "title", "brief"],
            (a, ct) => Asks.PartAsync(a["repository"], a["title"], a["brief"], actor, ct)),
        new("say", "Tell your line's supervisor something it should know; nothing is returned but that it was told. Its answer, when it gives one, comes to you as a word.", ["words"],
            async (a, ct) =>
            {
                if (Asks.Ended) return "Not told: the line has landed or ended, so nothing more is taken from you.";
                var words = CopyPaths.Scrubbed(a["words"], copy.Path);   // as rows show it
                var asked = await Asks.TellAsync(words, ct);
                Append(new Called("say", words, Daoris.Kernel.Outcome.Pass, Question: asked.Value, Request: asked.Request));   // its answer is owed the builder, across a restart
                Hear(asked.Value, () => HeardAsync(asked));
                return "told";   // what the builder reads; the row says it in the reader's language
            }),
        new("done", "Say the ask is done and needs no commit: what it asks changes nothing, or is already so. The line stops asking you to commit, and root may "
            + "finish it with nothing to land. Never use it for work you changed: commit that, and it is submitted.", ["why"],
            async (a, ct) =>
            {
                var why = CopyPaths.Scrubbed(a["why"], copy.Path);
                if (!await UnchangedAsync(ct))
                {
                    Append(new Called("done", why, Daoris.Kernel.Outcome.Refused, Reason: LinesWords.RefusedCommitted));
                    return "Not noted: your copy holds a change, committed or not. Commit what is wanted (it lands through delivery) and discard the rest.";
                }
                Append(new SaidDone(why));
                Append(new Called("done", why, Daoris.Kernel.Outcome.Pass));
                return "Noted: nobody asks you to commit now. End your turn; root may finish the line with nothing to land.";
            }),
        .. Own.Tools,
    ];

    /// <summary>Whether the copy holds no change: nothing committed past its base, nothing submitted, and nothing uncommitted (git's status names no path). False while the copy a restart freed is taken again.</summary>
    async Task<bool> UnchangedAsync(CancellationToken ct)
    {
        if (!copyHeld) return false;
        return State.Submitted is null && await Options.Copies.HeadOfAsync(copy, ct) == State.Started.Base && !(await Options.Copies.StatusAsync(copy, ct)).Contains('\n');
    }

    OwnTools? own;
    /// <summary>Daoris's own tools on this line's copy and run alone.</summary>
    OwnTools Own => own ??= new OwnTools(Options, Session, () => copy, Append, () => State.Parts.LastOrDefault()?.Access != "readonly");

    /// <summary>The asks a rule allowed this line's builder since this host began, counted by tool.</summary>
    internal IReadOnlyList<(string Tool, int Count, DateTimeOffset Last)> Allowed => asking?.Allowed ?? [];

    readonly System.Collections.Concurrent.ConcurrentDictionary<int, PartFigures> figures = new();

    /// <summary>What each part's agent has reported and Daoris sent it, by part (in memory: a restart forgets it until the agent reports again).</summary>
    internal IReadOnlyDictionary<int, PartFigures> Figures => new Dictionary<int, PartFigures>(figures);

    void Figure(Part part, Func<PartFigures, PartFigures> change)
    {
        figures.AddOrUpdate(part.Id, _ => change(new PartFigures()), (_, was) => change(was));
        lines.Changed();
    }

    async Task<bool> SayToAsync(Part part, string text, long root)
    {
        Figure(part, f => f.Sent(text, root));
        await part.Run.SayAsync(text, Life);
        return true;
    }

    /// <summary>The agent's tokens as the line keeps them, mapped here at the edge so a name changed in Agents never changes a stored fact.</summary>
    static Spent Spend(TurnTokens t) => new(t.Turn.Input, t.Turn.Cached, t.Turn.Output, t.ByModel.ToDictionary(m => m.Key, m => new Spent(m.Value.Input, m.Value.Cached, m.Value.Output)));

    LinesOptions Options => lines.Options;
    CancellationToken Life => lines.Life.Token;

    public string Id => id;

    /// <summary>The line's facts with their times and their fold, read once a change: a fact written meanwhile leaves the read it began on unkept, so a look
    /// never keeps an older one. The rows and every look read this.</summary>
    internal (IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts, LineState State) Folded
    {
        get
        {
            long seen;
            lock (folded) { if (kept is { } k) return k; seen = appended; }
            IReadOnlyList<(DateTimeOffset At, LineFact Fact)> facts = [.. log.Read().Select(e => (e.At, e.Fact))];
            var now = (facts, LineState.Of(facts));
            lock (folded) if (appended == seen) kept = now;
            return now;
        }
    }

    public LineState State => Folded.State;

    readonly object folded = new();
    (IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts, LineState State)? kept;
    long appended;

    /// <summary>What the builder last said: its latest turn's last message, as the turn kept it.</summary>
    internal string? Closing() => State.Turns.LastOrDefault()?.Last;

    public IReadOnlyList<LineFact> Facts() => [.. log.Read().Select(e => e.Fact)];

    public void Append(LineFact fact)
    {
        if (Life.IsCancellationRequested) return;   // the host is ending: what a dead process cannot write is not written
        lock (folded) { log.Append(fact); appended++; kept = null; }   // one step: whoever reads the fact in the log never folds without it
        lines.Changed();
    }

    // ---- parts ----

    /// <summary>Opens the builder of a line that has no part; a failure is a wait its own timer retries, never the caller's concern.</summary>
    public Task OpenFirstPartAsync(CancellationToken ct) => WithGate(OpenFirstHeldAsync, ct);

    /// <summary>The account the builder row names (by its name) among the accounts of the agent the line starts on; none where the row says `any` or names none.</summary>
    AccountId? CastAccount()
    {
        var state = State;
        if (Options.Seats.Of(CastRoles.Builder, new RepoId(state.Started.Repo)) is not { Account: not "any" } cast || cast.Agent != state.Started.Agent) return null;
        return Options.Accounts.Of(AgentOf(state)).Select(a => a.Id).FirstOrDefault(id => id.Value == cast.Account);
    }

    /// <summary>The same, the gate held; a line a look found part-less may have been given its part meanwhile.</summary>
    async Task OpenFirstHeldAsync()
    {
        if (State.Parts.Count > 0) return;
        var agent = State.HandingTo is { } to ? new AgentId(to) : AgentOf(State);   // a hand-over asked before the first part opened names its agent
        var account = Options.Accounts.PickedFor(Session) ?? CastAccount();
        try { await OpenPartAsync("start", () => BriefedPrompt(State), null, Options.Accounts.Of(agent).Any(a => a.Id == account) ? account : null, agent); }
        catch (Exception e) when (e is not OperationCanceledException) { Failed(e); }
    }

    /// <summary>Opening a part failed: the line waits to be placed with the reason, and its timer tries again after a backoff.</summary>
    void Failed(Exception e)
    {
        Append(new MoveFailed(e.Message, (e as NoAccountReady)?.Agent.Value));
        var state = State;
        if (state.Waits != PlaceWait) Append(new Waits(PlaceWait));
        if (state.FailedAt is { } failed) lines.Due(id, failed + Backoff(state.Failures));   // from the failure's own time, as the look reads it
    }

    /// <summary>What a part with no memory of the line is told first: the standing words and the brief, the brief in a file where it is long.</summary>
    string BriefedPrompt(LineState state) =>
        Brief.Prompt(Brief.Standing(id, opened.Title), Brief.Of(state, opened, Brief.Bound), brief => Spill("brief")(brief));

    static AgentId AgentOf(LineState state) => new(state.Parts.LastOrDefault()?.Agent ?? state.Started.Agent);

    int looks;

    /// <summary>The scheduler's ask for the line's next part, for one agent: queued once and kept while it waits (its place in the fair order with it), used when the part opens,
    /// withdrawn by a stop, a hand-over, the line's end, or a look whose route no longer opens a part (<see cref="opening"/>). Never awaited: the scheduler's grant wakes the line, whose
    /// look asks again under the gate. Kept in memory only: a restart has none, and asks afresh.</summary>
    Ticket? ticket;
    AgentId? ticketFor;
    bool opening;   // the look's route asked to open a part in this pass

    /// <summary>Whether the scheduler granted the ask: its change is a look then.</summary>
    internal bool Granted => Volatile.Read(ref ticket)?.Place is not null;

    /// <summary>Why the line's next part waits for the machine and until when, read live from its ask; none without one.</summary>
    internal (string Name, Daoris.Kernel.Rows.Words Why, DateTimeOffset Until)? Machine => Options.Scheduler.Wait(Daoris.Kernel.Ask.Session, id);

    /// <summary>The repository of a session the builder asked of another that has not answered yet, the line's wait while parked; none without one.</summary>
    internal string? AskedOf => Options.Work.PartsOf(Session).FirstOrDefault(p => !State.Words.Any(w => w.Key == LineState.HeardKey("part", p.Part.Value))).Repo;

    /// <summary>Gives back what the ticket holds (its place in the queue, or a place granted and not used), the gate held; the row's wait goes with it.</summary>
    void Withdraw()
    {
        if (Interlocked.Exchange(ref ticket, null) is not { } held) return;
        held.Withdraw();
        lines.Changed();
    }

    /// <summary>Opens the next part, on the part before it agent unless one is named, where the machine admits it, the gate held: never for a session that exited, and always in a copy
    /// the line holds (one a restart freed is taken again). Its ask is validated (what the start would be refused for throws) and queued once, or kept; waiting, it opens nothing, and
    /// its row reads why and until when from the ask. The prompt is made only once the part may open; with <paramref name="tell"/> the held words are told after it, marked told only
    /// once the part opened with its run open (one that ended at its open keeps them for the next).</summary>
    async Task OpenPartAsync(string why, Func<string?> prompt, string? resume, AccountId? account, AgentId? agent = null, bool tell = false)
    {
        if (Exited) return;
        opening = true;
        if (!CopyHeld()) return;   // the take's end looks again
        var state = State;
        agent ??= AgentOf(state);
        // The model and effort are the cast row's for the builder role, where the row is for the agent that opens (a model names one agent's own).
        // The harness mode is the role's whatever the agent: `own` (the default) sets none, `full` is its full access, `ask` its ask mode, whose asks go to the
        // judge. What the part records is the mode the agent reported running in, never the one asked for.
        var cast = Options.Seats.Of(CastRoles.Builder, new RepoId(state.Started.Repo));
        var tier = cast is not null && cast.Agent == agent.Value ? cast : null;
        var request = new StartRequest(agent, account, copy.Path, "", tier?.Model, tier?.Effort, resume, [], (_, _) => Task.FromResult(PermissionVerdict.Deny("not started")),
            Modes.Of(cast?.Mode), CommitIdentity.In(copy.Path));   // a commit in its own shell is by the repository, as its commit tool's is
        if (ticket is not null && ticketFor != agent) Withdraw();   // asked for another agent
        if (ticket is null) (ticketFor, ticket) = (agent, Options.Agents.Admit(request, new Seating(id, state.Started.Repo, CastRoles.Builder, Options.Turn())));
        Place? place = ticket.Place;
        if (place is null) { lines.Changed(); return; }   // its row says why
        ticket = null;
        lines.Changed();
        try
        {
            if (tell) await TellAsync((text, root) => StartPartAsync(request with { Prompt = text }, why, root, Interlocked.Exchange(ref place, null)), prompt());
            else await StartPartAsync(request with { Prompt = prompt()! }, why, 0, Interlocked.Exchange(ref place, null));
        }
        finally { if (place is not null) await place.DisposeAsync(); }   // nothing was started on it
    }

    /// <summary>Starts the part's agent on the place admitted and opens the part on what the line holds now; the one before has ended (its fact written) by now. Whether its run is
    /// open after the start: one that ended at its open (a resume refused) took nothing it was told.</summary>
    async Task<bool> StartPartAsync(StartRequest request, string why, long root, Place? place)
    {
        var (state, agent, prompt, resume) = (State, request.Agent, request.Prompt, request.ResumeConversation);
        // A builder is an actor of its own; a part that goes on from an earlier one (a resume, a part after a restart, a hand-over) alike serves the line's session, minted with its id.
        var previous = state.Parts.LastOrDefault()?.Actor is { } before ? Options.Actors.Get(before) : null;
        var actor = Options.Actors.Mint(ActorKind.Agent, previous, new ActorScope(CastRoles.Builder, id, state.Started.Repo, agent.Value));
        var tools = ToolsOf(actor);
        var started = await Options.Agents.StartAsync(request with { Tools = tools, AskPermission = (ask, _) => Asks.PermitAsync(ask, actor, Life), Admitted = place }, Life);
        var open = !started.Ended;
        var part = new Part(state.Parts.Count + 1, started, Options.AccountTag(started.Account)) { Resumed = resume is not null, Sent = resume is null || !open ? "" : prompt, Actor = actor };
        figures[part.Id] = new PartFigures { Tools = tools.Sum(t => PartFigures.Estimate(t.Name + t.Description + string.Concat(t.Fields.Select(f => f.Name)))) }.Sent(prompt, root);   // published with the part, by its PartOpened below
        Append(new PartOpened(part.Id, agent.Value, part.Name, started.Account.Value, started.Conversation, why, actor.Id,
            Access(started.Mode), started.Mode?.Id, started.Mode?.PreAllowed == true));
        current = part;
        _ = Task.Run(() => PumpAsync(part));
        return open;
    }

    /// <summary>What a reported mode's asks come to, as a part keeps it (Lines' own words, so a name changed in Agents never changes a stored fact).</summary>
    static string Access(ModeRan? mode) => mode?.Asking switch
    {
        AgentAsking.Asks => "asks", AgentAsking.Full => "full", AgentAsking.ReadOnly => "readonly", AgentAsking.Own => "own", AgentAsking.Review => "review", _ => "unreported",
    };

    /// <summary>The part's end is written once, by whoever ends it first.</summary>
    void WriteEnd(Part part, string how, string? words = null)
    {
        lock (part) { if (part.Wrote) return; part.Wrote = true; }
        if (part.Actor is { } actor) Options.Actors.End(actor, how);
        Append(new PartEnded(part.Id, how, words, Interlocked.Exchange(ref part.Turn, null)));
    }

    static string? Clip(string? words, int cap) => words is { Length: > 0 } && words.Length > cap ? words[..cap] : words;

    /// <summary>Reads a part's facts: its last message and tier, a turn's end, its end. The starter is the run's single reader.</summary>
    async Task PumpAsync(Part part)
    {
        try
        {
            await foreach (var fact in part.Run.Facts)
            {
                if (fact is AgentTurnEnded) part.TurnSeen = true;
                if (fact is AgentTurnEnded or ContextNow or ToolCalled or ServerGiven) Figure(part, f => f.Take(fact));
                switch (fact)
                {
                    case AgentSaid said:   // the turn's last message is built from its chunks; a call ends a message
                        if (part.Broke) part.Last.Clear();
                        part.Broke = false;
                        part.Last.Append(said.Text);
                        break;
                    case MessageEnded: part.Broke = true; break;
                    case TierRan tier: Append(new PartTier(part.Id, tier.Ran)); break;
                    case ModeChanged changed: Append(new PartMode(part.Id, Access(changed.Mode), changed.Mode.Id, changed.Mode.PreAllowed)); break;
                    case TurnTokens tokens: part.Turn = part.Turn?.Plus(Spend(tokens)) ?? Spend(tokens); break;   // a late result's (after a quiet end) go with the next end
                    case AgentTurnEnded turnEnded when !part.Superseded:
                        part.Quiet = turnEnded.Quiet;
                        var last = part.Last.ToString();
                        part.Last.Clear();   // the next turn's last message is its own, or none
                        part.Broke = true;
                        Append(new TurnEnded(part.Id, last.Length <= LastCap ? last : last[..LastCap], Interlocked.Exchange(ref part.Turn, null), last.Length <= LastCap ? null : Spilled("last", last)));   // first, before anything can fail
                        await Guarded(SettleAsync);
                        break;
                    case Ended ended:
                        if (Life.IsCancellationRequested) break;   // the process is ending: the part is lost as a crash would lose it, and the next start finds it so
                        WriteEnd(part, ended.Kind.ToString(), ended.Kind == EndKind.Transient ? Clip(ended.Raw, FailureCap) : null);
                        part.Ended.TrySetResult();
                        if (State.Over) break;
                        if (ended.Kind == EndKind.Limit && !part.Superseded)
                        {
                            Append(new Waits(PlaceWait));   // a limit is a turn's end: the part goes on elsewhere, or waits
                            await Guarded(PlaceAsync);
                        }
                        else if (ended.Kind == EndKind.Fatal && part.Resumed && !part.TurnSeen && !part.Superseded && !HeldElsewhere(ended.Raw))
                        {
                            Append(new Waits(PlaceWait));   // the agent would not resume the conversation (lost, gone, not resumable): it goes on briefed
                            await Guarded(() => RetryBriefedAsync(part));
                        }
                        else if (ended.Kind == EndKind.Transient && !part.Superseded) await Guarded(TransientAsync);
                        else if (ended.Kind is not (EndKind.Done or EndKind.Cancelled)) Append(new Waits("ended:" + ended.Kind));
                        break;
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException) { Fault(e); }
        finally { part.Ended.TrySetResult(); }
    }

    /// <summary>Deals with the last turn's end: reads the copy's head (a commit beyond the last submitted is the builder's, and goes to
    /// Delivery), then acts on the decision. Only then is the turn settled, so a failure anywhere leaves it unsettled, for the fault's timer.</summary>
    async Task SettleAsync()
    {
        await gate.WaitAsync(Life);
        try
        {
            var state = State;
            if (state.Over || state.Unsettled is not { } turn) return;
            if (!await SubmitHeadAsync(state)) return;
            var decision = DecideEnd(State);
            await ActAsync(decision);
            Append(new Settled(turn));
            if (decision is Decision.Wait or Decision.Ask && current is not { Quiet: true }) await ParkAsync();   // nothing to tell this part: its process ends, its place goes back (a turn the quiet bound ended may still run: its process stays)
            Stalled();
            await WithdrawUnwantedAsync();   // a turn that ended well ends a transient episode: its question is withdrawn
        }
        finally { gate.Release(); }
    }

    /// <summary>The open part is idle and has nothing to tell: its end is written as `Parked` (the fact before the act), then its process ends and its place goes back. The line goes on
    /// in the same conversation when a word is kept (<see cref="Decision.Reopen"/>). A part whose turn runs, or that is not this process's, is left. The gate is held.</summary>
    async Task ParkAsync()
    {
        if (State is not { Running: false, Over: false, Open: { } open } || current is not { Wrote: false } part || part.Id != open.Id) return;
        part.Superseded = true;   // its process is ending: nothing it says after is a turn's end or a limit to act on
        WriteEnd(part, "Parked");
        await part.Run.FinishAsync();
    }

    /// <summary>A line whose supervisor was asked about a stall waits for the holder's turn: its wake is set again at each look and settling (a sooner wake takes the
    /// line's one timer), and once the turn is out with no commit since, root is told. The gate is held.</summary>
    void Stalled()
    {
        if (State is not { Asked: "supervisor", AskedUntil: { } until, Over: false, Waits: null, Running: false }) return;
        if (lines.Clock.Now >= until) Append(new Waits(StallWait));
        else lines.Due(id, until);
    }

    readonly HashSet<string> withdrawn = [];   // the questions this process withdrew

    /// <summary>Withdraws each question the line waits on no more (one answered is left as it is), once in this process; the line's own fact
    /// (a decision, a turn's end, its end) is written before.</summary>
    async Task WithdrawUnwantedAsync()
    {
        foreach (var asked in State.Unwanted)
        {
            lock (withdrawn) if (withdrawn.Contains(asked.Value)) continue;
            await Asks.WithdrawAsync(asked, Life);
            lock (withdrawn) withdrawn.Add(asked.Value);
        }
    }

    /// <summary>The copy's head: a commit beyond the last submitted is the builder's, and goes to Delivery.</summary>
    async Task<bool> SubmitHeadAsync(LineState state)
    {
        if (!CopyHeld()) return false;   // the take's end looks again
        var head = await Options.Copies.HeadOfAsync(copy, Life);
        if (head == (state.Submitted ?? state.Started.Base)) return true;
        await Options.Delivery.LandAsync(Session, new RepoId(state.Started.Repo), head, Life);
        Append(new Submitted(head));
        return true;
    }

    /// <summary>What a turn's end comes to; accounts are read only where a hand-over waits for it.</summary>
    Decision DecideEnd(LineState state) =>
        Decider.Decide(state, Trigger.TurnEnded, state.HandingTo is null ? null : ReachOf(state));

    /// <summary>What accounts say now, read once for one decision: the part's own, its agent's, the role's other agents', and a named agent's.</summary>
    Reach ReachOf(LineState state, AgentId? named = null)
    {
        named ??= state.HandingTo is { } to ? new AgentId(to) : null;   // a hand-over asked for is kept in view wherever the line is placed
        var accounts = Options.Accounts;
        var agent = AgentOf(state);
        var own = new AccountId(state.Parts.LastOrDefault()?.AccountId ?? "");
        var others = new[] { Options.Builder }.Where(a => a != agent);
        return new Reach(own, accounts.PickedFor(Session), accounts.Of(agent), [.. others.Select(a => new Candidate(a, accounts.Of(a)))],
            named is null ? [] : [.. accounts.Of(named).Where(a => named != agent || a.Id != own)]);
    }

    // ---- words ----

    public Task SayAsync(string words, Actor by, Level level, CancellationToken ct) => Keep(state => new Said(state.Words.Count + 1, words, level, by.Id, null), ct, by);

    static LineRefusedException Refused(string reason, string message, params (string Name, string Value)[] args) =>
        new(reason, message, args.ToDictionary(a => a.Name, a => a.Value));

    /// <summary>A queued word, held for the end of the turn and not being said; with a caller, one that is its speaker's or one holding `interrupt`, as raising a word to now is.</summary>
    void Queued(LineState state, int word, Actor? by = null)
    {
        if (state.Queued.FirstOrDefault(w => w.Id == word) is not { } held) throw Refused("gone", "that word is no longer queued");
        if (by is not null && held.By != by.Id) Require(by, Acts.Interrupt);
    }

    /// <summary>Whoever said a queued word, or an actor holding `interrupt`, takes it back; it is never said.</summary>
    public Task WithdrawAsync(int word, Actor by, CancellationToken ct) => WithGate(() => { Queued(State, word, by); Append(new Withdrawn(word)); return Task.CompletedTask; }, ct);

    /// <summary>Whoever said a queued word, or an actor holding `interrupt`, changes what it says.</summary>
    public Task RewordAsync(int word, string words, Actor by, CancellationToken ct) => WithGate(() => { Queued(State, word, by); Append(new Reworded(word, words)); return Task.CompletedTask; }, ct);

    /// <summary>Whether the actor holds the act at this line's repository place, where a rule for it is read.</summary>
    internal bool Holds(Actor by, string act) => Options.Work.Access.Holds(by, act, Options.Seats.PlaceOf(new RepoId(State.Started.Repo)));

    /// <summary>Refuses an actor that does not hold the act: the check of a press, made once where it enters.</summary>
    internal void Require(Actor by, string act)
    {
        if (!Holds(by, act)) throw Refused("permission", $"no permission for {act}", ("act", act));
    }

    /// <summary>A queued word goes now: one fact raises it, under the same gate hold as the decision any word of root's at that level gets.</summary>
    public Task SendNowAsync(int word, Actor by, CancellationToken ct)
    {
        Require(by, Acts.Interrupt);   // a word raised to now interrupts a turn, as a word said at that level does
        return Keep(state => { Queued(state, word); return new Hastened(word); }, ct, by);
    }

    /// <summary>Root's *Finish*: Daoris's words to wrap up, a held word like any other: told at a running turn's end, and a parked line wakes for them. A line whose builder said its ask needs no
    /// commit, idle with its copy unchanged, ends Done with nothing to land instead, decided and written in one hold of the gate.</summary>
    public async Task FinishAsync(Actor by, CancellationToken ct)
    {
        Require(by, Acts.Close);
        if (State.Over) throw Refused("over", "the line is over");
        if (!copyHeld)   // outside the gate: nothing of the line waits behind this act, and it waits for the take alone
        {
            Task taking;
            lock (retakes) taking = retaking;
            await taking.WaitAsync(ct);
            if (!copyHeld) throw Refused("copy", "the line's copy could not be taken again: wait for its next try");
        }
        Part? ending = null;
        var unchanged = false;
        await WithGate(async () =>
        {
            var state = State;
            if (state.Over) throw Refused("over", "the line is over");
            if (state is { Running: false } && (state.SaidDone || ticket is not null && state.Open is null) && await UnchangedAsync(ct))   // nothing to wrap up: the builder said done, or no part runs while the next waits for the machine
            {
                Withdraw();
                Append(new Stopped("Root finished the line with nothing to land.", null, by.Id, by.Id));
                (ending, unchanged) = (current, true);
                return;
            }
            if (state.Finishing) throw Refused("asked", "finishing is asked already");
            Append(new Finishing(state.Words.Count + 1, by.Id));
            if (Decider.Decide(State, Trigger.WordKept) is not Decision.Interrupt and var decision) await Guarded(() => ActAsync(decision));   // a held word like any other: it wakes a parked line
        }, ct);
        if (unchanged) await EndedAsync(ending, ct);
    }

    /// <summary>Root's *Stop the turn*: the running turn is cancelled, nothing is told, and the line waits for their next word.</summary>
    public async Task StopTurnAsync(Actor by, CancellationToken ct)
    {
        Part stopping;
        await gate.WaitAsync(ct);
        try
        {
            if (State is not { Running: true, Over: false, Open: { } open } || current is not { } part || part.Id != open.Id) throw Refused("idle", "no turn runs");
            stopping = Stop(part, by);
        }
        finally { gate.Release(); }
        await EndAsync(stopping);
    }

    /// <summary>The running part's turn is stopped by root: no later fact of it is acted on, and it counts toward no streak.</summary>
    Part Stop(Part part, Actor by)
    {
        part.Superseded = true;
        Append(new TurnStopped(part.Id, by.Id));
        return part;
    }

    /// <summary>A stopped part ends outside the gate, so its own last facts never wait on it; the line's life bounds the wait, not the press that asked.</summary>
    async Task EndAsync(Part part)
    {
        await part.Run.CancelAsync();
        await part.Ended.Task.WaitAsync(Life);
    }

    /// <summary>A word kept (or raised to now) under the gate; then the decision says whether it goes now, waits for the turn's end or stops the turn,
    /// and a stopped turn's word goes on in the same conversation once its part has ended.</summary>
    async Task Keep(Func<LineState, LineFact?> kept, CancellationToken ct, Actor? by = null)
    {
        Part stopping;
        await gate.WaitAsync(ct);
        try
        {
            if (kept(State) is not { } fact) return;
            Append(fact);
            if (State.TransientEnd is not null) lines.Wake(this);   // the word goes with the try its look makes: now, once the five are spent
            var decision = Decider.Decide(State, Trigger.WordKept);
            if (decision is not Decision.Interrupt || current is null) { await Guarded(() => ActAsync(decision)); return; }
            stopping = Stop(current, by ?? lines.Self);   // the actor whose word carries the level that interrupts (a word of the line's own has none)
        }
        finally { gate.Release(); }
        await EndAsync(stopping);
        await WithGate(() => Guarded(() => ActAsync(Decider.Decide(State, Trigger.WordKept))));
    }

    /// <summary>Acts on a decision, the gate held.</summary>
    async Task ActAsync(Decision decision)
    {
        if (decision is Decision.Reopen)
        {
            if (!State.Parked) { await ReopenAsync(); return; }
            await PlaceHeldAsync();   // a parked line goes on through the one place walk
            return;
        }
        if (current is null && (decision is not Decision.Move || State.Open is not null)) return;   // after a restart nothing is told to a part until one is open again; a parked line's hand-over has none to tell
        switch (decision)
        {
            case Decision.Move move:
                await MoveAsync(move);
                break;
            case Decision.Nudge:
                Append(new Said(State.Words.Count + 1, NudgeWords, Level.Ordinary, "lines", NudgeKey));
                await TellAsync((text, root) => SayToAsync(current!, text, root));
                break;
            case Decision.Resume:
                await TellAsync((text, root) => SayToAsync(current!, text, root));
                break;
            case Decision.Ask:   // the landing waits on the builder, the builder on its supervisor: once the holder's turn is out, root is told
                var supervised = await Asks.SupervisorAsync(AskedOfSupervisor, $"stall-{State.Asks.Count(a => a.Kind == "stall")}", Life);
                Append(new Requested("stall", supervised?.Value, supervised is null ? null : lines.Clock.Now + Options.Turn(), supervised?.Request));
                break;
        }
    }

    /// <summary>Says the held words that fit one turn. Each is marked `Sending` before, `Delivered` after saying succeeded; a throw, or a send whose run took nothing (a part that
    /// ended at its open), puts them back to held for the next part or turn. The send is given the text and Daoris's estimate of root's own words in it (the rest is Daoris's).</summary>
    async Task TellAsync(Func<string, long, Task<bool>> send, string? prefix = null)
    {
        var pending = State.Pending;
        var (told, words) = Brief.Told(pending, TurnBudget, Spill("word"), by => Options.Actors.Get(by)?.Called ?? "someone");
        if (words.Count == 0 && prefix is null) return;
        var text = prefix is null ? told : words.Count == 0 ? prefix : prefix + "\n\n" + told;
        var root = pending.Where(w => !LinesOptions.Own(w.By) && words.Contains(w.Id)).Sum(w => PartFigures.Estimate(w.Words));
        foreach (var word in words) Append(new Sending(word));
        bool taken;
        try { taken = await send(text, root); }
        catch
        {
            foreach (var word in words) Append(new Unsent(word));
            throw;
        }
        foreach (var word in words) Append(taken ? new Delivered(word) : new Unsent(word));
    }

    /// <summary>The conversation a stopped turn left goes on, on its own account, told the held words; a part that cannot be opened is a wait its timer retries.</summary>
    async Task ReopenAsync()
    {
        var state = State;
        var last = state.Parts[^1];
        var resume = last.Conversation.Length > 0 ? last.Conversation : null;
        try { await OpenPartAsync("now", () => resume is null ? BriefedPrompt(state) : null, resume, resume is null ? Options.Accounts.PickedFor(Session) : new AccountId(last.AccountId), new AgentId(last.Agent), tell: true); }   // a conversation goes on in the account it lives in
        catch (Exception e) when (e is not OperationCanceledException) { Failed(e); }
    }

    /// <summary>Writes a text too long for the line to a file in the line's folder and says where.</summary>
    Func<string, string> Spill(string kind) => text =>
    {
        var path = Path.Combine(lines.Folder, $"{id}.{kind}-{Guid.NewGuid().ToString("N")[..8]}.txt");
        File.WriteAllText(path, text);
        return path;
    };

    /// <summary>The same where a fact must be written whatever comes of the file (a turn's end, a red): the file that could not be written is no file.</summary>
    string? Spilled(string kind, string text)
    {
        try { return Spill(kind)(text); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---- moves ----

    /// <summary>The part ended with a limit, or its process is gone: where the line goes next is read from the accounts once and decided once;
    /// when nothing is ready the line waits, woken by its timer at the earliest reset, or by a change of an account, to decide again.</summary>
    Task PlaceAsync() => WithGate(PlaceHeldAsync);

    /// <summary>The same, the gate held.</summary>
    async Task PlaceHeldAsync()
    {
        var state = State;
        if (state.Over || state.Open is not null || state.Parts.Count == 0) return;
        if (state.Parked && state.Pending.Count == 0 && state.HandingTo is null) return;   // the word that woke it was taken back: nothing to tell
        var decision = Decider.Decide(state, Trigger.Place, ReachOf(state));
        if (decision is Decision.Move move)
        {
            await MoveAsync(move);
            return;
        }
        if (state.Waits != PlaceWait) Append(new Waits(PlaceWait));
        if (decision is Decision.Later later) lines.Due(id, later.Until);
    }

    /// <summary>A provider failure that passes, read from the part that ended and nothing else: the next try is written with its time, and its timer
    /// makes it. Once the five are spent the line waits on the build supervisor's answer, asked once; root is the exit where nobody supervises.</summary>
    Task TransientAsync() => WithGate(TransientHeldAsync);

    async Task TransientHeldAsync()
    {
        var state = State;
        if (state.Over || state.TransientEnd is not { } end || state.RetryAt is not null) return;
        if (Decider.RetryDelay(state.Tries) is { } delay)
        {
            var at = lines.Clock.Now + delay;   // one reading of the clock: the fact's time and the timer's are the same
            Append(new Retrying(end.Id, state.Tries + 1, at));
            lines.Due(id, at);
        }
        else
        {
            if (state.Waits != "ended:" + EndKind.Transient) Append(new Waits("ended:" + EndKind.Transient));
            if (state.TransientAsk is null)
            {
                var question = await Asks.SupervisorAsync($"The provider kept failing after {state.Tries} tries in the conversation.", $"transient/{end.Id}", Life);   // this episode's own
                Append(new Requested("transient", question?.Value, Request: question?.Request));
            }
            if (State.TransientQuestion is { } asked) _ = Heard(asked);   // its answer wakes the line
        }
    }

    Task<QuestionAnswer>? heard;
    string? heardOf;

    /// <summary>The supervisor's answer to the line's question, waited on once (the gate held); its coming wakes the line.</summary>
    Task<QuestionAnswer> Heard(Asked question)
    {
        if (heardOf == question.Value && heard is not null) return heard;
        heardOf = question.Value;
        heard = Asks.HeardAsync(question, Life);
        _ = heard.ContinueWith(_ => lines.Wake(this), TaskScheduler.Default);   // also where it came already: it is read by the look it wakes
        return heard;
    }

    /// <summary>A part that ended transient, looked at: its try is written if the end's own call did not, and made when its time has come (or, the
    /// five spent, when a word is held); the five spent, the supervisor's answer is recorded in the line's fact: a yes is another round.</summary>
    Task TransientLookAsync() => WithGate(async () =>
    {
        await TransientHeldAsync();
        var state = State;
        if (state.Over || state.TransientEnd is not { } end) return;
        if (state.TransientQuestion is { } question && Heard(question) is { IsCompleted: true } answer)
        {
            Append(new Replied(question.Value, answer.IsCompletedSuccessfully ? answer.Result.Outcome : Outcome.Broken));
            await WithdrawUnwantedAsync();
            await TransientHeldAsync();   // a yes writes the next round's first try
            return;
        }
        if (state.RetryAt is { } due && due > lines.Clock.Now) lines.Due(id, due);   // the bus kept the timer across a restart: this finds it
        if (state.RetryAt is { } at ? at > lines.Clock.Now : state.Pending.Count == 0) return;
        if (state.HandingTo is not null) { await PlaceHeldAsync(); return; }   // a hand-over asked for during the wait goes first, as anywhere the line is placed
        try
        {
            var told = GoOnWords(end.EndedWords);
            var account = new AccountId(end.AccountId);
            var agent = new AgentId(end.Agent);
            if (end.Conversation.Length > 0) await OpenPartAsync("transient", () => told, end.Conversation, account, agent, tell: true);
            else await OpenPartAsync("transient", () => BriefedPrompt(state) + "\n\n" + told, null, Options.Accounts.PickedFor(Session), agent, tell: true);   // no session was ever opened: briefed, as a fresh part is
        }
        catch (Exception e) when (e is not OperationCanceledException) { Failed(e); }
    });

    /// <summary>A conversation another client holds is root's to settle; any other refusal of a resume is a conversation that cannot be had.</summary>
    static bool HeldElsewhere(string? raw) =>
        raw is not null && new[] { "thread_active_writer", "active writer", "elsewhere", "in use" }.Any(w => raw.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>The conversation a part was resumed in is gone: the next part opens briefed, and is told what the lost one was told (the held words it could not take). A fresh
    /// conversation needs no particular account: it pins root's pick, else starts on a ready account of the agent, else on the lost part's own (the back-off its refused resume
    /// left is the conversation's, not the account's; a limit there ends the part as a limit, which the line places).</summary>
    Task RetryBriefedAsync(Part lost) => WithGate(async () =>
    {
        var state = State;
        if (state.Over || state.Open is not null) return;
        var told = lost.Sent;
        if (told.StartsWith(RestartWords, StringComparison.Ordinal) || told.StartsWith(ResetWords, StringComparison.Ordinal) || told.StartsWith(GoOnStart, StringComparison.Ordinal))
            told = told.Contains("\n\n", StringComparison.Ordinal) ? told[(told.IndexOf("\n\n", StringComparison.Ordinal) + 2)..] : "";   // Daoris's own opening words are not the line's
        var agent = AgentOf(state);
        var account = Options.Accounts.PickedFor(Session) ?? (Options.Accounts.Of(agent).Any(a => a.Ready) ? null : new AccountId(state.Parts[^1].AccountId));
        try { await OpenPartAsync("retry", () => BriefedPrompt(state) + (told.Length == 0 ? "" : "\n\nWhat the part before you was told and could not take:\n" + told), null, account, agent, tell: true); }   // what a part that ended at its open kept is told after the brief
        catch (Exception e) when (e is not OperationCanceledException) { Failed(e); }
    });

    /// <summary>Opens the part a move says, the gate held. The turn's end is settled first (its head read and submitted), an idle part is parked, then the new part asks for its place:
    /// the account the decision judged is the account opened. Its own account, ready again, goes on in its own conversation told only why (one
    /// that ended fatally, a resume refused, is not gone on in); anything else is briefed. A part that cannot be opened is a wait its timer retries.</summary>
    async Task MoveAsync(Decision.Move move)
    {
        if (State.Unsettled is { } turn)
        {
            if (!await SubmitHeadAsync(State)) return;
            Append(new Settled(turn));
        }
        try
        {
            await ParkAsync();   // an idle part ends before the next asks for a place: the session never holds one while it asks for another
            var last = State.Parts.Last();
            var goesOn = move.Account.Value == last.AccountId && move.Agent.Value == last.Agent && last.Conversation.Length > 0 && last.Ended != nameof(EndKind.Fatal);
            if (goesOn)
                await OpenPartAsync(move.Why, () => move.Why switch { "restart" => RestartWords, "transient" => GoOnWords(last.EndedWords), "now" or "wake" => null, _ => ResetWords }, last.Conversation, move.Account, move.Agent, tell: true);
            else
                await OpenPartAsync(move.Why, () => BriefedPrompt(State), null, move.Account, move.Agent);
        }
        catch (Exception e) when (e is not OperationCanceledException) { Failed(e); }
    }

    /// <summary>The next part on the named agent, briefed, in the same copy. A turn that runs finishes first; where no account of the agent is
    /// ready the line waits, goes on meanwhile, and the look hands it over when one is. The account a pick named is left only by a caller
    /// holding `operate`, the act the pick is.</summary>
    public async Task HandOverAsync(AgentId agent, Actor by, CancellationToken ct)
    {
        await WithGate(async () =>
    {
        var state = State;
        if (state.Tip is not null) throw Refused("closed", "the session is closed");
        if (state.Stopped is not null) throw Refused("stopped", "the line is stopped");
        if (Options.Agents.Known.All(k => k.Id != agent)) throw Refused("unknown", $"{agent.Value} is not an agent this machine knows", ("agent", agent.Value));
        var reach = ReachOf(state, agent);
        if (reach.Picked is { } pick && reach.Same.Any(a => a.Id == pick) && !Holds(by, Acts.Operate))
            throw Refused("permission", $"no permission for {Acts.Operate}", ("act", Acts.Operate));
        if (reach.Named.Count == 0)
            throw agent == AgentOf(state) ? Refused("same", $"the line is on {agent.Value} and its account already", ("agent", agent.Value)) : Refused("no-account", $"{agent.Value} has no account", ("agent", agent.Value));
        Withdraw();   // the ask was for the agent it leaves: the line's route, looked at once below, asks for the named one
        Append(new Handing(agent.Value));
        if (state.Open is not null || state.StoppedTurn is not null || state.Parked) await HandHeldAsync();
        else if (state.Waits == PlaceWait) await PlaceHeldAsync();   // a line that waits to be placed goes now, not at its timer
    }, ct);
        lines.Wake(this);   // its route once: a first part, a try or a reopen that waited for the machine asks for the named agent
    }

    /// <summary>A hand-over that waits is asked again: it goes ahead when the part is idle and an account of the named agent is ready, else when an
    /// account changes.</summary>
    async Task HandHeldAsync()
    {
        var state = State;
        if (state.HandingTo is null || state.Running) return;
        await ActAsync(Decider.Decide(state, Trigger.HandOver, ReachOf(state)));
    }

    /// <summary>A host that ended took its copies' leases with it: Copies saved and freed the slot, and the branch keeps the commits. The line takes a copy of the branch again, once, at
    /// its resume and outside its gate (a take can wait in the keeper's queue for minutes): until it ends the open paths see the copy unheld and wait the way a ticket waits, and its end
    /// looks again. It returns its copy itself when it is over, as it took it.</summary>
    Task Retake()
    {
        lock (retakes) return retaking.IsCompleted && !copyHeld ? retaking = TakeAgainAsync() : retaking;
    }

    async Task TakeAgainAsync()
    {
        using var stop = retakeStop = CancellationTokenSource.CreateLinkedTokenSource(Life);
        try
        {
            CopyLease? taken = null;
            try { await Options.Copies.HeadOfAsync(copy, stop.Token); }
            catch (CopyRefusedException e) when (e.Reason.Key == CopyRefusedException.NotHeld)
            {
                var started = State.Started;
                taken = await Options.Copies.TakeAsync(new CopyRequest(new RepoId(started.Repo), id, id, id), stop.Token);
            }
            await WithGate(async () =>
            {
                if (State.Over) { if (taken is not null) await Options.Copies.ReturnAsync(taken, CancellationToken.None); return; }   // stopped or closed meanwhile: its end is written before its copy is returned
                if (taken is not null) copy = taken;
                copyHeld = true;
                if (takeFailed) { takeFailed = false; if (State.Waits?.StartsWith("fault:", StringComparison.Ordinal) == true) Append(new Waits("")); }
            });
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { takeFailed = true; Fault(e); return; }   // its timer's look takes it again
        _ = LookAsync(Life);
    }

    /// <summary>Whether the line holds its copy now: where it does not, its take runs (see <see cref="Retake"/>) and nothing here waits for it.</summary>
    bool CopyHeld()
    {
        if (!copyHeld) _ = Retake();
        return copyHeld;
    }

    bool copyHeld = true, takeFailed;
    /// <summary>A line found on disk holds no copy until its take ends; one nothing resumes never does.</summary>
    internal bool Unheld { init => copyHeld = !value; }
    readonly object retakes = new();
    Task retaking = Task.CompletedTask;
    CancellationTokenSource? retakeStop;

    bool copyGone;   // the copy was returned, or found freed, in this process

    /// <summary>Returns the copy the line holds (one a restart freed is already), before anything that can fail at the line's exit: nothing after needs it, and a close that keeps failing
    /// must not hold a slot.</summary>
    async Task ReturnCopyAsync()
    {
        if (copyGone) return;
        try { retakeStop?.Cancel(); } catch (ObjectDisposedException) { }   // a take still waiting ends with the line
        try { await Options.Copies.ReturnAsync(copy, CancellationToken.None); }
        catch (CopyRefusedException) { }   // already returned, or freed with the host that ended
        copyGone = true;
    }

    /// <summary>The line's exit, once its session is closed or declined: the copy is returned if it is not yet, then what Daoris made on the repository is tidied, and the watch of the landing
    /// ends, so an ended session holds no task or channel. A kill between is done by the look.</summary>
    async Task FinishedAsync()
    {
        if (State is not { Over: true, Tidied: false }) return;
        await ReturnCopyAsync();
        await TidyAsync();
        if (State.Tidied) watching?.Cancel();
    }

    internal static TimeSpan Backoff(int failures) => TimeSpan.FromMinutes(failures <= 1 ? 1 : failures == 2 ? 4 : 16);

    /// <summary>After a restart, or when a part could not be opened: what the ended process left of its part is settled and ended (lost where its turn ran or was not yet decided, parked
    /// where it had settled with nothing to tell), and
    /// the line goes on where it can, once the backoff after its last failure is out. After the third failure the supervisor is asked, once.</summary>
    public Task RecoverAsync() => Guarded(() => WithGate(async () =>
    {
        var state = State;
        if (current is { Wrote: false }) return;   // a process of this host holds the part
        if (!state.Over && state.Landing is null && !CopyHeld()) return;   // the take's end looks again
        if (state.Open is { } stale)
        {
            if (state.Unsettled is { } turn && state.Stopped is null) { if (!await SubmitHeadAsync(state)) return; Append(new Settled(turn)); }
            Append(new PartEnded(stale.Id, state.Stopped is not null || state.StoppedTurn == stale.Id ? "Cancelled" : state.Landing is not null || state.Tip is not null ? "Done" : state.Running || state.Unsettled is not null ? "Lost" : "Parked"));   // a settled idle part's process went with the host: it is parked; one whose turn was not decided resumes
            state = State;
            if (!state.Over && state.Landing is null && state.StoppedTurn is null && !state.Parked) Append(new Waits(PlaceWait));   // a turn root stopped waits for their word, a parked line for a word, not a place
        }
        state = State;
        if (state.Over || state.Landing is not null) return;
        if (state.FailedAt is { } failed && lines.Clock.Now < failed + Backoff(state.Failures))
        {
            lines.Due(id, failed + Backoff(state.Failures));
            return;
        }
        if (state.Failures >= 3 && !state.PlaceAsked)
        {
            var placed = await Asks.SupervisorAsync($"The next part of the line could not be opened: {state.FailedWhy}", $"place-{state.Asks.Count(a => a.Kind == "place")}", Life);
            Append(new Requested("place", placed?.Value, Request: placed?.Request));
        }
        if (state.Parts.Count == 0) await OpenFirstHeldAsync();
        else if ((state.Waits == PlaceWait || state.Parked) && state.Open is null) await PlaceHeldAsync();
        else if (state.StoppedTurn is not null && state.Open is null)   // a word that came for a stopped turn goes now, on the agent a hand-over names where one of its accounts is ready
            await ActAsync(state.HandingTo is not null && Decider.Decide(state, Trigger.HandOver, ReachOf(state)) is Decision.Move hand ? hand : Decider.Decide(state, Trigger.WordKept));
    }));

    async Task WithGate(Func<Task> act, CancellationToken? ct = null)
    {
        await gate.WaitAsync(ct ?? Life);
        try { await act(); }
        finally { gate.Release(); }
    }

    // ---- the landing ----

    /// <summary>Watches the landing's facts for the landing's own life: a red's findings become an ordinary word, a landing is recorded and closes the
    /// session, a stop of the landing stops the line. A failure in one fact's handling is a fault, whose timer does it again; nothing ends the loop but the
    /// landing's end.</summary>
    public void Watch()
    {
        watching = CancellationTokenSource.CreateLinkedTokenSource(Life);
        var over = watching.Token;   // the line's end ends the watch
        _ = Task.Run(() => WatchAsync(over));
    }

    CancellationTokenSource? watching;

    async Task WatchAsync(CancellationToken over)
    {
        string? candidate = null, line = null;
        var seen = 0;
        try
        {
            await foreach (var fact in Options.Delivery.Watch(Session, over))
            {
                seen++;
                try
                {
                    switch (fact)
                    {
                        case Land land: line = land.Line; break;
                        case DeliverySubmitted submitted: candidate = submitted.Candidate.Commit; break;
                        case Red red:   // every end of the act for a candidate: a check's on the merge result, a conflict's, a decision's yes
                            var key = $"red:{seen}" + (red.Moved ? ":moved" : "") + (red.Review ? ":review" : "");   // a check the candidate moved: the line's declaration runs it all the same; a review's red is marked, so no name tells it
                            if (State.Words.Any(w => w.Key == key)) break;
                            var rest = red.Findings.Length > FindingsCap ? Spilled("red", red.Findings) : null;   // the builder is told the file, no row shows it
                            var moved = red.Moved ? StoryRows.CheckMoved : "";
                            await Keep(state => state.Words.Any(w => w.Key == key) ? null : new Said(state.Words.Count + 1, $"{red.Requirement}{StoryRows.IsRed}{red.Findings[..Math.Min(FindingsCap, red.Findings.Length)]}{moved}",
                                Level.Ordinary, "delivery", key, red.Requirement, rest, red.Commit.Length == 0 ? null : red.Commit), Life);
                            break;
                        case Landed landed:
                            if (State.Landing is null) Append(new LandedOn(landed.Witness, line!, candidate ?? State.Submitted!, landed.Before));
                            Asks.End();   // the landing is seen: no ask of its builder waits on the slower calls the line makes under its lock
                            await WithdrawUnwantedAsync();   // nor does a say it left open
                            await LandedAsync();
                            break;
                        case DeliveryStopped stopped when !State.Over: await StopAsync(stopped.Reason, Life, lines.Self, stopped.Said); break;
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException) { Fault(e); }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException) { Fault(e); }
    }

    /// <summary>Exits the session on the landed tip, once Copies' proof says the line holds it; then lets the builder's part go.</summary>
    async Task LandedAsync()
    {
        await gate.WaitAsync(Life);
        try
        {
            var state = State;
            if (state.Tip is not null || state.Landing is not { } landing) return;
            Withdraw();
            await EndPartAsync(current);   // the landing is seen: the builder's process goes before its copy does
            await ReturnCopyAsync();
            var proof = await Options.Copies.IsOnAsync(new RepoId(state.Started.Repo), landing.Candidate, landing.Line, Life);
            if (proof.Answer != Landing.Landed) throw new InvalidOperationException($"{landing.Line}@{landing.Tip} is not on the line: {proof.Answer}");
            await Options.Work.ExitAsync(Session, $"{landing.Line}@{landing.Tip}", null, lines.Self, Life);
            if (!state.Changed && await Options.Copies.WorkOfAsync(new RepoId(state.Started.Repo), landing.Tip, landing.Before ?? state.Started.Base, Life) is var work)   // the line before it landed to after
                Append(new LandedFiles(work.Commit, work.Message, [.. work.Files.Select(f => new LandedChange(f.Path, f.Added, f.Removed, f.Binary))]));
            Append(new Closed(landing.Tip));
        }
        finally { gate.Release(); }
        lines.Over();   // the exit and the close are both written: its end reads whole
        await FinishedAsync();
    }

    /// <summary>A line that is over ends its part at once (a turn that runs is stopped, so it takes up nothing more), and every ask of its builder still waiting is
    /// withdrawn and none is put again.</summary>
    async Task EndPartAsync(Part? part)
    {
        Asks.End();
        if (part is { Ended.Task.IsCompleted: false }) await part.Run.CancelAsync();
    }

    /// <summary>Once the line returned its copy, at its landing or its stop: what Daoris made for the line on the repository is removed (Copies' `TidyAsync`: the
    /// proof copy's branch whatever its tip, the line's own where its work is on the line), and the branches that stay are the line's to say. Git's refusal is no fault
    /// (a copy's branch is taken up by the next tidy); any other is, and the look does it again.</summary>
    async Task TidyAsync()
    {
        if (State is not { Over: true, Tidied: false } state) return;
        var on = state.Landing?.Line ?? state.Started.Line;   // as recorded: a declaration since refused holds nothing
        IReadOnlyList<string> kept = [];
        try { kept = await Options.Copies.TidyAsync(new RepoId(state.Started.Repo), on, [id], ["prove/" + id], Life); }
        catch (CopyRefusedException) { }
        Append(new Tidied(kept.Count == 0 ? null : kept));
    }

    /// <summary>Stops the part and its landing (none where it never committed), returns its copy, then declines the session with the reason; `said` is the reason in the catalogue's words, where the landing
    /// or the window gave them.</summary>
    public async Task StopAsync(string reason, CancellationToken ct, Actor by, Daoris.Kernel.Rows.Words? said = null)
    {
        Part? part;
        await gate.WaitAsync(ct);
        try
        {
            var state = State;
            if (state.Stopped is not null || state.Tip is not null) return;
            Withdraw();
            Append(new Stopped(reason, said, Actor: by.Id));
            part = current;
        }
        finally { gate.Release(); }
        await EndedAsync(part, ct);
    }

    /// <summary>A line just stopped or finished unchanged: its part ends, then its landing, copy and session are released (declined, or closed with nothing landed); what
    /// its release could not do, the fault's timer does again.</summary>
    async Task EndedAsync(Part? part, CancellationToken ct)
    {
        await EndPartAsync(part);
        await Guarded(() => ReleaseAsync(ct));
    }

    async Task ReleaseAsync(CancellationToken ct)
    {
        var state = State;
        if (state.Stopped is not { } reason) return;
        if (!state.Released)
        {
            await ReturnCopyAsync();
            await Options.Delivery.StopAsync(Session, reason, ct);
            await Options.Work.ExitAsync(Session, null, state.UnchangedBy is not null ? null : string.IsNullOrWhiteSpace(reason) ? "stopped" : reason, Options.Actors.Get(state.StoppedBy ?? "") ?? lines.Self, ct);
            await WithdrawUnwantedAsync();
            Append(new Released());
            lines.Over();
        }
        await FinishedAsync();
    }

    readonly HashSet<string> hearing = [];   // the `say` questions and `ask_part` parts this process waits on

    /// <summary>Waits on a `say`'s answer or a part's reply once in this process: the call's own fact keeps it, so a restart's look waits on it again.</summary>
    void Hear(string key, Func<Task> heard)
    {
        lock (hearing) if (!hearing.Add(key)) return;
        _ = Guarded(heard);
    }

    /// <summary>The answer to the builder's `say`, whoever answered it (a deadline's is nobody's), told to the builder as an ordinary word that does what
    /// root's card says (a yes goes on, a no waits for the next word), and named in the story by who answered. A line that landed or ended
    /// tells nothing: it withdrew the question.</summary>
    async Task HeardAsync(Asked asked)
    {
        var (question, answer) = (asked.Value, await Asks.HeardAsync(asked, Life));
        var (timedOut, yes) = (answer.Outcome == Daoris.Kernel.Outcome.TimedOut, answer.Outcome == Daoris.Kernel.Outcome.Pass);
        var who = timedOut ? "timeout" : Options.Actors.Get(answer.By)?.Called ?? "someone";   // the one wording's English name; the story line is the catalogue's `lines.story.heard.<who>`
        var key = LineState.HeardKey(who, question);
        var words = (timedOut ? "Nobody answered what you said by the deadline." : $"Your {who} answered {(yes ? "YES" : "NO")} to what you said{(string.IsNullOrWhiteSpace(answer.Words) ? "." : ": " + answer.Words)}")
            + (yes ? "\nGo on with the work." : "\nDo not act on what you said: end your turn and wait for the next word in this line.");
        await Keep(state => state.Over || state.Landing is not null || !state.OpenSays.Contains(asked) ? null : new Said(state.Words.Count + 1, words, Level.Ordinary, "lines", key), Life);
    }

    /// <summary>The reply to the builder's `ask_part`, told as an ordinary word keyed by the part (so told once): the landed reference, or why it was given up. A part not
    /// answered by its term is told once as no answer yet, and its landing, when it comes, is told as the reply.</summary>
    async Task HeardPartAsync(string part)
    {
        var (_, repo, title) = Options.Work.PartsOf(Session).First(p => p.Part.Value == part);
        var asked = $"{repo}: {title}";
        var reply = await Options.Work.ReplyAsync(new SessionId(part), Life);
        while (reply.Outcome == Daoris.Kernel.Outcome.TimedOut)
        {
            var late = $"heard.part-late/{part}";
            await Keep(state => state.Over || state.Words.Any(w => w.Key == late) ? null : new Said(state.Words.Count + 1,
                $"No answer yet from the part you asked for ({asked}): it may still be running, and you will be told when it lands or is given up.", Level.Ordinary, "lines", late), Life);
            reply = await Options.Work.ReplyAsync(new SessionId(part), Life);
        }
        var words = reply.Outcome != Daoris.Kernel.Outcome.Pass ? $"The part you asked for ({asked}) was given up: {reply.Words}"
            : reply.Evidence is { } landed ? $"The part you asked for ({asked}) landed as {landed}.\nGo on with the work."
            : $"The part you asked for ({asked}) finished with nothing to land.\nGo on with the work.";
        await Keep(state => state.Over || state.Landing is not null || state.Words.Any(w => w.Key == LineState.HeardKey("part", part)) ? null : new Said(state.Words.Count + 1, words, Level.Ordinary, "lines", LineState.HeardKey("part", part)), Life);
    }

    /// <summary>The look: finishes what a failure left undone.</summary>
    public Task LookAsync(CancellationToken ct)
    {
        while (true)   // one look runs and one more is asked for: a burst of account changes is not a look each
        {
            var was = Volatile.Read(ref looks);
            if (was == 0 && Interlocked.CompareExchange(ref looks, 1, 0) == 0) return LooksAsync(ct);
            if (was != 0 && Interlocked.CompareExchange(ref looks, 2, was) == was) return Task.CompletedTask;
        }
    }

    async Task LooksAsync(CancellationToken ct)
    {
        do
        {
            Volatile.Write(ref looks, 1);
            opening = false;
            await LookOnceAsync(ct);   // a fault is the look's own (Guarded): nothing but the host's end leaves it early
            await WithGate(() => { if (!opening) Withdraw(); return Task.CompletedTask; });   // a route that opens no part keeps no ask: a granted place goes back
        } while (Interlocked.CompareExchange(ref looks, 0, 1) == 2);
    }

    Task LookOnceAsync(CancellationToken ct) => Guarded(async () =>
    {
        var state = State;
        if (state is { Over: false, Landing: null } && Exited) return;   // its session exited: nothing is done for it
        if (!copyHeld && state is { Over: false, Landing: null }) _ = Retake();   // a take that failed is tried again by the fault's timer
        if (!state.Over) await WithdrawUnwantedAsync();   // one a kill left between the line's fact and its withdrawal
        if (state.Stopped is not null) await ReleaseAsync(ct);
        else if (state.Landing is not null && state.Tip is null) await LandedAsync();
        else if (state.Over) { await FinishedAsync(); return; }
        else if (state.TransientEnd is not null) await TransientLookAsync();
        else if (state.Parts.Count == 0 || state.Open is not null && current is null || state.Waits == PlaceWait || Decider.Decide(state, Trigger.WordKept) is Decision.Reopen)
            await RecoverAsync();   // a part not yet opened, a restart's part, a wait for an account, or a word for a stopped turn: ask again
        else if (state.Unsettled is not null) await SettleAsync();
        else if (state.HandingTo is not null) await WithGate(HandHeldAsync);   // a hand-over that waits for an account
        if (State is not { Over: false, Landing: null }) return;
        foreach (var asked in State.OpenSays) Hear(asked.Value, () => HeardAsync(asked));   // a say asked before a restart: its answer is waited on again
        foreach (var (part, _, _) in Options.Work.PartsOf(Session)) if (!State.Words.Any(w => w.Key == LineState.HeardKey("part", part.Value))) Hear(part.Value, () => HeardPartAsync(part.Value));   // a part asked before a restart: its reply is waited on again
        await WithGate(() => { Stalled(); return Task.CompletedTask; });
    });

    /// <summary>A line found on disk: its landing is watched again (one that is over has nothing more to hear) and it is looked at once (a part this host did not
    /// start, a try or a reset due).</summary>
    public void Resume()
    {
        if (State is { Over: false }) Watch();
        if (State is { Over: false, Landing: null }) _ = Retake();
        _ = LookAsync(Life);
    }

    /// <summary>Lets go of the part still open, as the end of the process would.</summary>
    public void Release()
    {
        if (current is { Ended.Task.IsCompleted: false } part) part.Run.CancelAsync().Wait(TimeSpan.FromSeconds(10));
    }

    /// <summary>Whether the line's session exited in the ledger: no part is opened for it.</summary>
    bool Exited => !Options.Work.Open().Any(o => o.Session == Session);

    /// <summary>A failure the line cannot mend now is a fault, never an exception into a pump.</summary>
    async Task Guarded(Func<Task> act)
    {
        try { await act(); }
        catch (Exception e) when (e is not OperationCanceledException) { Fault(e); }
    }

    /// <summary>A fault is a fact root sees as a wait, and its timer wakes the line 1, 4 and 16 minutes after it, then every 16, counted from the
    /// fault's own fact: the line's look does again what is left undone (a turn's end, a session's close, a stopped line's release).</summary>
    void Fault(Exception e)
    {
        if (Life.IsCancellationRequested) return;   // the host is ending: nothing is written
        Append(new Waits("fault:" + e.Message));
        if (State is { FaultAt: { } at, Faults: var faults }) lines.Due(id, at + Backoff(faults));
    }
}
