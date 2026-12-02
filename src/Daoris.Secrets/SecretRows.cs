using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Secrets;

/// <summary>Kind `secret`, the Studio's Secrets section: `composer/secret`, the form that keeps a secret (its name, and its value through a masked field), and
/// one row a secret (`secret/&lt;name&gt;`) that says only its name, when it was set (its `Since`, which the window draws in the reader's own time) and what
/// it is granted to, a form of its own whose masked field replaces the value, and *Forget*, a held press, which nothing undoes. While the store will not read,
/// one row alone (`secrets/store`) says so, with *Start over*, a held press. Every press is the owner's alone; a value is read from the press as it was typed
/// (only a name is trimmed) and goes to the store, never into a row or a refusal; each change is told to the plugins. Words in `Words.json`.</summary>
sealed class SecretRows(Secrets secrets, SecretOptions options) : IRowSource
{
    public const string Composer = "composer/secret", Prefix = "secret/", Store = "secrets/store";

    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly DateTimeOffset start = options.Clock.Now;
    Dictionary<string, (string Shows, Row Row)> shown = [];   // each row, and what it shows, which a refresh compares
    long version;

    public string Kind => "secret";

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
        if (press.By?.Kind != ActorKind.Owner) return Refuse("secrets.refused.owner");
        string? Field(string key) => press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var (row, verb, name) = (press.RowId, press.Verb, (string?)null);
        if (row == Store && verb == "start-over")
        {
            if (!secrets.StartOver(options.Clock.Now)) return Refuse("secrets.refused.aside");
        }
        else if (secrets.List() is not { } kept) return Refuse("secrets.refused.unread");
        else if (row == Composer && verb == "set" || row.StartsWith(Prefix, StringComparison.Ordinal) && verb is "replace" or "forget" && kept.Any(s => Prefix + s.Name == row))
        {
            name = row == Composer ? Field("name")?.Trim() ?? "" : row[Prefix.Length..];
            if (!ISecrets.Named(name)) return Refuse("secrets.refused.name");
            if (verb != "forget" && string.IsNullOrWhiteSpace(Field("value"))) return Refuse("secrets.refused.value");
            if (!(verb == "forget" ? secrets.Forget(name) : secrets.Set(name, Field("value")!, options.Clock.Now))) return Refuse("secrets.refused.unread");
        }
        else return Refuse("secrets.refused.verb");
        Refresh();
        if (name is not null) options.Changed(name);
        lock (gate) return Task.FromResult(new Answer(shown.GetValueOrDefault(row).Row ?? shown.Values.First().Row, null));
    }

    static Task<Answer> Refuse(string key) => Task.FromResult(new Answer(null, new Words(key)));

    /// <summary>Reads the store and the grants again and tells the watchers each row that changed, and each that is gone.</summary>
    public void Refresh()
    {
        lock (gate)
        {
            var now = new Dictionary<string, (string, Row)>();
            void Put(Row fresh)
            {
                var shows = JsonSerializer.Serialize(fresh);
                if (shown.TryGetValue(fresh.Id, out var was) && was.Shows == shows) now[fresh.Id] = was;
                else Send(new Upserted((now[fresh.Id] = (shows, fresh with { Version = ++version })).Item2));
            }
            var kept = secrets.List();
            if (kept is null)
                Put(new Row(Store, Kind, 0, Text.Of("secrets.store.unread"), Text.Of("secrets.store.unread.hint"), RowState.Failed, null, null, null,
                    [new Act("start-over", new Words("secrets.act.start-over"), true)], new Evidence("read", start, null), []));
            else Put(new Row(Composer, "composer", 0, Text.Of("secrets.composer"), Text.Of("secrets.composer.hint"), RowState.Idle, null, null, null, [], new Evidence("read", start, null), [],
                Shape.Form, Form: new FormSpec(new Act("set", new Words("secrets.act.set"), false), "name", new Words("secrets.form.name"), Secret: "value", SecretLabel: new Words("secrets.form.value"))));
            foreach (var (name, set) in kept ?? [])
            {
                var granted = options.GrantedTo(name);
                var detail = granted.Count == 0 ? Text.Of("secrets.row.alone") : Text.Of("secrets.row", new Dictionary<string, string> { ["granted"] = string.Join("; ", granted) });
                Put(new Row(Prefix + name, Kind, 0, Text.Written(name), detail, RowState.Idle, null, set, null, [new Act("forget", new Words("secrets.act.forget"), true)],
                    new Evidence("read", set, null), [], Shape.Form, name, Form: new FormSpec(new Act("replace", new Words("secrets.act.replace"), false), "value", new Words("secrets.form.new"), 0,
                        Secret: "value", SecretLabel: new Words("secrets.form.new"))));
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
