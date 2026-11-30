using Daoris.Agents;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;

namespace Daoris.Lines;

/// <summary>Lines: one quest's work carried across agent sessions. A fact log each; the builder opens on the run's copy, each turn's commit
/// is submitted to Delivery, a red's findings and every word reach the part at a turn's end, and the quest closes on code's proof.</summary>
public sealed class Lines : ILines, IDisposable
{
    internal readonly LinesOptions Options;
    internal readonly IClock Clock;
    internal readonly CancellationTokenSource Life = new();
    internal readonly string Folder;
    readonly LineRows rows;
    readonly object sync = new();
    readonly Dictionary<string, Line> lines = [];

    public Lines(LinesOptions options)
    {
        Options = options;
        Clock = options.Clock ?? new SystemClock();
        Folder = Path.Combine(options.State, "lines");
        rows = new LineRows(() => [.. Open().Select(l => (l.Id, l.State))], (id, words, level, ct) => SayAsync(new LineId(id), words, level, LinesOptions.Owner, ct),
            (id, ct) => StopAsync(new LineId(id), "stopped from the window", ct), (id, agent, ct) => HandOverAsync(new LineId(id), new AgentId(agent), LinesOptions.Owner, ct), Clock);
        Restore();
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

    internal void Changed() => rows.Refresh();

    public async Task<LineId> StartAsync(QuestId quest, RepoId repo, CancellationToken ct)
    {
        var (title, brief, ask) = await ReadQuestAsync(quest, ct);
        if (!await Options.Work.TakeAsync(quest, "lines", ct)) throw new InvalidOperationException($"{quest.Value} is already taken");
        var run = await Options.Delivery.StartAsync(repo, quest.Value, quest.Value, ct);
        var taken = await TakenAsync(run, ct);
        var copy = new CopyLease(taken.CopyId, repo, quest.Value, taken.CopyPath);
        var line = new Line(this, quest.Value, run, copy, new FactLog<LineFact>(Folder, quest.Value, Clock));
        line.Append(new Started(quest.Value, repo.Value, run.Value, quest.Value, title, brief, ask, await Options.Copies.HeadOfAsync(copy, ct),
            copy.Id, copy.Path, Options.Builder.Value));
        lock (sync) lines[quest.Value] = line;   // found by a look only once its first fact is written
        line.Watch();
        await line.OpenFirstPartAsync(ct);
        return new LineId(quest.Value);
    }

    public Task SayAsync(LineId line, string words, Level level, string by, CancellationToken ct) =>
        Find(line).SayAsync(words, by, by == LinesOptions.Owner ? level : Level.Ordinary, ct);

    public Task HandOverAsync(LineId line, AgentId agent, string by, CancellationToken ct) => Find(line).HandOverAsync(agent, by, ct);

    public Task StopAsync(LineId line, string reason, CancellationToken ct) => Find(line).StopAsync(reason, ct);

    public Task<string> AskAsync(LineId line, string role, string words, CancellationToken ct) => Find(line).AskRoleAsync(role, words, ct);

    public Task<bool> SayToSupervisorAsync(LineId line, string words, CancellationToken ct) => Find(line).SayToSupervisorAsync(words, ct);

    /// <summary>Retries what a failure left undone: a turn's end not dealt with, a landing not closed, a stop not finished.</summary>
    public async Task LookAsync(CancellationToken ct)
    {
        foreach (var line in Open()) await line.LookAsync(ct);
        rows.Refresh();
    }

    /// <summary>Ends the parts still open, as the end of the process would.</summary>
    public void Dispose()
    {
        Life.Cancel();
        foreach (var line in Open()) line.Release();
    }

    internal IReadOnlyList<LineFact> Facts(LineId line) => Find(line).Facts();

    IReadOnlyList<Line> Open()
    {
        lock (sync) return [.. lines.Values];
    }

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

    /// <summary>The quest and its ask, as the work's rows show them: a snapshot comes first, so a quest that exists is found at once.</summary>
    async Task<(string Title, string Brief, string Ask)> ReadQuestAsync(QuestId quest, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        var id = "quest/" + quest.Value;
        try
        {
            var q = await RowOf("quest", r => r.Id == id);
            var a = await RowOf("ask", r => r.Children.Contains(id));
            return (q.Title.Authored!, q.Detail?.Authored ?? "", a.Title.Authored!);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new InvalidOperationException($"no quest {quest.Value}"); }

        async Task<Row> RowOf(string kind, Func<Row, bool> match)
        {
            await foreach (var change in Options.Work.Rows.Single(s => s.Kind == kind).Watch(limit.Token))
                if (change is Upserted u && match(u.Row)) return u.Row;
            throw new InvalidOperationException($"no {kind} row");
        }
    }
}
