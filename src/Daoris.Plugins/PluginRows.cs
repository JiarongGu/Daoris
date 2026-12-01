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
    Dictionary<string, Row> shown = [];
    long version;

    public string Kind => "plugin";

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

    public Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        var id = press.RowId.StartsWith("plugin/", StringComparison.Ordinal) ? press.RowId["plugin/".Length..] : "";
        try
        {
            if (press.Verb is not ("on" or "off") || plugins.Get(id) is null) throw Manifest.Refuse($"no plugin row offers {press.Verb}");
            plugins.Switch(id, press.Verb == "on", press.By ?? Actor.Anonymous);
            lock (gate) return Task.FromResult(new Answer(shown[press.RowId], null));
        }
        catch (PluginRefusedException e) { return Task.FromResult(new Answer(null, new Words("plugins.refused", new Dictionary<string, string> { ["why"] = e.Message }))); }
    }

    public void Refresh()
    {
        lock (gate)
        {
            var now = new Dictionary<string, Row>();
            foreach (var p in plugins.List())
            {
                var id = "plugin/" + p.Id;
                var (state, act) = !p.On ? (RowState.Off, "on") : plugins.IsRunning(p.Id) ? (RowState.Working, "off") : (RowState.Idle, "off");
                var row = new Row(id, Kind, 0, Text.Written(p.Id), Text.Of("plugins.version", new Dictionary<string, string> { ["version"] = p.Version }), state, null, null, null,
                    [new Act(act, new Words("plugins.act." + act), act == "off")], new Evidence("read", clock.Now, null), [], Subject: p.Id);
                now[id] = shown.TryGetValue(id, out var was) && was with { Version = 0, Evidence = row.Evidence } == row ? was : row with { Version = ++version };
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
