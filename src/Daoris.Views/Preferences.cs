using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>Root's window preferences, which this unit owns because the window is what they are about: the theme (system, light, dark) and the language of the chrome
/// (the system's, English, Chinese), kept in `preferences.json` in Views' folder. Each is a setting row (kind `preference`, its pick the options as rows, its `Class` the
/// value held) that every place carries, so the page applies it before it draws. A press sets it at once; nothing else writes it, and no other store holds it. The right panel's width (`panel.width`, in pixels, 220 to 1600) and
/// the tab each kind of place keeps (`panel.tab.main`, `.session`, `.home`: one of that kind's panes) are kept the same way, as one row `preference/panel` whose figure is the width and whose children are one row a kind, each its pane as its `Class`.</summary>
sealed class Preferences : IRowSource
{
    public const string PreferenceKind = "preference", Theme = "preference/theme", Language = "preference/language", Panel = "preference/panel";
    const int DefaultWidth = 400, MinWidth = 220, MaxWidth = 1600;   // the default is the panel's token, 25rem
    sealed record Saved(string? Theme = null, string? Language = null, int? Width = null, Dictionary<string, string>? Tabs = null);

    static readonly string[] Themes = ["system", "light", "dark"], Languages = ["system", "en", "zh-Hans"];

    readonly FileStore store;
    readonly Evidence read;
    readonly RowFeed feed;

    public Preferences(string folder, TimeProvider clock)
    {
        store = new FileStore(folder);
        read = new Evidence("read", clock.GetUtcNow(), null);
        feed = new(clock.GetUtcNow().ToUnixTimeMilliseconds(), Held);
    }

    public string Kind => PreferenceKind;

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        lock (feed.Gate)   // read, judged and written at one moment
        {
            if (feed.Find(press.RowId) is not { } row || press.RowId is not (Theme or Language or Panel)) return Task.FromResult(Refuse("views.refused.row"));
            if (row.Id == Panel) return Task.FromResult(Keep(press, row));
            if (press.Verb != "set") return Task.FromResult(Refuse("views.refused.act"));
            if (press.Payload is not { ValueKind: JsonValueKind.Object } p || !p.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.String || v.GetString() is not { } picked || !row.Children.Contains(picked))
                return Task.FromResult(Refuse("views.refused.payload"));
            var value = picked[(row.Id.Length + 1)..];
            var held = store.Read<Saved>("preferences") ?? new Saved();
            store.Write("preferences", row.Id == Theme ? held with { Theme = value } : held with { Language = value });
            return Task.FromResult(new Answer(feed.Find(row.Id) ?? throw new KeyNotFoundException(row.Id), null));
        }
    }

    static Answer Refuse(string key) => new(null, new Words(key));

    /// <summary>The panel's width or the tab of one kind of place: a width outside the range or a pane the kind does not have is refused.</summary>
    Answer Keep(Press press, Row row)
    {
        if (press.Verb is not ("width" or "tab")) return Refuse("views.refused.act");
        string? Field(string name) => press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var held = store.Read<Saved>("preferences") ?? new Saved();
        if (press.Verb == "width")
        {
            if (!int.TryParse(Field("value"), out var width) || width is < MinWidth or > MaxWidth) return Refuse("views.refused.payload");
            held = held with { Width = width };
        }
        else
        {
            if (Field("kind") is not { } kind || !SessionRail.Panes.TryGetValue(kind, out var among) || Field("value") is not { } pane || !among.Contains(pane)) return Refuse("views.refused.payload");
            held = held with { Tabs = new(held.Tabs ?? []) { [kind] = pane } };
        }
        store.Write("preferences", held);
        return new Answer(feed.Find(row.Id) ?? throw new KeyNotFoundException(row.Id), null);
    }

    /// <summary>The rows from what is kept, which the feed sends where they differ from the last sent.</summary>
    List<Row> Held()
    {
        var held = store.Read<Saved>("preferences") ?? new Saved();
        return [.. Rows(Pick(held.Theme, Themes), Pick(held.Language, Languages)), .. PanelRows(held)];
    }

    static string Pick(string? kept, string[] among) => kept is not null && among.Contains(kept) ? kept : "system";

    IEnumerable<Row> Rows(string theme, string language)
    {
        foreach (var row in Setting("theme", Theme, "appearance", Themes, theme, o => Text.Of($"views.setting.theme.{o}"))) yield return row;
        foreach (var row in Setting("language", Language, "language", Languages, language, o => o switch { "en" => Text.Written("English"), "zh-Hans" => Text.Written("简体中文"), _ => Text.Of("views.setting.language.system") })) yield return row;
    }

    IEnumerable<Row> PanelRows(Saved held)
    {
        foreach (var (kind, panes) in SessionRail.Panes)
            yield return new Row($"{Panel}/tab/{kind}", "choice", 0, Text.Of("views.region"), null, RowState.Idle, null, null, null, [], read, [], Shape.Inline, "panel", null, null, held.Tabs?.GetValueOrDefault(kind) is { } kept && panes.Contains(kept) ? kept : panes[0]);
        yield return new Row(Panel, PreferenceKind, 0, Text.Of("views.region"), null, RowState.Idle, null, null, null, [], read, [.. SessionRail.Panes.Keys.Select(k => $"{Panel}/tab/{k}")], Shape.Item, "panel", Figures: new Dictionary<string, long> { ["width"] = held.Width ?? DefaultWidth });
    }

    IEnumerable<Row> Setting(string name, string id, string domain, string[] options, string value, Func<string, Text> title)
    {
        foreach (var option in options)
            yield return new Row($"{id}/{option}", "choice", 0, title(option), null, RowState.Idle, null, null, null, [], read, [], Shape.Inline, domain);
        var form = new FormSpec(new RowAction("set", new Words("views.act.set"), false), "value", new Words($"views.setting.{name}"), 0, "value", new Words($"views.setting.{name}.pick"), Initial: $"{id}/{value}");
        yield return new Row(id, PreferenceKind, 0, Text.Of($"views.setting.{name}"), Text.Of($"views.setting.{name}.hint"), RowState.Idle, null, null, null, [], read, [.. options.Select(o => $"{id}/{o}")], Shape.Setting, domain, null, form, value);
    }
}
