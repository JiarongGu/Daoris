using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>Root's window preferences, which this unit owns because the window is what they are about: the theme (system, light, dark) and the language of the chrome
/// (the system's, English, Chinese), kept in `preferences.json` in Views' folder. Each is a setting row (kind `preference`, its pick the options as rows, its `Class` the
/// value held) that every place carries, so the page applies it before it draws. A press sets it at once; nothing else writes it, and no other store holds it.</summary>
sealed class Preferences : IRowSource
{
    public const string PreferenceKind = "preference", Theme = "preference/theme", Language = "preference/language", Notify = "preference/notify.";
    sealed record Saved(string? Theme = null, string? Language = null, Dictionary<string, string>? Notify = null);

    static readonly string[] Themes = ["system", "light", "dark"], Languages = ["system", "en", "zh-Hans"], Switches = ["on", "off"], Kinds = ["permission", "question", "finished", "sound"];

    readonly FileStore store;
    readonly Evidence read;
    readonly RowFeed feed;

    public Preferences(string folder, IClock clock)
    {
        store = new FileStore(folder);
        read = new Evidence("read", clock.Now, null);
        feed = new(clock.Now.ToUnixTimeMilliseconds(), Held);
    }

    public string Kind => PreferenceKind;

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        lock (feed.Gate)   // read, judged and written at one moment
        {
            if (feed.Find(press.RowId) is not { } row || !(press.RowId is Theme or Language || press.RowId.StartsWith(Notify, StringComparison.Ordinal))) return Task.FromResult(Refuse("views.refused.row"));
            if (press.Verb != "set") return Task.FromResult(Refuse("views.refused.act"));
            if (press.Payload is not { ValueKind: JsonValueKind.Object } p || !p.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.String || v.GetString() is not { } picked || !row.Children.Contains(picked))
                return Task.FromResult(Refuse("views.refused.payload"));
            var value = picked[(row.Id.Length + 1)..];
            var held = store.Read<Saved>("preferences") ?? new Saved();
            store.Write("preferences", row.Id == Theme ? held with { Theme = value } : row.Id == Language ? held with { Language = value } : held with { Notify = new(held.Notify ?? []) { [row.Id[Notify.Length..]] = value } });
            return Task.FromResult(new Answer(feed.Find(row.Id) ?? throw new KeyNotFoundException(row.Id), null));
        }
    }

    static Answer Refuse(string key) => new(null, new Words(key));

    /// <summary>The rows from what is kept, which the feed sends where they differ from the last sent.</summary>
    List<Row> Held()
    {
        var held = store.Read<Saved>("preferences") ?? new Saved();
        return [.. Rows(Pick(held.Theme, Themes), Pick(held.Language, Languages)), .. Kinds.SelectMany(k => Setting($"notify.{k}", $"{Notify}{k}", "notifications", Switches, held.Notify?.GetValueOrDefault(k) is "off" ? "off" : "on", o => Text.Of($"views.setting.{o}")))];
    }

    static string Pick(string? kept, string[] among) => kept is not null && among.Contains(kept) ? kept : "system";

    IEnumerable<Row> Rows(string theme, string language)
    {
        foreach (var row in Setting("theme", Theme, "appearance", Themes, theme, o => Text.Of($"views.setting.theme.{o}"))) yield return row;
        foreach (var row in Setting("language", Language, "language", Languages, language, o => o switch { "en" => Text.Written("English"), "zh-Hans" => Text.Written("简体中文"), _ => Text.Of("views.setting.language.system") })) yield return row;
    }

    IEnumerable<Row> Setting(string name, string id, string domain, string[] options, string value, Func<string, Text> title)
    {
        foreach (var option in options)
            yield return new Row($"{id}/{option}", "choice", 0, title(option), null, RowState.Idle, null, null, null, [], read, [], Shape.Line, domain);
        var form = new FormSpec(new Act("set", new Words("views.act.set"), false), "value", new Words($"views.setting.{name}"), 0, "value", new Words(name.StartsWith("notify.", StringComparison.Ordinal) ? "views.setting.notify.pick" : $"views.setting.{name}.pick"), Initial: $"{id}/{value}");
        yield return new Row(id, PreferenceKind, 0, Text.Of($"views.setting.{name}"), name.StartsWith("notify.", StringComparison.Ordinal) ? null : Text.Of($"views.setting.{name}.hint"), RowState.Idle, null, null, null, [], read, [.. options.Select(o => $"{id}/{o}")], Shape.Setting, domain, null, form, value);
    }
}
