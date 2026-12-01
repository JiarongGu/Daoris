using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Plugins;

/// <summary>Kind `plugin`, a row of the Studio's: one per installed plugin, its id as written, its version, whether it is off, on and resting, or running,
/// and its one switch as its act (the owner's press; any other is refused). Words in `Words.json`.</summary>
sealed class PluginRows(Plugins plugins, IClock clock) : IRowSource
{
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    Dictionary<string, (string Shows, Row Row)> shown = [];   // each row, and what it shows, which a refresh compares
    long version;

    public string Kind => "plugin";

    public async IAsyncEnumerable<RowChange> Watch([EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Refresh();
            snapshot = [.. shown.Values.Select(s => s.Row)];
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
        var id = press.RowId.StartsWith("plugin/", StringComparison.Ordinal) ? press.RowId["plugin/".Length..] : "";
        try
        {
            if (press.Verb is not ("on" or "off") || plugins.Get(id) is null) throw Manifest.Refuse($"no plugin row offers {press.Verb}");
            plugins.Switch(id, press.Verb == "on", press.By ?? Actor.Anonymous);
            lock (gate) return Task.FromResult(new Answer(shown[press.RowId].Row, null));
        }
        catch (PluginRefusedException e) { return Task.FromResult(new Answer(null, new Words("plugins.refused", new Dictionary<string, string> { ["why"] = e.Message }))); }
    }

    /// <summary>Reads every plugin again and tells the watchers each row whose state, version or act changed. It asks the plugins unit whether one runs
    /// under this lock, so that unit never calls it under its own.</summary>
    public void Refresh()
    {
        lock (gate)
        {
            var now = new Dictionary<string, (string, Row)>();
            var read = clock.Now;
            foreach (var p in plugins.List())
            {
                var id = "plugin/" + p.Id;
                var (state, act) = !p.On ? (RowState.Off, "on") : plugins.IsRunning(p.Id) ? (RowState.Working, "off") : (RowState.Idle, "off");
                var shows = $"{state} {act} {p.Version}";
                if (shown.TryGetValue(id, out var was) && was.Shows == shows)
                {
                    now[id] = was;
                    continue;
                }
                var row = new Row(id, Kind, ++version, Text.Written(p.Id), Text.Of("plugins.version", new Dictionary<string, string> { ["version"] = p.Version }), state, null, null, null,
                    [new Act(act, new Words("plugins.act." + act), act == "off")], new Evidence("read", read, null), [], Subject: p.Id);
                now[id] = (shows, row);
                Send(new Upserted(row));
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
