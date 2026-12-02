using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Kernel;

namespace Daoris.Plugins;

/// <summary>A plugin that speaks runs beside the Host on the one line peer (wire 1): `deliver` to it (a request with its id, the key it performs under,
/// its kind and body; or a fact it subscribes to, as its pointer: ids and codes only), `answer` and `emit` from it. Each start mints a `Plugin` actor of a family of its own,
/// bound to that process: what it emits is that actor's, its kinds prefixed `&lt;id&gt;/` (so never a core kind), and it ends only requests delivered
/// to it. It is started when something is due to it and ended when idle; its end, a crash among them, ends what it had open `Broken`. Its wire is
/// bounded: a plugin that lets its queue fill or a write overrun, writes a line past its bound, or sends too much in a second is ended `Broken`, and
/// nothing it does holds the Host. A secret its granted surface asks for is handed to it alone, as the reply to its `secret.read@1` request over its stdio,
/// never in its arguments, its environment or the journal (D389). Each value handed out, and at its start each value its granted surface names (so a copy
/// it kept is caught too), is known here in memory alone in every form it may be echoed in: as it is, URI-escaped, JSON-escaped, and in base64 at each of the
/// three byte offsets it can start at (`base64("user:" + value)` among them), cut to the six or more characters the value alone decides. Whatever the plugin
/// sends as free text (its answers' words, its rows, the subjects it emits, a method it names, its error stream) has each replaced by its marker
/// (`[secret github-token]`) before anything reads it, and a value cut across the end of one line of its error stream and the start of the next is caught
/// where each part is four characters or more. What the wire matches (a request's id, an outcome, a key, a kind, a secret's name) is never scrubbed, so a
/// short value cannot break it. Not caught: a value cut into smaller pieces, across more lines or across a frame's fields, or encoded another way.</summary>
public sealed partial class Plugins
{
    /// <summary>A request's answerer when a plugin answers it: `plugin:&lt;id&gt;`.</summary>
    public const string Answerer = "plugin:";
    /// <summary>The requests about a plugin's rows: what an entry of its `rows` section shows now (its answer carries `rows`), and a press on one of them.</summary>
    public const string RowsRead = "rows.read@1", RowsPress = "rows.press@1";
    static readonly TimeSpan RowsDeadline = TimeSpan.FromMinutes(1);

    /// <summary>The longest line a plugin may write, on either stream.</summary>
    const int MaxLine = 1 << 20;

    /// <summary>All a plugin inherits of the Host's environment: what Windows needs to start a program. Never a key, a token or a home.</summary>
    static readonly string[] Kept = ["SystemRoot", "PATH", "PATHEXT", "ComSpec"];
    /// <summary>What a host CLI needs to find the owner's own login (`gh auth login`, `az login`), given to a plugin whose granted surface names one in `cli`.</summary>
    static readonly string[] Profile = ["USERPROFILE", "HOMEDRIVE", "HOMEPATH", "APPDATA", "LOCALAPPDATA", "HOME"];
    /// <summary>A plugin's request for a secret by name, answered by its id with the value or a refusal that says why.</summary>
    public const string SecretRead = "secret.read@1";
    /// <summary>The fields of a frame the wire matches against what this unit knows; every other string a plugin sends is free text, scrubbed.</summary>
    static readonly string[] Matched = ["request", "outcome", "key", "kind", "name"];
    /// <summary>The shortest base64 cut of a value kept as one of its forms (a shorter one would match ordinary words), and the shortest part of a value cut
    /// across two lines of the error stream that is masked.</summary>
    const int Shortest = 6, Part = 4;

    sealed record Emitted(string Kind, string Subject);

    sealed class Running(string id, Actor actor, HeldProcess process, int queue)
    {
        public readonly string Id = id;
        public readonly Actor Actor = actor;
        public readonly HeldProcess Process = process;
        public readonly HashSet<string> Open = [];
        /// <summary>The messages its writer sends, in order: what is delivered to it, and the replies to its requests.</summary>
        public readonly Channel<JsonObject> Outbox = Channel.CreateBounded<JsonObject>(new BoundedChannelOptions(queue) { SingleReader = true });
        public LinePeer? Peer;
        /// <summary>Its end, once what it had open has ended.</summary>
        public Task Done = Task.CompletedTask;
        public CancellationTokenSource Rest = new();
        /// <summary>Why it was ended, once it was; what it says after is not heard.</summary>
        public string? Why;
        /// <summary>The second each count is in, and how many emits and lines to its error stream it sent in it.</summary>
        public (DateTimeOffset At, int Count) Emits, Said;
    }

    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    readonly Dictionary<string, Running> running = [];
    readonly Dictionary<string, FactLog<Emitted>> emitted = [];
    readonly Dictionary<string, IDisposable> heard = [];
    readonly Dictionary<string, (string Id, string Entry)> rowsAsked = [];   // each open request about a plugin's rows, and the entry it asks about
    readonly Dictionary<string, string> handed = new(StringComparer.Ordinal);   // each form of each secret's value known, and its name: in memory, never logged
    readonly CancellationTokenSource life = new();

    /// <summary>How many requests about plugins' rows this unit holds open, each with the entry it asks about.</summary>
    internal int RowsAsked
    {
        get { lock (gate) return rowsAsked.Count; }
    }

    /// <summary>Whether the plugin's process runs now.</summary>
    internal bool IsRunning(string id)
    {
        lock (gate) return running.ContainsKey(id);
    }

    public string Ask(string kind, RouteCall call, string subject, Actor asker, DateTimeOffset deadline)
    {
        if (kind is not (RouteCall.Perform or RouteCall.State)) throw Manifest.Refuse($"'{kind}' is not a route's request", "plugins.refused.route-kind", ("kind", kind));
        var slash = call.Route.IndexOf('/');
        if (slash <= 0) throw Manifest.Refuse($"'{call.Route}' is not <plugin>/<route>", "plugins.refused.route-name", ("route", call.Route));
        var id = call.Route[..slash];
        if (!Serving(id).Surface.ContainsKey("routes/" + call.Route[(slash + 1)..])) throw Manifest.Refuse($"the plugin {id} declares no route '{call.Route[(slash + 1)..]}'", "plugins.refused.route", ("plugin", id), ("route", call.Route[(slash + 1)..]));
        var request = options.Bus.Open(new Request(Answerer + id, deadline, subject), asker);
        var frame = new JsonObject { ["request"] = request, ["key"] = call.Key, ["kind"] = kind, ["subject"] = subject, ["actor"] = asker.Id, ["body"] = JsonSerializer.SerializeToNode(call, Web) };
        try { Deliver(id, frame, request); }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            options.Bus.End(request, Outcome.Broken, $"the plugin {id} could not be started: {e.Message}", self);
        }
        return request;
    }

    /// <summary>Asks each entry of its `rows` section for what it shows now, as this unit; only those entries show rows, so where it is off or not granted, or an
    /// update removed an entry, nothing more is shown of it and nothing is asked.</summary>
    void AskRows(string id)
    {
        IReadOnlyList<string> entries;
        try { entries = Serving(id).Of("rows"); }
        catch (PluginRefusedException) { entries = []; }
        served.Keep(id, entries);
        foreach (var entry in entries) OpenRows(id, entry, RowsRead, new JsonObject { ["name"] = entry }, self);
    }

    /// <summary>A press on one of its rows returns to the plugin as a request asked by the presser (the owner's actor, from the seat), with the row and the verb;
    /// its rows are asked again once the request ends, however it ends.</summary>
    internal void PressRow(string id, string entry, string row, string verb, Actor by)
    {
        Serving(id);
        var request = OpenRows(id, entry, RowsPress, new JsonObject { ["name"] = entry, ["row"] = row, ["verb"] = verb }, by);
        _ = options.Bus.WaitAsync(new Wait(Request: request), life.Token).ContinueWith(t => { if (t.IsCompletedSuccessfully) AskRows(id); }, TaskScheduler.Default);
    }

    string OpenRows(string id, string entry, string kind, JsonObject body, Actor asker)
    {
        var subject = "plugin/" + id;
        var request = options.Bus.Open(new Request(Answerer + id, options.Clock.Now + RowsDeadline, subject), asker);
        string[] asked;
        lock (gate) asked = [.. rowsAsked.Keys];
        var ended = asked.Where(a => options.Bus.Request(a)?.End is not null).ToList();   // one the bus ended unanswered (its deadline, the plugin's end) is let go
        lock (gate)
        {
            foreach (var gone in ended) rowsAsked.Remove(gone);
            rowsAsked[request] = (id, entry);
        }
        try { Deliver(id, new JsonObject { ["request"] = request, ["kind"] = kind, ["subject"] = subject, ["actor"] = asker.Id, ["body"] = body }, request); }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            options.Bus.End(request, Outcome.Broken, $"the plugin {id} could not be started: {e.Message}", self);
        }
        return request;
    }

    /// <summary>The plugin's emitted facts journaled, and its subscription while it is switched on and its surface granted, from its own cursor. Its handler
    /// returns at once and starts the plugin on its own, so the bus's bound applies to it.</summary>
    void Attach(string id)
    {
        lock (gate)
        {
            if (!emitted.ContainsKey(id)) options.Bus.Attach("plugins", emitted[id] = new FactLog<Emitted>(Path.Combine(options.Folder, "emitted"), id, options.Clock));
            if (heard.Remove(id, out var was)) was.Dispose();
            IReadOnlyList<string> kinds;
            try { kinds = Serving(id).Of("subscribes"); }
            catch (PluginRefusedException) { kinds = []; }
            if (kinds.Count > 0)
                heard[id] = options.Bus.Subscribe(new Subscriber("plugin." + id, kinds, (p, _) => Task.Run(() =>
                {
                    Serving(id);
                    Deliver(id, (JsonObject)JsonSerializer.SerializeToNode(p, Web)!, null);
                })));
        }
        rows.Refresh();
        options.Granted();
        AskRows(id);
    }

    /// <summary>One frame queued to the plugin's writer, its process started first where none runs. The rows are told after the lock, never under it: a
    /// refresh asks whether a plugin runs under the rows' own lock.</summary>
    void Deliver(string id, JsonObject frame, string? request)
    {
        Running r;
        bool started;
        lock (gate)
        {
            started = !running.TryGetValue(id, out var live);
            r = live ?? (running[id] = Start(id));
            if (request is not null) r.Open.Add(request);
            r.Rest.Cancel();
        }
        if (started) rows.Refresh();
        if (request is not null) Drop(r, request);
        Send(r, new JsonObject { ["method"] = "deliver", ["params"] = frame });
        Rest(r);
    }

    void Send(Running r, JsonObject message)
    {
        if (!r.Outbox.Writer.TryWrite(message)) Break(r, $"it read none of the last {options.Queue} frames it was sent");
    }

    Running Start(string id)
    {
        var manifest = Serving(id);
        foreach (var name in manifest.Of("secrets")) if (options.Secrets?.Read(name) is { } kept) Know(name, kept);   // a copy it kept is caught as well
        var (app, data) = (AppOf(id), DataOf(id));
        string Fill(string word) => word.Replace("${plugin}", app).Replace("${data}", data);
        var temp = Directory.CreateDirectory(Path.Combine(data, "temp")).FullName;
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["TEMP"] = temp, ["TMP"] = temp, ["DAORIS_PLUGIN_ID"] = id, ["DAORIS_PLUGIN_DATA"] = data, ["DAORIS_PLUGIN_WIRE"] = $"{Manifest.SpokenWire}",
        };
        foreach (var name in manifest.Of("cli").Count > 0 ? [.. Kept, .. Profile] : Kept) if (Environment.GetEnvironmentVariable(name) is { } value) environment[name] = value;
        var spec = new ProcessSpec(manifest.Program(app), [.. manifest.Command.Skip(1).Select(Fill)], data, environment, true, null) { MaxLine = MaxLine };
        var actor = options.Actors.Mint(ActorKind.Plugin, self, false, new ActorScope(Answerer + id));
        HeldProcess process;
        try { process = Held.Start(spec, Answerer + id); }
        catch
        {
            options.Actors.End(actor, "did not start");
            throw;
        }
        var r = new Running(id, actor, process, options.Queue);
        r.Peer = new LinePeer(process, (method, message) => Heard(r, method, message), words => options.Log(Scrub(words)));
        r.Done = r.Peer.Ended.ContinueWith(read => EndedAsync(r, read), TaskScheduler.Default).Unwrap();
        _ = Task.Run(() => WriteAsync(r));
        _ = Task.Run(async () =>
        {
            try
            {
                await foreach (var line in process.ErrorLines)
                {
                    if (!Within(ref r.Said)) { Break(r, $"it wrote more than {options.Rate} lines to its error stream in a second"); return; }
                    options.Log($"plugin {id}: {ScrubLine(line)}");
                }
            }
            catch (InvalidDataException e) { Break(r, $"its error stream: {e.Message}"); }
        });
        return r;
    }

    /// <summary>Writes the queued frames in order, each within the write bound: a write past it means the plugin stopped reading, and it is ended.</summary>
    async Task WriteAsync(Running r)
    {
        await foreach (var frame in r.Outbox.Reader.ReadAllAsync())
        {
            var write = Task.Run(() => r.Peer!.Send(frame));
            using var bound = new CancellationTokenSource();
            var finished = await Task.WhenAny(write, options.Clock.UntilAsync(options.Clock.Now + options.WriteBound, bound.Token));
            bound.Cancel();
            _ = write.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            if (finished != write) Break(r, $"it read nothing it was sent for {options.WriteBound.TotalSeconds:0} seconds");
            if (finished != write || write.IsFaulted) return;   // a process that no longer reads: its end ends what it had open
        }
    }

    /// <summary>Counts one more in the second it falls in; false past the rate.</summary>
    bool Within(ref (DateTimeOffset At, int Count) second)
    {
        lock (gate)
        {
            var now = options.Clock.Now;
            if (now - second.At >= TimeSpan.FromSeconds(1)) second = (now, 0);
            return ++second.Count <= options.Rate;
        }
    }

    /// <summary>A frame from the plugin, in the order it wrote them; one it may not send is refused and logged.</summary>
    void Heard(Running r, string method, JsonObject message)
    {
        lock (gate) if (r.Why is not null) return;
        var p = message["params"] is JsonObject sent ? new JsonObject(sent.Select(f => KeyValuePair.Create(f.Key, Matched.Contains(f.Key) ? f.Value?.DeepClone() : Scrubbed(f.Value)))) : null;
        if (method == SecretRead && message["id"] is JsonValue id)
        {
            var reply = new JsonObject { ["id"] = id.DeepClone() };
            try { reply["result"] = new JsonObject { ["value"] = Hand(r, LinePeer.Text(p?["name"]) ?? "") }; }
            catch (PluginRefusedException e)
            {
                reply["error"] = new JsonObject { ["code"] = -32001, ["message"] = e.Message };
                options.Log($"plugin {r.Id}: refused a secret: {Scrub(e.Message)}");
            }
            Send(r, reply);
            return;
        }
        var (request, kind, subject) = (LinePeer.Text(p?["request"]), LinePeer.Text(p?["kind"]), LinePeer.Text(p?["subject"]));
        if (method == "answer" && request is not null)
        {
            bool open;
            (string Id, string Entry) asked;
            lock (gate)
            {
                open = r.Open.Remove(request);
                if (!rowsAsked.Remove(request, out asked)) asked = default;
            }
            // The rows it answered with stand before its request ends, so whoever waits on the request reads them; an answer the bounds refuse changes nothing.
            if (open && asked is { Id: { } plugin, Entry: { } entry } && plugin == r.Id && p?["rows"] is JsonArray given && served.Take(plugin, entry, given, r.Actor, options.Bus.Request(request)?.Opened ?? options.Clock.Now) is { } refused)
                options.Log($"plugin {r.Id}: refused its rows for {entry}: {refused}");
            var outcome = Enum.TryParse<Outcome>(LinePeer.Text(p?["outcome"]), out var o) && Enum.IsDefined(o) ? o : Outcome.Broken;
            if (open) options.Bus.End(request, outcome, LinePeer.Text(p?["words"]) ?? "", r.Actor);
            else options.Log($"plugin {r.Id}: refused its answer to {Scrub(request)}, which is not open to it");
            Rest(r);
        }
        else if (method == "emit" && kind is not null && subject is not null && !kind.Contains('/') && kind.IndexOf('@') > 0 && !kind.EndsWith('@'))
        {
            if (!Within(ref r.Emits)) Break(r, $"it emitted more than {options.Rate} facts in a second");
            else lock (gate) emitted[r.Id].Append(new Emitted($"{r.Id}/{kind}", subject), new Envelope($"{r.Id}/{kind}", subject, r.Actor.Id));
        }
        else options.Log($"plugin {r.Id}: refused a frame it may not send: {Scrub($"{method} {kind}")}");
    }

    /// <summary>The secret's value for the plugin whose surface, switched on and granted, asks for it by name, its forms known from now on; refused, saying why,
    /// where it does not, or none can be read (not set, or the store will not read).</summary>
    string Hand(Running r, string name)
    {
        if (!Serving(r.Id).Surface.ContainsKey("secrets/" + name)) throw Manifest.Refuse($"the plugin {r.Id} was not granted the secret {name}: its manifest does not ask for it", "plugins.refused.secret", ("plugin", r.Id), ("name", name));
        var value = options.Secrets?.Read(name) ?? throw Manifest.Refuse($"the secret {name} that the plugin {r.Id} asks for cannot be read: it is not set, or the store will not read; see the Studio's Secrets", "plugins.refused.unset", ("plugin", r.Id), ("name", name));
        Know(name, value);
        return value;
    }

    /// <summary>Each form of the value is known from now on as its secret's.</summary>
    void Know(string name, string value)
    {
        lock (gate) foreach (var form in Forms(value).Where(f => f.Length > 0)) handed[form] = name;
    }

    /// <summary>The forms a value may be echoed in: as it is; URI-escaped (as .NET and as JavaScript's `encodeURIComponent` escape it); JSON-escaped (as
    /// JavaScript's `JSON.stringify` and as .NET write it); and in base64 at each of the three byte offsets it can start at, cut to the characters the value
    /// alone decides, where they are six or more.</summary>
    static IEnumerable<string> Forms(string value)
    {
        var uri = Uri.EscapeDataString(value);
        string[] plain = [value, uri, uri.Replace("%21", "!").Replace("%27", "'").Replace("%28", "(").Replace("%29", ")").Replace("%2A", "*"),
            JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString(), JsonEncodedText.Encode(value).ToString()];
        var bytes = Encoding.UTF8.GetBytes(value);
        return plain.Concat(Enumerable.Range(0, 3).Select(shift => (shift, from: (8 * shift + 5) / 6, to: 8 * (shift + bytes.Length) / 6)).Where(c => c.to - c.from >= Shortest)
            .Select(c => Convert.ToBase64String([.. new byte[c.shift], .. bytes])[c.from..c.to])).Distinct();
    }

    static string Marker(string name) => $"[secret {name}]";

    /// <summary>The words with each known form replaced by its secret's marker, the longest first.</summary>
    string Scrub(string words)
    {
        lock (gate)
            foreach (var (form, name) in handed.OrderByDescending(h => h.Key.Length)) words = words.Replace(form, Marker(name), StringComparison.Ordinal);
        return words;
    }

    /// <summary>A line of the error stream scrubbed; and where it ends with the start of a form, or begins with its end (a value cut across this line and the
    /// one before or after), that part too, where it is at least <see cref="Part"/> characters.</summary>
    string ScrubLine(string line)
    {
        line = Scrub(line);
        lock (gate)
            foreach (var (form, name) in handed)
            {
                if (Cut(line, form, true) is var head and > 0) line = line[..^head] + Marker(name);
                if (Cut(line, form, false) is var tail and > 0) line = Marker(name) + line[tail..];
            }
        return line;
    }

    /// <summary>The longest part of the form, shorter than it and at least <see cref="Part"/> characters, that the line ends with as its start (or begins with
    /// as its end); 0 where none.</summary>
    static int Cut(string line, string form, bool atEnd)
    {
        for (var k = Math.Min(form.Length - 1, line.Length); k >= Part; k--)
            if (atEnd ? line.AsSpan()[^k..].SequenceEqual(form.AsSpan(0, k)) : line.AsSpan(0, k).SequenceEqual(form.AsSpan()[^k..])) return k;
        return 0;
    }

    /// <summary>A copy of what the plugin sent as free text with every string in it scrubbed.</summary>
    JsonNode? Scrubbed(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(p.Key, Scrubbed(p.Value)))),
        JsonArray a => new JsonArray([.. a.Select(Scrubbed)]),
        JsonValue v when v.TryGetValue<string>(out var text) => JsonValue.Create(Scrub(text)),
        _ => node?.DeepClone(),
    };

    /// <summary>A request the bus ended by any way, its deadline among them, is no longer open to the plugin, so its idle end can come.</summary>
    void Drop(Running r, string request) => options.Bus.WaitAsync(new Wait(Request: request), life.Token).ContinueWith(t =>
    {
        if (!t.IsCompletedSuccessfully) return;
        lock (gate) if (!r.Open.Remove(request)) return;
        Rest(r);
    }, TaskScheduler.Default);

    /// <summary>With nothing open, the process is ended once it has had nothing for the idle span; a frame delivered meanwhile keeps it.</summary>
    void Rest(Running r)
    {
        CancellationTokenSource rest;
        lock (gate)
        {
            if (r.Open.Count > 0 || r.Why is not null) return;
            r.Rest.Cancel();
            rest = r.Rest = new CancellationTokenSource();
        }
        _ = options.Clock.UntilAsync(options.Clock.Now + options.Idle, rest.Token).ContinueWith(t =>
        {
            bool idle;
            lock (gate) idle = t.IsCompletedSuccessfully && r.Rest == rest && r.Open.Count == 0;
            if (idle) Stop(r, "idle");   // this process, never one started after it
        }, TaskScheduler.Default);
    }

    /// <summary>Ends the plugin's process now for <paramref name="why"/>, what it had open ending Broken with it. It never waits, so the plugin's own
    /// reader and writer may call it.</summary>
    void Break(Running r, string why)
    {
        lock (gate)
        {
            if (r.Why is not null) return;
            r.Why = why;
            if (running.GetValueOrDefault(r.Id) == r) running.Remove(r.Id);
            r.Rest.Cancel();
        }
        options.Log($"plugin {r.Id}: ended: {why}");
        _ = r.Process.EndTreeAsync();
    }

    /// <summary>Ends the plugin's process, if one runs, and waits for its end.</summary>
    void Stop(string id, string why)
    {
        Running? r;
        lock (gate) r = running.GetValueOrDefault(id);
        if (r is not null) Stop(r, why);
    }

    void Stop(Running r, string why)
    {
        Break(r, why);
        r.Done.Wait(TimeSpan.FromSeconds(30));
    }

    /// <summary>Its wire ended: the process is ended too (a wire can end while it lives, its output past its bound or a frame it could not read), then
    /// what it had open ends Broken.</summary>
    async Task EndedAsync(Running r, Task<int> read)
    {
        lock (gate) r.Why ??= read.IsFaulted ? read.Exception!.GetBaseException().Message : null;
        await r.Process.EndTreeAsync();
        var code = await r.Process.Exited;
        string[] open;
        lock (gate)
        {
            if (running.GetValueOrDefault(r.Id) == r) running.Remove(r.Id);
            r.Rest.Cancel();
            open = [.. r.Open];
            r.Open.Clear();
        }
        r.Outbox.Writer.TryComplete();
        foreach (var request in open) options.Bus.End(request, Outcome.Broken, $"the plugin {r.Id} ended ({r.Why ?? $"exit code {code}"}) before it answered", self);
        options.Actors.End(r.Actor, r.Why ?? $"exited with code {code}");
        rows.Refresh();
    }

    /// <summary>Ends every subscription and every process.</summary>
    public async ValueTask DisposeAsync()
    {
        string[] ids;
        lock (gate)
        {
            life.Cancel();
            foreach (var subscription in heard.Values) subscription.Dispose();
            heard.Clear();
            ids = [.. running.Keys];
        }
        await Task.WhenAll(ids.Select(id => Task.Run(() => Stop(id, "the host ended"))));
    }
}
