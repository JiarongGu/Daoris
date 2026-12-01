using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The owner's window preferences, which this unit owns because the window is what they are about: the theme (system, light, dark) and the language of the chrome
/// (the system's, English, Chinese), kept in `preferences.json` in Views' folder. Each is a setting row (kind `preference`, its pick the options as rows, its `Class` the
/// value held) that every place carries, so the page applies it before it draws. A press sets it at once; nothing else writes it, and no other store holds it.</summary>
sealed class Preferences : IRowSource
{
    public const string PreferenceKind = "preference", Theme = "preference/theme", Language = "preference/language";
    sealed record Saved(string? Theme = null, string? Language = null);

    static readonly string[] Themes = ["system", "light", "dark"], Languages = ["system", "en", "zh-Hans"];

    readonly FileStore store;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Signature, Row Row)> sent = [];
    readonly Evidence read;
    long changes;

    public Preferences(string folder, IClock clock)
    {
        store = new FileStore(folder);
        read = new Evidence("read", clock.Now, null);
        changes = clock.Now.ToUnixTimeMilliseconds();
    }

    public string Kind => PreferenceKind;

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Send();
            snapshot = [.. sent.Values.Select(s => s.Row)];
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
        lock (gate)
        {
            Send();
            if (!sent.TryGetValue(press.RowId, out var found) || press.RowId is not (Theme or Language)) return Task.FromResult(Refuse("views.refused.row"));
            var row = found.Row;
            if (press.Verb != "set") return Task.FromResult(Refuse("views.refused.act"));
            if (press.Payload is not { ValueKind: JsonValueKind.Object } p || !p.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.String || v.GetString() is not { } picked || !row.Children.Contains(picked))
                return Task.FromResult(Refuse("views.refused.payload"));
            var value = picked[(row.Id.Length + 1)..];
            var held = store.Read<Saved>("preferences") ?? new Saved();
            store.Write("preferences", row.Id == Theme ? held with { Theme = value } : held with { Language = value });
            Send();
            return Task.FromResult(new Answer(sent[row.Id].Row, null));
        }
    }

    static Answer Refuse(string key) => new(null, new Words(key));

    /// <summary>The rows from what is kept; each that differs from the last sent goes to the watchers with a higher version.</summary>
    void Send()
    {
        var held = store.Read<Saved>("preferences") ?? new Saved();
        foreach (var fresh in Rows(Pick(held.Theme, Themes), Pick(held.Language, Languages)))
        {
            var signature = JsonSerializer.Serialize(fresh);
            if (sent.TryGetValue(fresh.Id, out var last) && last.Signature == signature) continue;
            var row = fresh with { Version = sent.ContainsKey(fresh.Id) ? ++changes : changes };
            sent[row.Id] = (signature, row);
            foreach (var watcher in watchers) watcher.Writer.TryWrite(new Upserted(row));
        }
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
        var form = new FormSpec(new Act("set", new Words("views.act.set"), false), "value", new Words($"views.setting.{name}"), 0, "value", new Words($"views.setting.{name}.pick"), Initial: $"{id}/{value}");
        yield return new Row(id, PreferenceKind, 0, Text.Of($"views.setting.{name}"), Text.Of($"views.setting.{name}.hint"), RowState.Idle, null, null, null, [], read, [.. options.Select(o => $"{id}/{o}")], Shape.Setting, domain, null, form, value);
    }
}
