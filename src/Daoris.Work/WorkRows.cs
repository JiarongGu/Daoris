using Pipe = System.Threading.Channels.Channel;
using Pipes = System.Threading.Channels;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>One kind of this unit's rows. Rows are built from the ledger's folds; a change reaches watchers when the unit calls
/// <see cref="Refresh"/> after a write. Nothing is ever removed, and no row offers an act in this slice.</summary>
sealed class WorkRows(string kind, Func<IReadOnlyList<Row>> build) : IRowSource
{
    readonly object gate = new();
    readonly List<Pipes.Channel<RowChange>> watchers = [];
    readonly Dictionary<string, Row> known = [];

    public string Kind => kind;

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Pipe.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Refresh();
            snapshot = [.. known.Values];
            watchers.Add(channel);
        }
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally { lock (gate) watchers.Remove(channel); }
    }

    public Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        lock (gate) Refresh();
        var key = known.ContainsKey(press.RowId) ? WorkWords.RefusedVerb : WorkWords.RefusedRow;
        return Task.FromResult(new Answer(null, WorkWords.Say(key)));
    }

    public void Refresh()
    {
        lock (gate)
            foreach (var row in build())
            {
                if (known.TryGetValue(row.Id, out var last) && last.Version >= row.Version) continue;
                known[row.Id] = row;
                foreach (var watcher in watchers) watcher.Writer.TryWrite(new Upserted(row));
            }
    }

    public static IReadOnlyList<Row> AskRows(IReadOnlyList<AskState> asks, IReadOnlyList<QuestState> quests, DateTimeOffset now) =>
        asks.Select(a =>
        {
            var mine = quests.Where(q => q.Ask == a.Id).ToList();
            var closed = mine.Count(q => q.Phase is Phase.Done or Phase.Declined);
            var state = mine.Count == 0 ? RowState.Idle : closed == mine.Count ? RowState.Done : RowState.Working;
            var detail = Text.Of(WorkWords.AskProgress, new Dictionary<string, string> { ["done"] = closed.ToString(), ["total"] = mine.Count.ToString() });
            return new Row($"ask/{a.Id}", "ask", a.Version, Text.Written(a.Words), detail, state, null, null, null, [],
                new Evidence("read", now, null), [.. mine.Select(q => $"quest/{q.Id}")]);
        }).ToList();

    public static IReadOnlyList<Row> QuestRows(IReadOnlyList<QuestState> quests, DateTimeOffset now) =>
        quests.Select(q => new Row($"quest/{q.Id}", "quest", q.Version, Text.Written(q.Title),
            Text.Written(q.Phase == Phase.Declined ? q.Reason! : q.Brief),
            q.Phase switch { Phase.Open => RowState.Waiting, Phase.Taken => RowState.Working, Phase.Done => RowState.Done, _ => RowState.Off },
            q.Phase == Phase.Open ? Text.Of(WorkWords.WaitsTaker) : null, q.Since, null, [], new Evidence("read", q.Since, null), [])).ToList();
}
