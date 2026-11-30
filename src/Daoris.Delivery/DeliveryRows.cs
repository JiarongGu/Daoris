using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>The runs as rows (kind "run"): one per open run and one per run finished in the last day, judged from the run's facts.
/// A row is sent again, with a higher version, only when its content changed.</summary>
internal sealed class DeliveryRows : IRowSource
{
    public const string RowKind = "run";

    readonly Func<IReadOnlyList<Row>> build;
    readonly Func<string, CancellationToken, Task> stop;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];   // the highest version each row has had, kept after its removal
    readonly long start;

    public DeliveryRows(Func<IReadOnlyList<Row>> build, Func<string, CancellationToken, Task> stop, IClock clock)
    {
        this.build = build;
        this.stop = stop;
        start = clock.Now.ToUnixTimeMilliseconds();
    }

    public string Kind => RowKind;

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Refresh();
            snapshot = [.. known.Values.Select(k => k.Row)];
            watchers.Add(channel);
        }
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally { lock (gate) watchers.Remove(channel); }
    }

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        Row? row;
        lock (gate)
        {
            Refresh();
            row = known.GetValueOrDefault(press.RowId).Row;
        }
        if (row is null) return Refuse(DeliveryWords.RefusedRow, ("id", press.RowId));
        if (row.Acts.All(a => a.Verb != press.Verb)) return Refuse(DeliveryWords.RefusedVerb, ("verb", press.Verb));
        await stop(press.RowId, ct);
        lock (gate)
        {
            Refresh();
            return new Answer(known[press.RowId].Row, null);
        }
    }

    public void Refresh()
    {
        lock (gate)
        {
            var current = build();
            foreach (var fresh in current)
            {
                var content = JsonSerializer.Serialize(fresh);
                if (known.TryGetValue(fresh.Id, out var last) && last.Content == content) continue;
                var version = high.TryGetValue(fresh.Id, out var seen) ? seen + 1 : start;   // a first sight starts at the clock
                high[fresh.Id] = version;
                var row = fresh with { Version = version };
                known[row.Id] = (content, row);
                Send(new Upserted(row));
            }
            foreach (var gone in known.Keys.Except(current.Select(r => r.Id)).ToList())
            {
                known.Remove(gone);
                Send(new Removed(gone, ++high[gone]));
            }
        }
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }

    static Answer Refuse(string key, params (string, string)[] args) => new(null, DeliveryWords.Say(key, args));

    /// <summary>The row of one run. Place is the run's place in the land queue, 0 when it holds none.</summary>
    public static Row Describe(string id, RunState run, Waiting waiting, int place)
    {
        var state = waiting.Step switch
        {
            Step.Done => RowState.Done,
            Step.Stopped => RowState.Failed,
            _ => waiting.On switch { "builder" or "code" => RowState.Working, "conflict" => RowState.NeedsYou, _ => RowState.Waiting },
        };
        var on = waiting.On;
        var block = run.Block;
        Text? waits = waiting.Step is Step.Done or Step.Stopped ? null : on switch
        {
            "builder" => Text.Of(DeliveryWords.WaitsBuilder),
            "lease" when place > 0 => Text.Of(DeliveryWords.WaitsLease, new Dictionary<string, string> { ["place"] = place.ToString(CultureInfo.InvariantCulture) }),
            "conflict" => Text.Of(DeliveryWords.WaitsConflict, new Dictionary<string, string> { ["paths"] = string.Join(", ", block?.Paths ?? []) }),
            "git" => Text.Of(DeliveryWords.WaitsGit, new Dictionary<string, string> { ["why"] = block?.Why ?? "" }),
            "push" => Text.Of(DeliveryWords.WaitsPush, new Dictionary<string, string> { ["why"] = block?.Why ?? "" }),
            "fault" => Text.Of(DeliveryWords.WaitsFault, new Dictionary<string, string> { ["why"] = block?.Why ?? "" }),
            _ when on.StartsWith("requirement:", StringComparison.Ordinal) =>
                Text.Of(DeliveryWords.WaitsRequirement, new Dictionary<string, string> { ["name"] = on["requirement:".Length..] }),
            _ => Text.Of(DeliveryWords.WaitsCode),
        };
        IReadOnlyList<Act> acts = waiting.Step is Step.Done or Step.Stopped ? [] : [new Act("stop", DeliveryWords.Say(DeliveryWords.ActStop), true)];
        return new Row(id, RowKind, 0, Text.Written(run.Taken.Quest), Text.Written(run.Taken.Branch), state, waits, waiting.Since, waiting.Deadline,
            acts, new Evidence("read", waiting.Since, null), []);
    }
}
