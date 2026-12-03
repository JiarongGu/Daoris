using Daoris.Agents;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;

namespace Daoris.Lines;

/// <summary>Lines: one quest's work carried across agent sessions. A fact log each; the builder opens on the run's copy, each turn's commit
/// is submitted to Delivery, a red's findings and every word reach the part at a turn's end, and the quest closes on code's proof.</summary>
public sealed class Lines : IDisposable
{
    internal readonly LinesOptions Options;
    internal readonly IClock Clock;
    internal readonly CancellationTokenSource Life = new();
    internal readonly string Folder;
    readonly LineRows rows;
    readonly object sync = new();
    readonly Dictionary<string, Line> lines = [];
    /// <summary>The bus timer that wakes a line, its subject the line.</summary>
    const string DueKind = "line.due@1";
    readonly Actor? self;
    readonly IDisposable? woken;

    public Lines(LinesOptions options)
    {
        Options = options;
        Clock = options.Clock ?? new SystemClock();
        Folder = Path.Combine(options.State, "lines");
        rows = new LineRows(() => [.. Open().Select(l => { var (facts, state) = l.Folded; return (l.Id, state, facts, l.Allowed, l.Figures); })], new Deeds(this), Clock, options.Actors.Describe, line => options.Work.QuestionsEarlier(line));   // each line folded once a change, not once a refresh
        self = options.Bus is null ? null : options.Actors.Mint(ActorKind.Job, null, false, new ActorScope("lines"));
        Restore();
        // A line's timer wakes it: what it does then runs on its own (opening a part may take a minute). A timer for a line this home does not hold parks its subject.
        woken = options.Bus?.Subscribe(new Subscriber("lines", [DueKind[..DueKind.IndexOf('@')]], (told, _) =>
        {
            Wake(Find(new LineId(told.Subject)));
            return Task.CompletedTask;
        }));
        options.Accounts.Changed += AccountsChanged;
        options.Work.EarlierChanged += EarlierChanged;
    }

    /// <summary>Work's questions moved a line's count of earlier questions: the lines' rows are built again then (outside Work's call), not at the lines' next change.</summary>
    void EarlierChanged() => _ = Task.Run(Changed);

    /// <summary>An account changed: each line that waits to be placed, or to be handed over, is looked at again (outside the writer's call).</summary>
    void AccountsChanged() => _ = Task.Run(() =>
    {
        foreach (var line in Open())
            if (line.State is { Over: false } state && (state.Waits == Line.PlaceWait || state.HandingTo is not null)) Wake(line);
    });

    internal void Wake(Line line) => _ = line.LookAsync(Life.Token);

    /// <summary>The line is looked at again at the time, on the bus's timer (kept across a restart): the line's one, which a sooner one already set
    /// stands for; none without a bus.</summary>
    internal void Due(string line, DateTimeOffset at)
    {
        if (Options.Bus is { } bus && self is not null) bus.Wake(DueKind, line, at, self);
    }

    /// <summary>The lines this home already holds: each is read from its facts, watches its run again, and where its part's process is gone
    /// (this host did not start it) resumes it or opens a briefed part.</summary>
    void Restore()
    {
        if (!Directory.Exists(Folder)) return;
        foreach (var file in Directory.GetFiles(Folder, "*.jsonl"))
        {
            var quest = Path.GetFileNameWithoutExtension(file);
            var log = new FactLog<LineFact>(Folder, quest, Clock);
            if (log.Read().FirstOrDefault().Fact is not Started started) continue;
            var line = new Line(this, quest, new RunId(started.Run), new CopyLease(started.CopyId, new RepoId(started.Repo), started.Branch, started.CopyPath), log);
            lines[quest] = line;
        }
        foreach (var line in lines.Values) line.Resume();
    }

    public IRowSource Rows => rows;

    /// <summary>What the rows' presses do: the owner's own acts on a line, and what the accounts say of a line that waits on one.</summary>
    sealed class Deeds(Lines lines) : ILineDeeds
    {
        public Task SayAsync(string line, string words, Level level, Actor by, CancellationToken ct) => lines.SayAsync(new LineId(line), words, level, by, ct);
        public Task StopAsync(string line, Actor by, CancellationToken ct)
        {
            var found = lines.Find(new LineId(line));
            found.Require(by, Acts.Close);   // it declines the quest with nothing landed
            return by.Kind == ActorKind.Owner ? found.StopAsync("The owner stopped this line.", ct, new Words(LinesWords.StoppedOwner))
                : found.StopAsync($"{by.Role ?? by.Id} stopped this line.", ct, new Words(LinesWords.StoppedBy, new Dictionary<string, string> { ["by"] = by.Role ?? by.Id }));   // worded by who pressed
        }
        public Task HandOverAsync(string line, string agent, Actor by, CancellationToken ct) => lines.HandOverAsync(new LineId(line), new AgentId(agent), by, ct);
        public Task WithdrawAsync(string line, int word, CancellationToken ct) => lines.Find(new LineId(line)).WithdrawAsync(word, ct);
        public Task RewordAsync(string line, int word, string words, CancellationToken ct) => lines.Find(new LineId(line)).RewordAsync(word, words, ct);
        public Task SendNowAsync(string line, int word, Actor by, CancellationToken ct) => lines.Find(new LineId(line)).SendNowAsync(word, by, ct);
        public Task StopTurnAsync(string line, Actor by, CancellationToken ct) => lines.Find(new LineId(line)).StopTurnAsync(by, ct);
        public Task FinishAsync(string line, Actor by, CancellationToken ct) => lines.Find(new LineId(line)).FinishAsync(by, ct);

        /// <summary>Goes on now where an account of the same agent is ready: a hand-over to the agent it is on, which the owner may make over any pick.</summary>
        public Task GoOnAsync(string line, Actor by, CancellationToken ct) =>
            lines.HandOverAsync(new LineId(line), new AgentId(lines.Find(new LineId(line)).State.Parts.Last().Agent), by, ct);

        public LimitView? Limit(string line, LineState state)
        {
            if (!LineRows.AtLimit(state)) return null;
            var last = state.Parts[^1];
            var readings = lines.Options.Accounts.Of(new AgentId(last.Agent));
            var own = readings.FirstOrDefault(a => a.Id.Value == last.AccountId);
            var ready = readings.FirstOrDefault(a => a.Ready && a.Id.Value != last.AccountId);
            return new LimitView(last.Account, own?.ReadyAt, ready is null ? null : lines.Options.AccountName(ready.Id));
        }
    }

    internal void Changed() => rows.Refresh();

    /// <summary>Who a line takes its quest as: a quest Work says this taker holds with no line here is one whose start was cut short.</summary>
    public const string Taker = "lines";

    readonly Dictionary<string, Task<LineId>> starting = [];

    /// <summary>A quest whose line this home holds, or is starting, is that line: a start heard again starts nothing more. One this unit took whose line
    /// never began (a host that ended between) is started now.</summary>
    public Task<LineId> StartAsync(QuestId quest, RepoId repo, CancellationToken ct)
    {
        lock (sync)
        {
            if (lines.ContainsKey(quest.Value)) return Task.FromResult(new LineId(quest.Value));
            if (!starting.TryGetValue(quest.Value, out var begun)) starting[quest.Value] = begun = BeginAsync(quest, repo, Life.Token);   // for the unit's life: a caller's token ends its own wait
            return begun.WaitAsync(ct);
        }
    }

    /// <summary>Starts the line of a quest this unit took (a part a builder asked, or one a host's end cut short), outside the caller, for the unit's life. A start that fails in a way that may pass (IO, a timeout) is
    /// tried again at one, four and sixteen minutes; any other failure, or the last, gives the quest up, so its asker is told.</summary>
    public void StartPart(QuestId part, RepoId repo) => _ = Task.Run(async () =>
    {
        Exception? last = null;
        for (var tries = 1; tries <= 4; tries++)   // the first try, then those at one, four and sixteen minutes
        {
            var at = Clock.Now;
            try { await StartAsync(part, repo, Life.Token); return; }
            catch (OperationCanceledException) when (Life.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                last = e;
                if (e is not (IOException or TimeoutException) || tries == 4) break;   // only a failure that may pass is tried again
                if (!await Paused(at + Line.Backoff(tries))) return;
            }
        }
        for (var tries = 1; last is not null && tries <= 4; tries++)   // the decline is written on the same schedule, each failure logged
        {
            var at = Clock.Now;
            try { await Options.Work.CloseAsync(part, new Closing.Declined($"its line did not start: {last.Message}"), CancellationToken.None); return; }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Options.Log($"quest {part.Value} could not be given up (try {tries}): {e.Message}");
                if (tries == 4 || !await Paused(at + Line.Backoff(tries))) return;
            }
        }
    });

    async Task<bool> Paused(DateTimeOffset until)
    {
        try { await Clock.UntilAsync(until, Life.Token); return true; }
        catch (OperationCanceledException) { return false; }
    }

    async Task<LineId> BeginAsync(QuestId quest, RepoId repo, CancellationToken ct)
    {
        await Task.Yield();   // the caller has put this start in its place before it can end
        try { return await StartNewAsync(quest, repo, ct); }
        finally { lock (sync) starting.Remove(quest.Value); }
    }

    async Task<LineId> StartNewAsync(QuestId quest, RepoId repo, CancellationToken ct)
    {
        var (title, brief, ask) = Options.Work.QuestOf(quest);
        if (!await Options.Work.TakeAsync(quest, Taker, ct)) throw new InvalidOperationException($"{quest.Value} is already taken");
        var run = await Options.Delivery.StartAsync(repo, quest.Value, quest.Value, ct);
        var taken = await TakenAsync(run, ct);
        var copy = new CopyLease(taken.CopyId, repo, quest.Value, taken.CopyPath);
        var line = new Line(this, quest.Value, run, copy, new FactLog<LineFact>(Folder, quest.Value, Clock));
        line.Append(new Started(quest.Value, repo.Value, run.Value, quest.Value, title, brief, ask, await Options.Copies.HeadOfAsync(copy, ct),
            copy.Id, copy.Path, Options.Seats.Of(CastRoles.Builder, repo)?.Agent ?? Options.Builder.Value));   // the builder row covering the repository, else the default
        lock (sync) lines[quest.Value] = line;   // found by a look only once its first fact is written
        line.Watch();
        await line.OpenFirstPartAsync(ct);
        return new LineId(quest.Value);
    }

    /// <summary>A word to the line from <paramref name="by"/>: only an actor holding `interrupt` (root, or by a rule) carries a level, and root's word is recorded as the owner's; any other actor's is recorded under its role (else its id), and is an ordinary word unless it holds `interrupt`.</summary>
    public Task SayAsync(LineId line, string words, Level level, Actor by, CancellationToken ct) =>
        Find(line).SayAsync(words, Speaker(by), by, Find(line).Holds(by, Acts.Interrupt) ? level : Level.Ordinary, ct);

    public Task HandOverAsync(LineId line, AgentId agent, Actor by, CancellationToken ct) => Find(line).HandOverAsync(agent, Speaker(by), ct);

    string Speaker(Actor by) => Options.Work.Access.IsRoot(by) ? LinesOptions.Owner : by.Role ?? by.Id;

    public Task StopAsync(LineId line, string reason, Actor by, CancellationToken ct)
    {
        var found = Find(line);
        found.Require(by, Acts.Close);   // it declines the quest with nothing landed
        return found.StopAsync(reason, ct);
    }

    /// <summary>Ends the parts still open, as the end of the process would.</summary>
    public void Dispose()
    {
        Options.Accounts.Changed -= AccountsChanged;
        Options.Work.EarlierChanged -= EarlierChanged;
        woken?.Dispose();
        Life.Cancel();
        foreach (var line in Open()) line.Release();
    }

    internal IReadOnlyList<LineFact> Facts(LineId line) => Find(line).Facts();

    IReadOnlyList<Line> Open()
    {
        lock (sync) return [.. lines.Values];
    }

    /// <summary>The actors of a line's parts, hand-overs included: who made its work, whose sessions Work's answers to a check or a review keep apart.</summary>
    public IReadOnlyList<string> MakersOf(string line)
    {
        lock (sync) return lines.TryGetValue(line, out var found) ? Makers(found) : [];
    }

    /// <summary>The same for the line that holds a run (a run's id is not its line's: it is derived from its quest's); none for a run no line here holds.</summary>
    public IReadOnlyList<string> MakersOfRun(string run)
    {
        lock (sync) return lines.Values.FirstOrDefault(l => l.RunValue == run) is { } found ? Makers(found) : [];
    }

    static IReadOnlyList<string> Makers(Line line) => [.. line.State.Parts.Select(p => p.Actor).OfType<string>()];

    Line Find(LineId line)
    {
        lock (sync) return lines.TryGetValue(line.Value, out var found) ? found : throw new ArgumentException($"no line {line.Value}", nameof(line));
    }

    /// <summary>The run's first fact is the copy it took.</summary>
    async Task<Taken> TakenAsync(RunId run, CancellationToken ct)
    {
        await foreach (var fact in Options.Delivery.Watch(run, ct))
            if (fact is Taken taken) return taken;
        throw new InvalidOperationException("the run took no copy");
    }
}
