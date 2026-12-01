using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Kind `stalled`: one row for each subject a subscriber of the bus is parked at (its handler threw, or overran its bound), with why and
/// since when, read from <see cref="Bus.Parked"/> each time it changes. A subject delivered again leaves the rows. It offers no act: the bus tries
/// the subject again on its own timer.</summary>
sealed class StalledRows : IRowSource
{
    readonly Bus bus;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    Dictionary<string, Row> shown = [];
    long version;

    public StalledRows(Bus bus)
    {
        this.bus = bus;
        bus.ParkedChanged += Refresh;
    }

    public string Kind => "stalled";

    public async IAsyncEnumerable<RowChange> Watch([EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Refresh();
            snapshot = [.. shown.Values];
            watchers.Add(channel);
        }
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally { lock (gate) watchers.Remove(channel); }
    }

    public Task<Answer> PressAsync(Daoris.Kernel.Rows.Press press, CancellationToken ct) => Task.FromResult(new Answer(null, new Words("host.refused.stalled")));

    void Refresh()
    {
        lock (gate)
        {
            var now = new Dictionary<string, Row>();
            foreach (var p in bus.Parked)
            {
                var id = $"stalled/{p.Subscriber}/{p.Subject}";
                now[id] = shown.TryGetValue(id, out var was) && was.Since == p.Since ? was
                    : new Row(id, Kind, ++version, Text.Written(p.Subject), Text.Written(p.Why), RowState.Failed,
                        Text.Of("host.waits.stalled", new Dictionary<string, string> { ["subscriber"] = p.Subscriber }), p.Since, null, [], new Evidence("measured", p.Since, null), [], Subject: p.Subject);
                if (!ReferenceEquals(now[id], was)) Send(new Upserted(now[id]));
            }
            foreach (var gone in shown.Keys.Except(now.Keys)) Send(new Removed(gone, ++version));
            shown = now;
        }
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }
}
