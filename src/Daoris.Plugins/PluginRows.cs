using System.Runtime.CompilerServices;
using System.Text.Json;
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
            if (press.Verb is not ("on" or "off") || plugins.Get(id) is not { } plugin) throw Manifest.Refuse($"no plugin row offers {press.Verb}", "plugins.refused.verb", ("verb", press.Verb));
            var on = press.Verb == "on";
            lock (gate)
                if (on && press.Version != shown.GetValueOrDefault(press.RowId).Row?.Version)   // on grants what the row the owner read declares
                    throw Manifest.Refuse($"{id} changed since its row was read: read what it declares again", "plugins.refused.changed", ("plugin", id));
            plugins.Switch(id, on, press.By ?? Actor.Anonymous, on ? plugin.Granted : null);
            lock (gate) return Task.FromResult(new Answer(shown[press.RowId].Row, null));
        }
        catch (PluginRefusedException e) { return Task.FromResult(new Answer(null, e.Reason)); }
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
                var row = new Row(id, Kind, ++version, Text.Written(p.Id), Detail(p), state, null, null, null,
                    [new Act(act, new Words("plugins.act." + act), act == "off")], new Evidence("read", read, null), [], Subject: p.Id);
                now[id] = (shows, row);
                Send(new Upserted(row));
            }
            foreach (var gone in shown.Keys.Except(now.Keys)) Send(new Removed(gone, ++version));
            shown = now;
        }
    }

    /// <summary>What the plugin declares, as its row names it, which switching it on grants: the entries of its surface (`routes/land`), and apart from them how
    /// the access it asks: the CLIs whose own login it uses through the user's profile environment. Where its installed manifest no longer reads,
    /// why, in the catalogue's words (its message is the log's).</summary>
    Text Detail(PluginState p)
    {
        var args = new Dictionary<string, string> { ["version"] = p.Version };
        Manifest manifest;
        try { manifest = plugins.Installed(p.Id); }
        catch (PluginRefusedException e) { return new(new Words("plugins.version.unread", args, new Dictionary<string, Words> { ["why"] = e.Reason }), null); }
        args["declares"] = string.Join(", ", manifest.Surface.Keys.Where(k => !k.StartsWith("cli/", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        var cli = string.Join(", ", manifest.Of("cli"));
        if (cli.Length == 0) return Text.Of("plugins.version", args);
        var grants = new Words("plugins.grants.cli", new Dictionary<string, string> { ["cli"] = cli });
        return new Text(new Words("plugins.version.grants", args, new Dictionary<string, Words> { ["grants"] = grants }), null);
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }
}

/// <summary>Kind `plugin-row`: what each entry of a switched-on plugin's `rows` section shows, as its last answer to `rows.read@1` gave it, each row under the id
/// it named (`plugin-row/&lt;plugin&gt;/&lt;entry&gt;/&lt;its id&gt;`), and one `plugin-entry` row an entry whose children are its rows in the order given. Its
/// words are the plugin's, as written and never translated (an act's label too, through `plugins.row.act`, which says only the label); the detail says from which
/// plugin, the evidence when it was asked. A plugin draws a row as a `Line`, an `Item` or a `Well` (a line where it names none) and sets only Idle, Working, Done
/// or Failed (idle where it names none): what waits on the owner, and the owner's colour, are the core's. A row may instead be a form (`form { verb, label, field,
/// prompt, confidential }`): one field the owner fills under the row's title (`Titled`), its words as written, `confidential` (true or false, or the answer is refused) drawing it masked and never shown back. An answer is bounded: at
/// most 50 rows, 3 acts a row and 200 characters a title. A press on an act or a form's send, at the version the presser read, returns to the plugin with what it
/// carried (its payload, whatever it is), which this unit relays and never keeps, logs or journals (D390).</summary>
sealed class ServedRows(Plugins plugins, Func<string?, Words> describe) : IRowSource
{
    const int MostRows = 50, MostActs = 3, MostTitle = 200;
    static readonly Shape[] Drawn = [Shape.Line, Shape.Item, Shape.Well];
    static readonly RowState[] Set = [RowState.Idle, RowState.Working, RowState.Done, RowState.Failed];

    sealed record Entry(Row Row, IReadOnlyList<(Row Row, string Own)> Rows);

    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<(string Plugin, string Entry), Entry> held = [];
    long version;

    public string Kind => "plugin-row";

    public async IAsyncEnumerable<RowChange> Watch([EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            snapshot = [.. held.Values.SelectMany(e => e.Rows.Select(r => r.Row).Append(e.Row))];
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
        (string Plugin, string Entry, Row Row, string Own) found;
        lock (gate) found = held.SelectMany(e => e.Value.Rows.Select(r => (e.Key.Plugin, e.Key.Entry, r.Row, r.Own))).FirstOrDefault(r => r.Row.Id == press.RowId);
        try
        {
            if (found.Row is null || !found.Row.Offers(press.Verb)) throw Manifest.Refuse($"no plugin row offers {press.Verb}", "plugins.refused.verb", ("verb", press.Verb));
            if (press.Version is { } seen && seen != found.Row.Version) return Task.FromResult(new Answer(null, new Words("plugins.row.moved")));
            plugins.PressRow(found.Plugin, found.Entry, found.Own, press.Verb, press.By ?? Actor.Anonymous, press.Payload);
            return Task.FromResult(new Answer(found.Row, null));
        }
        catch (PluginRefusedException e) { return Task.FromResult(new Answer(null, e.Reason)); }
    }

    /// <summary>The entry's rows become those the plugin's answer gave; an answer past the bounds, or with a row this unit does not draw, changes nothing and is
    /// refused whole: why, for the caller to log.</summary>
    public string? Take(string plugin, string entry, JsonArray given, Actor by, DateTimeOffset asked)
    {
        if (given.Count > MostRows) return $"it gave {given.Count} rows, more than {MostRows}";
        var whose = new Text(new Words("plugins.row.whose", null, new Dictionary<string, Words> { ["plugin"] = describe(by.Id) }), null);
        var taken = new List<(string Own, Text Title, RowState State, Shape Shape, IReadOnlyList<Act> Acts, FormSpec? Form)>();
        static Words Said(string words) => new("plugins.row.act", new Dictionary<string, string> { ["label"] = words });
        foreach (var node in given)
        {
            if (node is not JsonObject o || LinePeer.Text(o["id"]) is not { } own || !own.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') || own.Length is 0 or > 64)
                return "a row has no id of its own (letters, digits, - and _)";
            if (taken.Any(t => t.Own == own)) return $"two rows are named {own}";
            if (LinePeer.Text(o["title"]) is not { Length: > 0 and <= MostTitle } title) return $"row {own} has no title, or one past {MostTitle} characters";
            var shape = LinePeer.Text(o["shape"]) is { } drawn ? Enum.TryParse<Shape>(drawn, out var s) && Drawn.Contains(s) ? s : (Shape?)null : Shape.Line;
            var state = LinePeer.Text(o["state"]) is { } named ? Enum.TryParse<RowState>(named, out var st) && Set.Contains(st) ? st : (RowState?)null : RowState.Idle;
            if (shape is null || state is null) return $"row {own} names a shape or a state a plugin may not set";
            var acts = (o["acts"] as JsonArray ?? []).OfType<JsonObject>().Select(a => (Verb: LinePeer.Text(a["verb"]), Label: LinePeer.Text(a["label"]))).Where(a => a.Verb is not null && a.Label is not null)
                .Select(a => new Act(a.Verb!, Said(a.Label!), false)).ToList();
            if (acts.Count > MostActs) return $"row {own} offers {acts.Count} acts, more than {MostActs}";
            var form = o["form"] is JsonObject f ? LinePeer.Text(f["verb"]) is { } verb && LinePeer.Text(f["label"]) is { } label && LinePeer.Text(f["field"]) is { Length: > 0 } field && LinePeer.Text(f["prompt"]) is { } prompt
                ? new FormSpec(new Act(verb, Said(label), false), field, Said(prompt), Confidential: f["confidential"]?.GetValueKind() == JsonValueKind.True, Titled: true) : null : null;
            if (o["form"] is not null && form is null) return $"row {own} has a form without its verb, label, field and prompt";
            if (o["form"]?["confidential"]?.GetValueKind() is { } marked && marked is not (JsonValueKind.True or JsonValueKind.False)) return $"row {own} has a form whose confidential is not true or false";
            taken.Add((own, Text.Written(title), state.Value, form is null ? shape.Value : Shape.Form, acts, form));
        }
        lock (gate)
        {
            var rows = taken.Select(t => (new Row($"plugin-row/{plugin}/{entry}/{t.Own}", Kind, ++version, t.Title, whose, t.State, null, asked, null, t.Acts, new Evidence("said", asked, null), [], t.Shape, plugin, Form: t.Form), t.Own)).ToList();
            Replace((plugin, entry), rows, asked);
        }
        return null;
    }

    /// <summary>Only the entries the plugin serves now show rows: an entry an update removed, or every entry of a plugin switched off, shows none.</summary>
    public void Keep(string plugin, IReadOnlyList<string> entries)
    {
        lock (gate) foreach (var key in held.Keys.Where(k => k.Plugin == plugin && !entries.Contains(k.Entry)).ToList()) Replace(key, [], default);
    }

    void Replace((string Plugin, string Entry) key, List<(Row Row, string Own)> rows, DateTimeOffset asked)
    {
        var was = held.GetValueOrDefault(key);
        foreach (var gone in (was?.Rows ?? []).Select(w => w.Row.Id).Except(rows.Select(r => r.Row.Id))) Send(new Removed(gone, ++version));
        foreach (var (row, _) in rows) Send(new Upserted(row));
        var id = $"plugin-entry/{key.Plugin}/{key.Entry}";
        if (rows.Count == 0)
        {
            if (held.Remove(key)) Send(new Removed(id, ++version));
            return;
        }
        var entry = new Row(id, "plugin-entry", ++version, Text.Written(key.Entry), null, RowState.Idle, null, asked, null, [], new Evidence("said", asked, null), [.. rows.Select(r => r.Row.Id)], Shape.Line, key.Plugin);
        held[key] = new Entry(entry, rows);
        Send(new Upserted(entry));
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }
}
