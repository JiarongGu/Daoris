using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Plugins;

/// <summary>Kind `plugin`, a row of Settings, Plugins: one per installed plugin, its id as written, its version, whether it is off, on and resting, or running,
/// and its one switch as its act (root's press; any other is refused). Words in `Words.json`.</summary>
sealed class PluginRows(Plugins plugins, TimeProvider clock) : IRowSource
{
    readonly RowFeed feed = new(clock.GetUtcNow().ToUnixTimeMilliseconds());

    public string Kind => "plugin";

    public async IAsyncEnumerable<RowChange> Watch([EnumeratorCancellation] CancellationToken ct)
    {
        Refresh();
        await foreach (var change in feed.Watch(ct)) yield return change;
    }

    public Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        var id = press.RowId.StartsWith("plugin/", StringComparison.Ordinal) ? press.RowId["plugin/".Length..] : "";
        try
        {
            if (press.Verb is not ("on" or "off") || plugins.Get(id) is not { } plugin) throw Manifest.Refuse($"no plugin row offers {press.Verb}", "plugins.refused.verb", ("verb", press.Verb));
            var on = press.Verb == "on";
            Refresh();   // read as the plugins stand now, so a grant accepted elsewhere (the command line) since the row was read moves its version
            if (on && press.Version != feed.Find(press.RowId)?.Version)   // on grants what the row root read declares
                throw Manifest.Refuse($"{id} changed since its row was read: read what it declares again", "plugins.refused.changed", ("plugin", id));
            plugins.Switch(id, on, press.By ?? Actor.Anonymous, on ? plugin.Granted : null);
            return Task.FromResult(new Answer(feed.Find(press.RowId) ?? throw new KeyNotFoundException(press.RowId), null));
        }
        catch (PluginRefusedException e) { return Task.FromResult(new Answer(null, e.Reason)); }
    }

    /// <summary>Reads every plugin again and tells the watchers each row that changed. A row keeps the reading that saw it change, so the reading's time is
    /// not compared; its version moves with the digest switching it on grants, as what root read must be what is granted. It asks the plugins unit
    /// whether one runs under the feed's lock, so that unit never calls it under its own.</summary>
    public void Refresh()
    {
        lock (feed.Gate)
        {
            var read = clock.GetUtcNow();
            var listed = plugins.List();
            var granted = listed.ToDictionary(p => "plugin/" + p.Id, p => p.Granted);
            feed.Apply([.. listed.Select(p =>
            {
                var since = p.On ? plugins.RunningSince(p.Id) : null;
                var (state, act) = !p.On ? (RowState.Off, "on") : since is not null ? (RowState.Working, "off") : (RowState.Idle, "off");
                return new Row("plugin/" + p.Id, Kind, 0, Text.Written(p.Id), Detail(p), state, null, since, null,
                    [new RowAction(act, new Words("plugins.act." + act), act == "off")], new Evidence("read", read, null), [], Subject: p.Id);
            })], row => RowFeed.Content(row with { Evidence = row.Evidence with { AsOf = default } }) + granted[row.Id]);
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
}

/// <summary>Kind `plugin-row`: what each entry of a switched-on plugin's `rows` section shows, as its last answer to `rows.read@1` gave it, each row under the id
/// it named (`plugin-row/&lt;plugin&gt;/&lt;entry&gt;/&lt;its id&gt;`), and one `plugin-entry` row an entry whose children are its rows in the order given. Its
/// words are the plugin's, as written and never translated (an act's label too, through `plugins.row.act`, which says only the label); the detail says from which
/// plugin, the evidence the asking that last changed it. A plugin draws a row as an `Inline`, an `Item` or a `Well` (`Inline` where it names none) and sets only Idle, Working, Done
/// or Failed (idle where it names none): what waits on root, and root's colour, are the core's. A row may instead be a form (`form { verb, label, field,
/// prompt, confidential }`): one field root fills under the row's title (`Titled`), its words as written, `confidential` (true or false, or the answer is refused) drawing it masked and never shown back. An answer is bounded: at
/// most 50 rows, 3 acts a row and 200 characters a title. A press on an act or a form's send, at the version the presser read, returns to the plugin with what it
/// carried (its payload, whatever it is), which this unit relays and never keeps, logs or journals (D390).</summary>
sealed class ServedRows(Plugins plugins, Func<string?, Words> describe, TimeProvider clock) : IRowSource
{
    const int MostRows = 50, MostActs = 3, MostTitle = 200;
    static readonly Shape[] Drawn = [Shape.Inline, Shape.Item, Shape.Well];
    static readonly RowState[] Set = [RowState.Idle, RowState.Working, RowState.Done, RowState.Failed];

    sealed record Entry(Row Row, IReadOnlyList<(Row Row, string Own)> Rows);

    readonly RowFeed feed = new(clock.GetUtcNow().ToUnixTimeMilliseconds());
    readonly Dictionary<(string Plugin, string Entry), Entry> held = [];   // each entry's rows as its last answer gave them, under the feed's lock

    public string Kind => "plugin-row";

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        (string Plugin, string Entry, string Own) at;
        Row? row;
        lock (feed.Gate)
        {
            at = held.SelectMany(e => e.Value.Rows.Where(r => r.Row.Id == press.RowId).Select(r => (e.Key.Plugin, e.Key.Entry, r.Own))).FirstOrDefault();
            row = at.Own is null ? null : feed.Find(press.RowId);
        }
        try
        {
            if (row is null || !row.Offers(press.Verb)) throw Manifest.Refuse($"no plugin row offers {press.Verb}", "plugins.refused.verb", ("verb", press.Verb));
            if (press.Version is { } seen && seen != row.Version) return Task.FromResult(new Answer(null, new Words("plugins.row.moved")));
            plugins.PressRow(at.Plugin, at.Entry, at.Own!, press.Verb, press.By ?? Actor.Anonymous, press.Payload);
            return Task.FromResult(new Answer(row, null));
        }
        catch (PluginRefusedException e) { return Task.FromResult(new Answer(null, e.Reason)); }
    }

    /// <summary>The entry's rows become those the plugin's answer gave; an answer past the bounds, or with a row this unit does not draw, changes nothing and is
    /// refused whole: why, for the caller to log.</summary>
    public string? Take(string plugin, string entry, JsonArray given, Actor by, DateTimeOffset asked)
    {
        if (given.Count > MostRows) return $"it gave {given.Count} rows, more than {MostRows}";
        var whose = new Text(new Words("plugins.row.whose", null, new Dictionary<string, Words> { ["plugin"] = describe(by.Id) }), null);
        var taken = new List<(string Own, Text Title, RowState State, Shape Shape, IReadOnlyList<RowAction> Acts, FormSpec? Form)>();
        static Words Said(string words) => new("plugins.row.act", new Dictionary<string, string> { ["label"] = words });
        foreach (var node in given)
        {
            if (node is not JsonObject o || JsonLinesPeer.Text(o["id"]) is not { } own || !own.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') || own.Length is 0 or > 64)
                return "a row has no id of its own (letters, digits, - and _)";
            if (taken.Any(t => t.Own == own)) return $"two rows are named {own}";
            if (JsonLinesPeer.Text(o["title"]) is not { Length: > 0 and <= MostTitle } title) return $"row {own} has no title, or one past {MostTitle} characters";
            var shape = JsonLinesPeer.Text(o["shape"]) is { } drawn ? Enum.TryParse<Shape>(drawn, out var s) && Drawn.Contains(s) ? s : (Shape?)null : Shape.Inline;
            var state = JsonLinesPeer.Text(o["state"]) is { } named ? Enum.TryParse<RowState>(named, out var st) && Set.Contains(st) ? st : (RowState?)null : RowState.Idle;
            if (shape is null || state is null) return $"row {own} names a shape or a state a plugin may not set";
            var acts = (o["acts"] as JsonArray ?? []).OfType<JsonObject>().Select(a => (Verb: JsonLinesPeer.Text(a["verb"]), Label: JsonLinesPeer.Text(a["label"]))).Where(a => a.Verb is not null && a.Label is not null)
                .Select(a => new RowAction(a.Verb!, Said(a.Label!), false)).ToList();
            if (acts.Count > MostActs) return $"row {own} offers {acts.Count} acts, more than {MostActs}";
            var form = o["form"] is JsonObject f ? JsonLinesPeer.Text(f["verb"]) is { } verb && JsonLinesPeer.Text(f["label"]) is { } label && JsonLinesPeer.Text(f["field"]) is { Length: > 0 } field && JsonLinesPeer.Text(f["prompt"]) is { } prompt
                ? new FormSpec(new RowAction(verb, Said(label), false), field, Said(prompt), Confidential: f["confidential"]?.GetValueKind() == JsonValueKind.True, Titled: true) : null : null;
            if (o["form"] is not null && form is null) return $"row {own} has a form without its verb, label, field and prompt";
            if (o["form"]?["confidential"]?.GetValueKind() is { } marked && marked is not (JsonValueKind.True or JsonValueKind.False)) return $"row {own} has a form whose confidential is not true or false";
            taken.Add((own, Text.Written(title), state.Value, form is null ? shape.Value : Shape.Form, acts, form));
        }
        lock (feed.Gate)
        {
            var rows = taken.Select(t => (new Row($"plugin-row/{plugin}/{entry}/{t.Own}", Kind, 0, t.Title, whose, t.State, null, asked, null, t.Acts, new Evidence("said", asked, null), [], t.Shape, plugin, Form: t.Form), t.Own)).ToList();
            Replace((plugin, entry), rows, asked);
        }
        return null;
    }

    /// <summary>Only the entries the plugin serves now show rows: an entry an update removed, or every entry of a plugin switched off, shows none.</summary>
    public void Keep(string plugin, IReadOnlyList<string> entries)
    {
        lock (feed.Gate) foreach (var key in held.Keys.Where(k => k.Plugin == plugin && !entries.Contains(k.Entry)).ToList()) Replace(key, [], default);
    }

    /// <summary>Under the feed's lock: the entry shows these rows (none takes it away) and the feed sends what changed. When the plugin was asked is not
    /// compared, so an answer the same as the last sends nothing and a row keeps the asking that saw it change.</summary>
    void Replace((string Plugin, string Entry) key, List<(Row Row, string Own)> rows, DateTimeOffset asked)
    {
        if (rows.Count == 0) held.Remove(key);
        else held[key] = new Entry(new Row($"plugin-entry/{key.Plugin}/{key.Entry}", "plugin-entry", 0, Text.Written(key.Entry), null, RowState.Idle, null, asked, null, [],
            new Evidence("said", asked, null), [.. rows.Select(r => r.Row.Id)], Shape.Inline, key.Plugin), rows);
        feed.Apply([.. held.Values.SelectMany(e => e.Rows.Select(r => r.Row).Append(e.Row))], row => RowFeed.Content(row with { Since = null, Evidence = row.Evidence with { AsOf = default } }));
    }
}
