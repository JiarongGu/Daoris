using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Daoris.Agents;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>Where runs keep their facts and how their repositories are found. Leases is the machine's queue (the land lease is one of its kinds).</summary>
public sealed record DeliveryOptions(ICopies Copies, Func<RepoId, string> Locate, string State, Leases Leases, IClock? Clock = null)
{
    /// <summary>Starts the gates; null keeps one under State.</summary>
    public HeldProcesses? Held { get; init; }
    /// <summary>Starts readers; null leaves a declared reader with no answerer.</summary>
    public IAgents? Agents { get; init; }
    public IAnswerers Answerers { get; init; } = new NobodyAnswers();
    /// <summary>Who the `reader` role is cast to: a reader asked of the agent the cast row names carries that row's model and effort.</summary>
    public ICasting Casting { get; init; } = new NobodyCasts();
    /// <summary>How many gates marked heavy run at once on this machine.</summary>
    public int HeavyPlaces { get; init; } = 2;
    /// <summary>What one declared minute lasts when a deadline is enforced.</summary>
    public TimeSpan Minute { get; init; } = TimeSpan.FromMinutes(1);
    /// <summary>The family of the agent that builds a run's work, which its reader must not share; null when not known.</summary>
    public Func<RunId, string?> BuilderFamily { get; init; } = _ => null;
    public Func<AgentId, string> FamilyOf { get; init; } = Families.Of;
    /// <summary>The accounts an agent may read under, in the order to try them; none listed means the fleet chooses.</summary>
    public Func<AgentId, IReadOnlyList<AccountId>> AccountsOf { get; init; } = _ => [];
}

static class Families
{
    public static string Of(AgentId agent) => agent == AgentId.ClaudeCode ? "anthropic" : agent == AgentId.CodexAcp ? "openai" : agent.Value;
}

/// <summary>Runs, one fact log each (nothing else is stored). Code acts at a look: it lands a candidate whose requirements all pass,
/// under the line's land lease, and returns the copy of a run that landed or stopped; where it cannot, it writes why.</summary>
public sealed partial class Delivery : IDelivery
{
    static readonly TimeSpan Finished = TimeSpan.FromDays(1);

    readonly DeliveryOptions options;
    readonly IClock clock;
    readonly HeldProcesses held;
    readonly string folder;
    readonly DeliveryRows rows;
    readonly object sync = new();
    readonly Dictionary<string, FactLog<RunFact>> logs = [];
    readonly Dictionary<string, CancellationTokenSource> stops = [];   // what ends the gate or reader a look is running for a run
    readonly HashSet<string> acting = [];   // runs a look is carrying out now: a second look leaves them be
    readonly Dictionary<string, List<Channel<(long Seq, RunFact Fact)>>> watchers = [];

    public Delivery(DeliveryOptions options)
    {
        this.options = options;
        clock = options.Clock ?? new SystemClock();
        held = options.Held ?? new HeldProcesses(Path.Combine(options.State, "processes"), clock);
        folder = Path.Combine(options.State, "runs");
        rows = new DeliveryRows(BuildRows, (id, ct) => StopAsync(new RunId(id), "stopped from the window", ct), clock);
    }

    public IRowSource Rows => rows;

    public async Task<RunId> StartAsync(RepoId repo, string quest, string branch, CancellationToken ct)
    {
        var declaration = Declaration.At(options.Locate(repo));
        var id = new RunId("run-" + Guid.NewGuid().ToString("N")[..12]);
        var copy = await options.Copies.TakeAsync(new CopyRequest(repo, branch, declaration.Line, id.Value), ct);
        Append(id.Value, new Taken(repo.Value, quest, branch, declaration.Line, copy.Id, copy.Path));
        return id;
    }

    public async Task SubmitAsync(RunId run, string commit, CancellationToken ct)
    {
        var state = Fold(run.Value);
        if (state.Stopped is not null || state.Landed is not null) throw new InvalidOperationException("the run has ended");
        var (candidate, paths) = await Task.Run(() => Candidates.Describe(options.Locate(new RepoId(state.Taken.Repo)), state.Taken.Line, commit), ct);
        if (state.Candidate?.Commit != candidate.Commit) Append(run.Value, new Submitted(candidate, paths));
    }

    public async Task StopAsync(RunId run, string reason, CancellationToken ct)
    {
        var state = Fold(run.Value);
        if (state.Stopped is null && state.Landed is null) Append(run.Value, new Stopped(reason));
        lock (sync) { if (stops.TryGetValue(run.Value, out var running)) running.Cancel(); }   // ends the gate's process tree, or the reader
        while (true)   // a look in flight returns the copies itself, once what it runs has ended
        {
            lock (sync) { if (!acting.Contains(run.Value)) break; }
            await Task.Delay(20, ct);
        }
        await ActAsync(run.Value, ct);
    }

    public Waiting Judge(RunId run) => Judgement.Of(Fold(run.Value), Requirements(Fold(run.Value)));

    public async IAsyncEnumerable<RunFact> Watch(RunId run, [EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<(long Seq, RunFact Fact)>();
        lock (sync) (watchers.TryGetValue(run.Value, out var list) ? list : watchers[run.Value] = []).Add(channel);
        try
        {
            var seen = 0L;
            foreach (var (seq, _, fact) in Log(run.Value).Read()) { seen = seq; yield return fact; }
            await foreach (var (seq, fact) in channel.Reader.ReadAllAsync(ct))
                if (seq > seen) yield return fact;
        }
        finally { lock (sync) watchers[run.Value].Remove(channel); }
    }

    public async Task LookAsync(CancellationToken ct)
    {
        await Task.WhenAll(RunIds().Select(id => ActAsync(id, ct)));
        rows.Refresh();
    }

    // ---- acts ----

    async Task ActAsync(string id, CancellationToken ct)
    {
        lock (sync) { if (!acting.Add(id)) return; }
        var step = Step.Land;
        try
        {
            var state = Fold(id);
            if (state.Freed) return;
            if (state.Stopped is null && state.Landed is null && state.Candidate is not null)
            {
                step = Step.Prove;
                using var stop = new CancellationTokenSource();   // one for the whole act, the landing included: a stop reaches the gates on a merge too
                lock (sync) stops[id] = stop;
                try
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, stop.Token);
                    await ProveAsync(id, linked.Token);
                    state = Fold(id);
                    step = Step.Land;
                    if (state.Stopped is null && Judgement.Of(state, Requirements(state)).Step == Step.Land) await LandAsync(id, state, linked.Token);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested && !ct.IsCancellationRequested) { }   // stopped: Return follows
                finally { lock (sync) stops.Remove(id); }
            }
            state = Fold(id);
            if (state.Landed is null && state.Stopped is null) return;
            step = state.Stopped is null ? Step.Return : Step.Stopped;
            await ReturnAsync(id, state, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Block(id, new Blocked(step, e is CopyRefusedException ? "git" : "fault", e.Message, []));
        }
        finally
        {
            lock (sync) acting.Remove(id);
            rows.Refresh();
        }
    }

    async Task ReturnAsync(string id, RunState run, CancellationToken ct)
    {
        var copy = new CopyLease(run.Taken.CopyId, new RepoId(run.Taken.Repo), run.Taken.Branch, run.Taken.CopyPath);
        try { await options.Copies.ReturnAsync(copy, ct); }
        catch (CopyRefusedException e) when (e.Reason.Key == CopyRefusedException.NotHeld) { }   // freed before a restart cut the fact short
        Append(id, new Returned());
    }

    /// <summary>The land lease's kind for a line, the repository and the line told apart. It names a file in the lease store, so each part
    /// is escaped to characters a file name may hold on every system (a `:` is not one on Windows) and its dots, which separate.</summary>
    static string LandKind(string repo, string line) => $"land.{Escape(repo)}.{Escape(line)}";

    static string Escape(string part) => Uri.EscapeDataString(part).Replace(".", "%2E");

    /// <summary>Writes why code could not act, once per reason: the wait began at the first.</summary>
    void Block(string id, Blocked why)
    {
        if (Fold(id).Block is { } now && now.Step == why.Step && now.On == why.On && now.Why == why.Why && now.Paths.SequenceEqual(why.Paths)) return;
        Append(id, why);
    }

    // ---- the facts ----

    FactLog<RunFact> Log(string id)
    {
        lock (sync) return logs.TryGetValue(id, out var log) ? log : logs[id] = new FactLog<RunFact>(folder, id, clock);
    }

    RunState Fold(string id) => RunState.Of(Log(id).Read().Select(e => (e.At, e.Fact)));

    IEnumerable<string> RunIds() =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, "*.jsonl").Select(f => Path.GetFileNameWithoutExtension(f)) : [];

    void Append(string id, RunFact fact)
    {
        var seq = Log(id).Append(fact);
        lock (sync)
            if (watchers.TryGetValue(id, out var list))
                foreach (var channel in list) channel.Writer.TryWrite((seq, fact));
        rows.Refresh();
    }

    /// <summary>What a candidate must pass: the declared gates, the reader, and the owner's look where the risk policy makes this landing theirs.</summary>
    IReadOnlyList<string> Requirements(RunState run)
    {
        var declared = Declaration.At(options.Locate(new RepoId(run.Taken.Repo))).Requirements;
        return run.Candidate is not null && options.Answerers.NeedsOwner(new RepoId(run.Taken.Repo), run.Taken.Line, run.Paths) ? [.. declared, "owner"] : declared;
    }

    const int TailBytes = 16 * 1024;

    /// <summary>What a gate gave, the end of the output kept in the run's folder, as a text that scrolls inside its own box; none for a requirement no gate answered.</summary>
    Row? GateOutput(string run, Row requirement, string quest)
    {
        var name = requirement.Id[(run.Length + 1)..];
        var keep = Path.Combine(folder, run);
        if (!Directory.Exists(keep) || new DirectoryInfo(keep).EnumerateFiles($"{Uri.EscapeDataString(name)}.*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() is not { } log) return null;
        string[] tail;
        using (var stream = new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            // Only the end of the log is read: a gate that wrote a great deal costs one block, not its whole output, on every refresh.
            var from = Math.Max(0, stream.Length - TailBytes);
            stream.Seek(from, SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            var text = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            if (from > 0 && text.Count > 0) text.RemoveAt(0);   // the first is likely cut mid-line
            while (text.Count > 0 && text[^1].Length == 0) text.RemoveAt(text.Count - 1);
            tail = [.. text.TakeLast(FindingLines)];
        }
        return new Row($"{requirement.Id}/output", "output", 0, Text.Written(string.Join('\n', tail)), null, RowState.Idle, null, null, null, [], new Evidence("read", log.LastWriteTimeUtc, null), [], Shape.Well, quest);
    }

    IReadOnlyList<Row> BuildRows()
    {
        var built = new List<Row>();
        foreach (var id in RunIds())
        {
            RunState run;
            try { run = Fold(id); }
            catch (InvalidOperationException) { continue; }   // a log with no copy taken is not a run
            if (run.Freed && clock.Now - run.FreedAt > Finished) continue;
            var place = options.Leases.Of(LandKind(run.Taken.Repo, run.Taken.Line)).FirstOrDefault(v => v.Holder == id)?.Place ?? 0;
            var requirements = Requirements(run);
            var children = DeliveryRows.Requirements(id, run, requirements);
            var outputs = children.Select(c => (c, Output: GateOutput(id, c, run.Taken.Quest))).ToList();
            children = [.. outputs.Select(o => o.Output is null ? o.c : o.c with { Children = [o.Output.Id] })];
            built.Add(DeliveryRows.Describe(id, run, Judgement.Of(run, requirements), place, children));
            built.AddRange(children);
            built.AddRange(outputs.Select(o => o.Output).OfType<Row>());
            built.AddRange(DeliveryRows.Actors(id, run, requirements));
        }
        return built;
    }
}
