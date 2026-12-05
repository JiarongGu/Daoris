using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;

namespace Daoris.Kernel.Rows;

/// <summary>The one feed a row source publishes through (docs/rebuild/09-rows.md): the rows as last sent, the watchers, and the refresh that compares what the
/// source builds with what it sent. A row goes out again only when what it says changed or its build's own version rose, at a version above every one its id
/// had, a removal's included, and never below its build's; a first sight starts at `start` (a clock's milliseconds, so a restart never falls below the page's
/// last). A row the build no longer holds is sent as removed. One lock, <see cref="Gate"/>, holds every call, a build included; a source takes it around its own
/// state where a build reads that state or a press must be judged and done in one moment.</summary>
public sealed class RowFeed(long start, Func<IReadOnlyList<Row>>? build = null)
{
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];   // the highest version each id has had, kept after its removal

    public object Gate { get; } = new();

    /// <summary>A snapshot as Upserted rows, built afresh where the feed builds, then each change.</summary>
    public async IAsyncEnumerable<RowChange> Watch([EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (Gate)
        {
            Refresh();
            snapshot = [.. known.Values.Select(k => k.Row)];
            watchers.Add(channel);
        }
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            yield return new Settled();
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally { lock (Gate) watchers.Remove(channel); }
    }

    /// <summary>Whether anyone watches now.</summary>
    public bool Watched { get { lock (Gate) return watchers.Count > 0; } }

    /// <summary>Builds the rows again, where the feed builds, and sends what changed; a source that builds outside the lock gives its rows to <see cref="Apply"/>.</summary>
    public void Refresh()
    {
        if (build is null) return;
        lock (Gate) Apply(build());
    }

    /// <summary>The row as last sent, after a refresh where the feed builds; null when it shows none.</summary>
    public Row? Find(string id)
    {
        lock (Gate)
        {
            Refresh();
            return known.TryGetValue(id, out var found) ? found.Row : null;
        }
    }

    /// <summary>The rows as last sent.</summary>
    public IReadOnlyList<Row> Rows { get { lock (Gate) return [.. known.Values.Select(k => k.Row)]; } }

    /// <summary>The highest version the id has had, a removal's included.</summary>
    public long Last(string id) { lock (Gate) return high[id]; }

    /// <summary>What the feed compares of a row unless its source says otherwise: all it says, its version aside.</summary>
    public static string Content(Row row) => JsonSerializer.Serialize(row with { Version = 0 });

    /// <summary>Takes every row the source shows now: sends each that changed, and the removal of each it no longer holds. `compared` is what a source that
    /// compares otherwise gives every time in place of <see cref="Content"/>: less, where a row says when it was read (a row nothing else changed keeps the
    /// reading that saw it change), or more, what its version must move with though the row does not show it (the plan an Apply row applies).</summary>
    public void Apply(IReadOnlyList<Row> current, Func<Row, string>? compared = null)
    {
        lock (Gate)
        {
            foreach (var fresh in current)
            {
                var content = compared?.Invoke(fresh) ?? Content(fresh);
                if (known.TryGetValue(fresh.Id, out var last) && last.Content == content && last.Row.Version >= fresh.Version) continue;
                var row = fresh with { Version = Math.Max(fresh.Version, high.TryGetValue(fresh.Id, out var seen) ? seen + 1 : start) };
                high[row.Id] = row.Version;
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
}
