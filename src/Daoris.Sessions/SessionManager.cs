using Daoris.Drivers;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;

namespace Daoris.Sessions;

/// <summary>How a session ended (<see cref="SessionManager.EndOf"/>): its kind (landed, finished, stopped, refused, given-up, failed), where it landed (the line and the full tip), what stopped it or failed it, and what the builder last said.</summary>
public sealed record SessionEnd(string Kind, string? Line = null, string? Tip = null, Text? Cause = null, string? Closing = null);

/// <summary>SessionManager: one session's work carried across agent sessions. A fact log each; the builder opens on the session's copy, each turn's commit
/// is submitted to Delivery, a red's findings and every word reach the part at a turn's end, and the session closes on code's proof.</summary>
public sealed class SessionManager : IDisposable
{
    internal readonly SessionManagerOptions Options;
    internal readonly TimeProvider Clock;
    internal readonly CancellationTokenSource Life = new();
    internal readonly string Folder;
    readonly SessionRows rows;
    readonly object sync = new();
    readonly Dictionary<string, Session> lines = [];
    /// <summary>The bus timer that wakes a line, its subject the line.</summary>
    const string DueKind = "line.due@1";
    static readonly TimeSpan ReleaseBound = TimeSpan.FromSeconds(10);   // what the host waits for every open part to let go, in all
    internal readonly Actor Self;   // SessionManager' own: its acts on a session (its timer, a landing's exit) are by it
    readonly IDisposable? woken;

    public SessionManager(SessionManagerOptions options)
    {
        Options = options;
        Clock = options.Clock ?? TimeProvider.System;
        Folder = Path.Combine(options.State, "sessions");
        rows = new SessionRows(() => [.. Open().Select(l => { var (facts, state) = l.Folded; return (l.Id, l.Opened.Title, state, facts, l.Allowed, l.Figures, l.Machine, l.AskedOf); })], new Deeds(this), Clock, options.Actors.Describe, StandingRules, line => options.Work.QuestionsEarlier(line));   // each line folded once a change, not once a refresh
        Self = options.Actors.Mint(ActorKind.Job, null, new ActorScope("lines"));
        Restore();
        // A line's timer wakes it: what it does then runs on its own (opening a part may take a minute). A timer for a line this home does not hold stalls its subject.
        woken = options.Bus?.Subscribe(new Subscriber("lines", [DueKind[..DueKind.IndexOf('@')]], (told, _) =>
        {
            Wake(Find(new SessionId(told.Subject)));
            return Task.CompletedTask;
        }));
        options.Accounts.Changed += AccountsChanged;
        options.Work.EarlierChanged += EarlierChanged;
        options.Work.Access.Changed += RulesChanged;
        options.Scheduler.Changed += MachineChanged;
    }

    /// <summary>The ids of the rules that stand now, which a call's *See the rule* needs; built each time the rows are.</summary>
    IReadOnlySet<string> StandingRules() => Options.Work.Access.Standing().Rules.Select(Daoris.Access.Gate.IdOf).ToHashSet();

    /// <summary>Work's questions moved a line's count of earlier questions: the lines' rows are built again then (outside Work's call), not at the lines' next change.</summary>
    void EarlierChanged() => _ = Task.Run(Changed);

    /// <summary>A rule was made, changed or removed: the calls that link to it are built again, so a link stands only while its rule does.</summary>
    void RulesChanged() => _ = Task.Run(Changed);

    /// <summary>The scheduler moved (outside its call): each line whose ask it granted is looked at again, and where a line asks, the rows are built again for its live reason.</summary>
    void MachineChanged() => _ = Task.Run(() =>
    {
        var asking = false;
        foreach (var line in Open()) { if (line.Granted) Wake(line); asking |= line.Machine is not null; }
        if (asking) Changed();
    });

    /// <summary>An account changed: each line that waits to be placed, to be handed over, or for the machine (judged on the accounts as they were) is looked at again (outside the writer's call).</summary>
    void AccountsChanged() => _ = Task.Run(() =>
    {
        foreach (var line in Open())
            if (line.State is { Over: false } state && (state.Waits == Session.PlaceWait || state.HandingTo is not null || line.Machine is not null)) Wake(line);
    });

    internal void Wake(Session line) => _ = line.LookAsync(Life.Token);

    /// <summary>The line is looked at again at the time, on the bus's timer (kept across a restart): the line's one, which a sooner one already set
    /// stands for; none without a bus.</summary>
    internal void Due(string line, DateTimeOffset at)
    {
        if (Options.Bus is { } bus) bus.Wake(DueKind, line, at, Self);
    }

    /// <summary>The lines this home already holds: each is read from its facts. Where its session is still open in the ledger it watches its landing again, and where its
    /// part's process is gone (this host did not start it) resumes it or opens a briefed part where its turn was running or not yet decided, and leaves it parked where it had settled; a line whose session exited, and has neither landed nor ended, is held and does nothing (a look of it, by timer or account, opens nothing).</summary>
    void Restore()
    {
        if (!Directory.Exists(Folder)) return;
        var (open, known) = (Options.Work.Open().Select(o => o.Session.Value).ToHashSet(), Options.Work.WordsOfSessions());
        foreach (var file in Directory.GetFiles(Folder, "*.jsonl"))
        {
            var session = Path.GetFileNameWithoutExtension(file);
            var log = new FactLog<SessionFact>(Folder, session, Clock);
            if (log.Read().FirstOrDefault().Fact is not Started started || started.Standing) continue;   // a standing line is stood again by its owner (StandAsync), with the arguments only the owner holds
            if (!known.TryGetValue(session, out var words)) continue;   // a log whose session the ledger does not hold has nothing to carry on
            lines[session] = new Session(this, session, words, SessionKind.Builder(this, session, words, new CopyLease(started.CopyId, new RepoId(started.Repo), session, started.CopyPath)), log) { Unheld = true };
        }
        foreach (var line in lines.Values.Where(l => open.Contains(l.Id) || l.State.Over || l.State.Landing is not null)) line.Resume();   // an over or landed line still closes and tidies what a kill left
    }

    public IRowSource Rows => rows;

    /// <summary>What the rows' presses do: root's own acts on a line, and what the accounts say of a line that waits on one.</summary>
    sealed class Deeds(SessionManager lines) : ISessionDeeds
    {
        public Task SayAsync(string line, string words, Level level, Actor by, CancellationToken ct, string? place = null) => lines.SayAsync(new SessionId(line), words, level, by, ct, place);
        public Task StopAsync(string line, Actor by, CancellationToken ct) => lines.StopAsync(new SessionId(line), null, by, ct);
        public Task HandOverAsync(string line, string agent, Actor by, CancellationToken ct) => lines.HandOverAsync(new SessionId(line), new AgentId(agent), by, ct);
        public Task WithdrawAsync(string line, int word, Actor by, CancellationToken ct) => lines.Find(new SessionId(line)).WithdrawAsync(word, by, ct);
        public Task RewordAsync(string line, int word, string words, Actor by, CancellationToken ct) => lines.Find(new SessionId(line)).RewordAsync(word, words, by, ct);
        public Task SendNowAsync(string line, int word, Actor by, CancellationToken ct) => lines.Find(new SessionId(line)).SendNowAsync(word, by, ct);
        public Task StopTurnAsync(string line, Actor by, CancellationToken ct) => lines.Find(new SessionId(line)).StopTurnAsync(by, ct);
        public Task FinishAsync(string line, Actor by, CancellationToken ct) => lines.Find(new SessionId(line)).Delivered.FinishAsync(by, ct);

        /// <summary>Goes on now where an account of the same agent is ready: a hand-over to the agent it is on, which root may make over any pick.</summary>
        public Task GoOnAsync(string line, Actor by, CancellationToken ct) =>
            lines.HandOverAsync(new SessionId(line), new AgentId(lines.Find(new SessionId(line)).State.Parts.Last().Agent), by, ct);

        public IReadOnlyList<string> ReadyAgents() =>
            [.. lines.Options.Agents.Known.Select(k => k.Id.Value).Where(agent => lines.Options.Accounts.Of(new AgentId(agent)).Any(a => a.Ready))];

        public LimitView? Limit(string line, SessionState state)
        {
            if (!SessionRows.AtLimit(state)) return null;
            var last = state.Parts[^1];
            var readings = lines.Options.Accounts.Of(new AgentId(last.Agent));
            var own = readings.FirstOrDefault(a => a.Id.Value == last.AccountId);
            var ready = readings.FirstOrDefault(a => a.Ready && a.Id.Value != last.AccountId);
            return new LimitView(last.Account, own?.ReadyAt, ready is null ? null : lines.Options.AccountTag(ready.Id));
        }
    }

    /// <summary>Raised after each change of a line (the rows are built again first): what is wired to it reads a line's state, cheaply, and does nothing long inside the call.</summary>
    public event Action? Moved;

    internal void Changed() { rows.Refresh(); Moved?.Invoke(); }


    readonly Dictionary<string, Task<SessionId>> starting = [];

    /// <summary>A session whose line this home holds, or is starting, is that line: a start heard again starts nothing more. One opened and not exited whose line
    /// never began (a host that ended between) is started now; one that exited is refused.</summary>
    public Task<SessionId> StartAsync(SessionId session, RepoId repo, CancellationToken ct)
    {
        lock (sync)
        {
            if (lines.ContainsKey(session.Value)) return Task.FromResult(new SessionId(session.Value));
            if (!starting.TryGetValue(session.Value, out var begun)) starting[session.Value] = begun = BeginAsync(session, repo, Life.Token);   // for the unit's life: a caller's token ends its own wait
            return begun.WaitAsync(ct);
        }
    }

    /// <summary>Starts the line of a session opened (a part a builder asked, or one a host's end cut short), outside the caller, for the unit's life. A start that fails in a way that may pass (IO, a timeout) is
    /// tried again at one, four and sixteen minutes; any other failure, or the last, gives the session up, so its asker is told. A first part that cannot open (no account is ready) is no failed start:
    /// the line holds and its own timer is the one retry.</summary>
    public Task StartPart(SessionId part, RepoId repo) => Task.Run(async () =>
    {
        Exception? last = null;
        for (var tries = 1; tries <= 4; tries++)   // the first try, then those at one, four and sixteen minutes
        {
            var at = Clock.GetUtcNow();
            try { await StartAsync(part, repo, Life.Token); return; }
            catch (OperationCanceledException) when (Life.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                if (!Options.Work.Open().Any(o => o.Session == part)) return;   // it exited: nothing to start, nothing to give up
                last = e;
                if (e is not (IOException or TimeoutException) || tries == 4) break;   // only a failure that may pass is tried again
                if (!await Paused(at + Session.Backoff(tries))) return;
            }
        }
        for (var tries = 1; last is not null && tries <= 4; tries++)   // the decline is written on the same schedule, each failure logged
        {
            var at = Clock.GetUtcNow();
            try { await Options.Work.ExitAsync(part, null, $"its line did not start: {last.Message}", Self, CancellationToken.None); return; }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Options.Log($"session {part.Value} could not be given up (try {tries}): {e.Message}");
                if (tries == 4 || !await Paused(at + Session.Backoff(tries))) return;
            }
        }
    });

    async Task<bool> Paused(DateTimeOffset until)
    {
        try { await Clock.UntilAsync(until, Life.Token); return true; }
        catch (OperationCanceledException) { return false; }
    }

    async Task<SessionId> BeginAsync(SessionId session, RepoId repo, CancellationToken ct)
    {
        await Task.Yield();   // the caller has put this start in its place before it can end
        try { return await StartNewAsync(session, repo, ct); }
        finally { lock (sync) starting.Remove(session.Value); }
    }

    async Task<SessionId> StartNewAsync(SessionId session, RepoId repo, CancellationToken ct)
    {
        if (!Options.Work.WordsOfSessions().TryGetValue(session.Value, out var words) || !Options.Work.Open().Any(o => o.Session == session)) throw new InvalidOperationException($"{session.Value} has exited: it is not started");
        var declared = Options.Delivery.LineOf(repo);
        var copy = await Options.Copies.TakeAsync(new CopyRequest(repo, session.Value, declared, session.Value), ct);   // the session's own copy: holder and branch are its id; a start heard again finds it held
        var line = new Session(this, session.Value, words, SessionKind.Builder(this, session.Value, words, copy), new FactLog<SessionFact>(Folder, session.Value, Clock));
        line.Append(new Started(repo.Value, await Options.Copies.HeadOfAsync(copy, ct),
            copy.Id, copy.Path, Options.Seats.Of(CastRoles.Builder, repo)?.Agent ?? Options.Builder.Value, declared));   // the builder row covering the repository, else the default
        lock (sync) lines[session.Value] = line;   // found by a look only once its first fact is written
        line.Delivered.Watch();
        await line.OpenFirstPartAsync(ct);
        return new SessionId(session.Value);
    }

    /// <summary>Stands a conversation that has no delivery: new, it writes its first fact and opens no part (its first word opens it, briefed: no turn is spent before anyone speaks); found in its log (a restart), it resumes where it was. A line stood already is that line.
    /// The owner gives the arguments each start (the line keeps none), so the line has no ledger session and no copy, and nothing in the ledger names it.</summary>
    public Task<SessionId> StandAsync(StandingSession spec, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var line = new Session(this, spec.Id, new Daoris.Work.SessionWords(spec.Title, "", ""), SessionKind.Of(spec, Options), new FactLog<SessionFact>(Folder, spec.Id, Clock));
        try
        {
            lock (sync)   // one stand of an id writes its first fact
            {
                if (lines.ContainsKey(spec.Id)) return Task.FromResult(new SessionId(spec.Id));
                var facts = line.Facts();
                if (facts.Count > 0 && facts[0] is not Started { Standing: true }) throw new InvalidOperationException($"{spec.Id} is not a standing line's log");
                lines[spec.Id] = line;   // held before its first fact: what reads the rows may fail, and the line is still there
                if (facts.Count == 0) line.Append(new Started("", "", "", "", Options.MachineSeat(spec.Role)?.Agent ?? Options.Builder.Value, "", Standing: true));
                else line.Resume();
            }
            return Task.FromResult(new SessionId(spec.Id));
        }
        catch (Exception e) when (e is not OperationCanceledException) { return Task.FromException<SessionId>(e); }   // a failure is the task's, as an opening one was: the host starts and says why
    }

    /// <summary>A word to the line from <paramref name="by"/>: only an actor holding `interrupt` (root, or by a rule) carries a level, and root's word is recorded as root's; any other actor's is recorded under its role (else its id), and is an ordinary word unless it holds `interrupt`.</summary>
    public Task SayAsync(SessionId line, string words, Level level, Actor by, CancellationToken ct, string? place = null) =>
        Find(line).SayAsync(words, by, Find(line).Holds(by, Acts.Interrupt) ? level : Level.Ordinary, ct, place);

    /// <summary>Tells the line a word of Daoris's own under <paramref name="key"/>, once: a key told already tells nothing, so a note read again is no second note. A parked line wakes to it.</summary>
    public Task TellAsync(SessionId line, string key, string words, CancellationToken ct) => Find(line).TellAsync(key, words, ct);

    /// <summary>The newest word root (or anyone but Daoris itself) put to the line, with its number; none before one, and none for a line not held.</summary>
    public (int Word, string Words)? LastWord(SessionId line)
    {
        Session? found;
        lock (sync) lines.TryGetValue(line.Value, out found);
        return found?.LastWord();
    }

    /// <summary>Whether this home has a log for the line: a standing line stood before is not new.</summary>
    public bool Knows(string id) => new FactLog<SessionFact>(Folder, id, Clock).Exists;

    public Task HandOverAsync(SessionId line, AgentId agent, Actor by, CancellationToken ct) => Find(line).HandOverAsync(agent, by, ct);

    /// <summary>Stops the line, which declines its session with nothing landed; <paramref name="reason"/> as the presser gave it, else worded by who pressed.</summary>
    public Task StopAsync(SessionId line, string? reason, Actor by, CancellationToken ct)
    {
        var found = Find(line);
        found.Require(by, Acts.Close);
        if (reason is not null) return found.Delivered.StopAsync(reason, ct, by);
        return found.Delivered.StopAsync($"{by.Called} stopped this line.", ct, by,
            new Words(SessionManagerWords.StoppedBy, null, new Dictionary<string, Words> { ["by"] = Options.Actors.Describe(by.Id) }));
    }

    /// <summary>How a session ended, once the ledger holds its exit, and null before: landed (its line and tip), finished with nothing to land, stopped by root, refused at its landing (Delivery stopped it),
    /// given up (another actor stopped it, with a reason) or failed (its line never started), with the cause and the builder's last words.</summary>
    public SessionEnd? EndOf(SessionId session)
    {
        var (exited, landed, reason) = Options.Work.ExitOf(session);
        if (!exited) return null;
        Session? line;
        lock (sync) lines.TryGetValue(session.Value, out line);
        var closing = line?.Closing();
        if (landed is not null) return new SessionEnd("landed", landed[..landed.IndexOf('@')], landed[(landed.IndexOf('@') + 1)..], null, closing);
        if (reason is null) return new SessionEnd("finished", null, null, null, closing);
        if (line?.Facts().OfType<Stopped>().LastOrDefault() is not { } stop) return new SessionEnd("failed", null, null, Text.Written(reason), closing);
        var cause = stop.Said is { } said ? new Text(said, null) : Text.Written(stop.Reason);
        var by = Options.Actors.Get(stop.Actor ?? "");   // SessionManager is told apart by what it is: its own actor is minted again at each start, so a stop an earlier start wrote is not `Self`
        var kind = by?.Kind == ActorKind.Root ? "stopped" : by is { Kind: ActorKind.Job, Role: "lines" } ? "refused" : "given-up";
        return new SessionEnd(kind, null, null, cause, closing);
    }

    /// <summary>Ends the parts still open, as the end of the process would.</summary>
    public void Dispose()
    {
        Options.Accounts.Changed -= AccountsChanged;
        Options.Work.EarlierChanged -= EarlierChanged;
        Options.Work.Access.Changed -= RulesChanged;
        Options.Scheduler.Changed -= MachineChanged;
        woken?.Dispose();
        Life.Cancel();
        try { Task.WaitAll([.. Open().Select(line => line.Release())], ReleaseBound); }
        catch (AggregateException) { }   // a part that failed to let go is let go by the process's end: the host's stop goes on   // together under one bound, as the host stops: a cancel that drains its record is never waited for part by part
    }

    internal IReadOnlyList<SessionFact> Facts(SessionId line) => Find(line).Facts();

    IReadOnlyList<Session> Open()
    {
        lock (sync) return [.. lines.Values];
    }

    Session Find(SessionId line)
    {
        lock (sync) return lines.TryGetValue(line.Value, out var found) ? found : throw new ArgumentException($"no line {line.Value}", nameof(line));
    }
}
