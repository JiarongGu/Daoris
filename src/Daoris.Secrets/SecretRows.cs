using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Secrets;

/// <summary>Kind `secret`, the Studio's Secrets section: `composer/secret`, the form that keeps a secret (its name, and its value through a masked field), and
/// one row a secret (`secret/&lt;name&gt;`) that says only its name, when it was set and what it is granted to, a form of its own whose masked field replaces
/// the value, and *Forget*, a held press, which nothing undoes. Every press is the owner's alone; a value is read from the press and goes to the store, never
/// into a row or a refusal. Words in `Words.json`.</summary>
sealed class SecretRows(Secrets secrets, SecretOptions options) : IRowSource
{
    public const string Composer = "composer/secret", Prefix = "secret/";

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
        string? Field(string key) => press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            && v.GetString()!.Trim() is { Length: > 0 } said ? said : null;
        var name = press.RowId == Composer ? Field("name") : press.RowId.StartsWith(Prefix, StringComparison.Ordinal) ? press.RowId[Prefix.Length..] : null;
        var known = name is not null && secrets.List().Any(s => s.Name == name);
        if (press is { RowId: Composer, Verb: "set" } || known && press.Verb == "replace")
        {
            if (name is null || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) return Refuse("secrets.refused.name");
            if (Field("value") is not { } value) return Refuse("secrets.refused.value");
            secrets.Set(name, value, options.Clock.Now);
        }
        else if (known && press.Verb == "forget") secrets.Forget(name!);
        else return Refuse("secrets.refused.verb");
        Refresh();
        lock (gate) return Task.FromResult(new Answer(shown.GetValueOrDefault(press.RowId).Row ?? shown[Composer].Row, null));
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
            Put(new Row(Composer, "composer", 0, Text.Of("secrets.composer"), Text.Of("secrets.composer.hint"), RowState.Idle, null, null, null, [], new Evidence("read", start, null), [],
                Shape.Form, Form: new FormSpec(new Act("set", new Words("secrets.act.set"), false), "name", new Words("secrets.form.name"), Secret: "value", SecretLabel: new Words("secrets.form.value"))));
            foreach (var (name, set) in secrets.List())
            {
                var at = new Dictionary<string, string> { ["at"] = set.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) };
                var granted = options.GrantedTo(name);
                var detail = granted.Count == 0 ? Text.Of("secrets.row.alone", at) : Text.Of("secrets.row", new Dictionary<string, string>(at) { ["granted"] = string.Join("; ", granted) });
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
