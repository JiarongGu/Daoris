using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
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
            if (press.Verb is not ("on" or "off") || plugins.Get(id) is not { } plugin) throw Manifest.Refuse($"no plugin row offers {press.Verb}");
            var on = press.Verb == "on";
            lock (gate)
                if (on && press.Version != shown.GetValueOrDefault(press.RowId).Row?.Version)   // on grants what the row the owner read declares
                    throw Manifest.Refuse($"{id} changed since its row was read: read what it declares again");
            plugins.Switch(id, on, press.By ?? Actor.Anonymous, on ? plugin.Granted : null);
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
                var shows = $"{state} {act} {p.Version} {p.Granted}";
                if (shown.TryGetValue(id, out var was) && was.Shows == shows)
                {
                    now[id] = was;
                    continue;
                }
                var detail = Text.Of("plugins.version", new Dictionary<string, string> { ["version"] = p.Version, ["declares"] = Declares(p.Id) });
                var row = new Row(id, Kind, ++version, Text.Written(p.Id), detail, state, null, null, null,
                    [new Act(act, new Words("plugins.act." + act), act == "off")], new Evidence("read", read, null), [], Subject: p.Id);
                now[id] = (shows, row);
                Send(new Upserted(row));
            }
            foreach (var gone in shown.Keys.Except(now.Keys)) Send(new Removed(gone, ++version));
            shown = now;
        }
    }

    /// <summary>What the plugin declares, as its row names it: the entries of its surface (`routes/land`), which switching it on grants.</summary>
    string Declares(string id)
    {
        try { return string.Join(", ", plugins.Installed(id).Surface.Keys.Order(StringComparer.Ordinal)); }
        catch (PluginRefusedException e) { return e.Message; }
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }
}

/// <summary>Kind `plugin-row`: what each entry of a switched-on plugin's `rows` section shows, as its last answer to `rows.read@1` gave it (id
/// `plugin-row/&lt;plugin&gt;/&lt;entry&gt;/&lt;n&gt;`, in its order). Its words are the plugin's, as written and never translated (an act's label too, through
/// `plugins.row.act`, which says only the label); the detail says whose the row is, the evidence when it was asked. A row draws as a shape of the closed set
/// (`Line`, `Item`, `Fact`, `Well`; a line where it names none), in a state it names (idle where none). A press on an act it offers returns to the plugin.</summary>
sealed class ServedRows(Plugins plugins, Func<string?, Words> describe) : IRowSource
{
    static readonly Shape[] Drawn = [Shape.Line, Shape.Item, Shape.Fact, Shape.Well];

    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<(string Plugin, string Entry), List<(Row Row, string Own)>> held = [];
    long version;

    public string Kind => "plugin-row";

    public async IAsyncEnumerable<RowChange> Watch([EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            snapshot = [.. held.Values.SelectMany(e => e.Select(r => r.Row))];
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
        (Row Row, string Own) found;
        lock (gate) found = held.Values.SelectMany(e => e).FirstOrDefault(r => r.Row.Id == press.RowId);
        var parts = press.RowId.Split('/');
        try
        {
            if (found.Row is null || !found.Row.Offers(press.Verb) || parts.Length != 4) throw Manifest.Refuse($"no plugin row offers {press.Verb}");
            plugins.PressRow(parts[1], parts[2], found.Own, press.Verb, press.By ?? Actor.Anonymous);
            return Task.FromResult(new Answer(found.Row, null));
        }
        catch (PluginRefusedException e) { return Task.FromResult(new Answer(null, new Words("plugins.refused", new Dictionary<string, string> { ["why"] = e.Message }))); }
    }

    /// <summary>The entry's rows become those the plugin's answer gave; a row with no title is passed over.</summary>
    public void Take(string plugin, string entry, JsonArray given, Actor by, DateTimeOffset asked)
    {
        var whose = new Text(new Words("plugins.row.whose", null, new Dictionary<string, Words> { ["plugin"] = describe(by.Id) }), null);
        lock (gate)
        {
            var rows = new List<(Row, string)>();
            foreach (var (node, n) in given.Select((g, n) => (g, n)))
            {
                if (node is not JsonObject o || LinePeer.Text(o["title"]) is not { } title) continue;
                var shape = Enum.TryParse<Shape>(LinePeer.Text(o["shape"]), out var s) && Drawn.Contains(s) ? s : Shape.Line;
                var state = Enum.TryParse<RowState>(LinePeer.Text(o["state"]), out var st) && Enum.IsDefined(st) ? st : RowState.Idle;
                var acts = (o["acts"] as JsonArray ?? []).OfType<JsonObject>().Select(a => (Verb: LinePeer.Text(a["verb"]), Label: LinePeer.Text(a["label"])))
                    .Where(a => a.Verb is not null && a.Label is not null)
                    .Select(a => new Act(a.Verb!, new Words("plugins.row.act", new Dictionary<string, string> { ["label"] = a.Label! }), false)).ToList();
                var id = $"plugin-row/{plugin}/{entry}/{n.ToString("D3", CultureInfo.InvariantCulture)}";
                rows.Add((new Row(id, Kind, ++version, Text.Written(title), whose, state, null, asked, null, acts, new Evidence("said", asked, null), [], shape, plugin),
                    LinePeer.Text(o["id"]) ?? n.ToString(CultureInfo.InvariantCulture)));
            }
            Replace((plugin, entry), rows);
        }
    }

    /// <summary>A plugin switched off shows no rows.</summary>
    public void Drop(string plugin)
    {
        lock (gate) foreach (var key in held.Keys.Where(k => k.Plugin == plugin).ToList()) Replace(key, []);
    }

    void Replace((string, string) key, List<(Row Row, string Own)> rows)
    {
        var was = held.GetValueOrDefault(key) ?? [];
        foreach (var gone in was.Select(w => w.Row.Id).Except(rows.Select(r => r.Row.Id))) Send(new Removed(gone, ++version));
        foreach (var (row, _) in rows) Send(new Upserted(row));
        if (rows.Count == 0) held.Remove(key);
        else held[key] = rows;
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }
}
