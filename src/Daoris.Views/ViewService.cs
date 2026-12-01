using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The views service: it merges the units' row sources into one picture and serves a place from it to a seat, a snapshot then changes.
/// It judges nothing. A press gets its actor from the channel the seat was opened on and goes to the unit that owns the row's kind.
/// Its own state is the owner's seen mark: the moment the window last closed, which "finished since you left" reads.</summary>
public sealed class ViewService : IDisposable
{
    readonly IReadOnlyList<IRowSource> sources;
    readonly FactLog<string> seen;
    readonly IClock clock;
    readonly Action afterPress;
    readonly Action<string> log;
    readonly CancellationTokenSource life = new();
    readonly object gate = new();
    readonly Dictionary<string, Row> known = [];
    readonly Dictionary<string, (string Signature, long Version)> made = [];
    TaskCompletionSource pulse = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ViewService(IReadOnlyList<IRowSource> sources, string folder, IClock clock, Action afterPress, Action<string> log)
    {
        this.sources = sources;
        this.clock = clock;
        this.afterPress = afterPress;
        this.log = log;
        Directory.CreateDirectory(folder);
        seen = new FactLog<string>(folder, "seen", clock);
        foreach (var source in sources) _ = Task.Run(() => WatchAsync(source));
    }

    async Task WatchAsync(IRowSource source)
    {
        try
        {
            await foreach (var change in source.Watch(life.Token))
            {
                lock (gate)
                {
                    if (change is Upserted u && (!known.TryGetValue(u.Row.Id, out var last) || last.Version < u.Row.Version)) known[u.Row.Id] = u.Row;
                    else if (change is Removed r && known.TryGetValue(r.Id, out var gone) && gone.Version <= r.Version) known.Remove(r.Id);
                    else continue;
                    var done = pulse;
                    pulse = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    done.SetResult();
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { log($"views: {source.Kind} stopped watching: {e.Message}"); }
    }

    /// <summary>Completes when some unit's rows next change.</summary>
    Task Changed() { lock (gate) return pulse.Task; }

    /// <summary>The place as rows by id: a root, its sections, the rows chosen for them and what those name as children. A row Views makes
    /// takes a version that rises whenever what it holds changes.</summary>
    Dictionary<string, Row> Compose(string place, DateTimeOffset since)
    {
        lock (gate)
        {
            var sections = HomePlace.Sections(known.Values, since);
            var rows = new Dictionary<string, Row>();
            void Take(string id)
            {
                if (rows.ContainsKey(id) || !known.TryGetValue(id, out var row)) return;
                rows[id] = row;
                foreach (var child in row.Children) Take(child);
            }
            Row Make(string id, string title, IReadOnlyList<string> children, string kind)
            {
                var signature = string.Join('|', children);
                var version = made.TryGetValue(id, out var last) ? last.Signature == signature ? last.Version : last.Version + 1 : 1;
                made[id] = (signature, version);
                return new Row(id, kind, version, Text.Of(title), null, RowState.Idle, null, null, null, [], new Evidence("measured", clock.Now, null), children);
            }
            foreach (var (id, title) in HomePlace.Titles)
            {
                foreach (var member in sections[id]) Take(member);
                rows[id] = Make(id, title, sections[id], "section");
            }
            rows["place/home"] = Make("place/home", "views.place.home", [.. HomePlace.Titles.Select(t => t.Id)], "place");
            return rows;
        }
    }

    /// <summary>A press: the owner's only; the row's own unit judges it and answers.</summary>
    public async Task<Answer> PressAsync(Actor by, Press press, CancellationToken ct)
    {
        if (by.Kind != ActorKind.Owner) return new Answer(null, new Words("views.refused.channel"));
        Row? row;
        lock (gate) known.TryGetValue(press.RowId, out row);
        if (row is null) return new Answer(null, new Words("views.refused.row"));
        var source = sources.FirstOrDefault(s => s.Kind == row.Kind);
        if (source is null) return new Answer(null, new Words("views.refused.acts"));
        var answer = await source.PressAsync(press, ct);
        afterPress();
        return answer;
    }

    /// <summary>The owner's seat: lines in from the shell, lines out to it. `typed` runs a typed press (a verb and its words) and says what it came to.
    /// Returns when the shell closes its end; the owner's seen mark moves then.</summary>
    public async Task ServeSeatAsync(Stream fromShell, Stream toShell, Actor owner, Func<string[], CancellationToken, Task<string>> typed, CancellationToken ct)
    {
        var since = seen.Read().Select(e => e.At).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
        var session = new Session(this, new StreamWriter(toShell, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" }, since);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, life.Token);
        var pushing = session.PushAsync(stop.Token);
        try
        {
            var reader = new StreamReader(fromShell, Encoding.UTF8);
            var handling = new List<Task>();
            while (await reader.ReadLineAsync(stop.Token) is { } line)
            {
                handling.Add(session.HandleAsync(line, owner, typed, stop.Token));
                handling.RemoveAll(t => t.IsCompleted);
            }
            await Task.WhenAll(handling);
        }
        catch (OperationCanceledException) { }
        finally
        {
            stop.Cancel();
            await pushing;
            seen.Append("left");
        }
    }

    public void Dispose() => life.Cancel();

    sealed class Session(ViewService views, StreamWriter output, DateTimeOffset since)
    {
        readonly SemaphoreSlim writing = new(1, 1);
        readonly Dictionary<string, long> sent = [];
        string? place;
        long seq;

        async Task WriteAsync(object message, CancellationToken ct)
        {
            await writing.WaitAsync(ct);
            try { await output.WriteLineAsync(JsonSerializer.Serialize(message, message.GetType(), Messages.Json)); }
            finally { writing.Release(); }
        }

        public async Task HandleAsync(string line, Actor owner, Func<string[], CancellationToken, Task<string>> typed, CancellationToken ct)
        {
            int n = 0;
            try
            {
                var node = JsonNode.Parse(line)!;
                switch ((string?)node["type"])
                {
                    case OpenMsg.Kind:
                        var open = node.Deserialize<OpenMsg>(Messages.Json)!;
                        if (open.Place != "home") { await WriteAsync(new RefusalMsg(0, new Words("views.refused.place")), ct); return; }
                        await SnapshotAsync(open.Place, ct);
                        break;
                    case PressMsg.Kind:
                        var press = node.Deserialize<PressMsg>(Messages.Json)!;
                        n = press.N;
                        var answer = await views.PressAsync(owner, new Press(press.Row, press.Verb, press.Payload, press.Version), ct);
                        await WriteAsync(answer.Row is { } row ? new AnswerMsg(n, row) : new RefusalMsg(n, answer.Refusal!), ct);
                        break;
                    case VerbMsg.Kind:
                        var verb = node.Deserialize<VerbMsg>(Messages.Json)!;
                        n = verb.N;
                        try { await WriteAsync(new ReplyMsg(n, true, await typed([.. verb.Words], ct)), ct); }
                        catch (Exception e) when (e is not OperationCanceledException) { await WriteAsync(new ReplyMsg(n, false, e.Message), ct); }
                        break;
                }
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or NullReferenceException) { views.log($"views: a message was not read: {e.Message}"); }
            catch (OperationCanceledException) { }
        }

        async Task SnapshotAsync(string name, CancellationToken ct)
        {
            await writing.WaitAsync(ct);
            try
            {
                var rows = views.Compose(name, since);
                place = name;
                sent.Clear();
                foreach (var row in rows.Values) sent[row.Id] = row.Version;
                await output.WriteLineAsync(JsonSerializer.Serialize(new SnapshotMsg(name, ++seq, [.. rows.Values]), Messages.Json));
            }
            finally { writing.Release(); }
        }

        /// <summary>Each time a unit's rows change, what differs from what was sent is sent as one change.</summary>
        public async Task PushAsync(CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var next = views.Changed();   // taken before the rows are read, so a change during the read is not missed
                    await writing.WaitAsync(ct);
                    try
                    {
                        if (place is not null)
                        {
                            var rows = views.Compose(place, since);
                            var upsert = rows.Values.Where(r => !sent.TryGetValue(r.Id, out var v) || v < r.Version).ToList();
                            var remove = sent.Where(s => !rows.ContainsKey(s.Key)).Select(s => new Gone(s.Key, s.Value + 1)).ToList();
                            if (upsert.Count > 0 || remove.Count > 0)
                            {
                                foreach (var row in upsert) sent[row.Id] = row.Version;
                                foreach (var gone in remove) sent.Remove(gone.Id);
                                await output.WriteLineAsync(JsonSerializer.Serialize(new ChangeMsg(++seq, upsert, remove), Messages.Json));
                            }
                        }
                    }
                    finally { writing.Release(); }
                    await next.WaitAsync(ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }   // the shell has gone
        }
    }
}
