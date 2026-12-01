using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;

namespace Daoris.Plugins;

/// <summary>A plugin that speaks runs beside the Host on the one line peer (wire 1): `deliver` to it (a request with its id, the plugin's idempotency key,
/// or a fact it subscribes to, as its pointer: ids and codes only), `answer` and `emit` from it. Each start mints a `Plugin` actor of a family of its own,
/// bound to that process: what it emits is that actor's, its kinds prefixed `&lt;id&gt;/` (so never a core kind), and it ends only requests delivered
/// to it. It is started when something is due to it and ended when idle; its end, a crash among them, ends what it had open `Broken`.</summary>
public sealed partial class Plugins
{
    /// <summary>A request's answerer when a plugin answers it: `plugin:&lt;id&gt;`.</summary>
    public const string Answerer = "plugin:";

    sealed record Emitted(string Kind, string Subject);

    sealed class Running(string id, Actor actor, HeldProcess process)
    {
        public readonly string Id = id;
        public readonly Actor Actor = actor;
        public readonly HeldProcess Process = process;
        public readonly HashSet<string> Open = [];
        public LinePeer? Peer;
        /// <summary>Its end, once what it had open has ended.</summary>
        public Task Done = Task.CompletedTask;
        public CancellationTokenSource Rest = new();
        public string? Why;
    }

    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    readonly Dictionary<string, Running> running = [];
    readonly Dictionary<string, FactLog<Emitted>> emitted = [];
    readonly Dictionary<string, IDisposable> heard = [];

    /// <summary>Whether the plugin's process runs now.</summary>
    internal bool IsRunning(string id)
    {
        lock (gate) return running.ContainsKey(id);
    }

    public string Perform(RouteCall call, string subject, Actor asker, DateTimeOffset deadline)
    {
        var slash = call.Route.IndexOf('/');
        if (slash <= 0) throw Manifest.Refuse($"'{call.Route}' is not <plugin>/<route>");
        var id = call.Route[..slash];
        if (!Served(id).Surface.ContainsKey("routes/" + call.Route[(slash + 1)..])) throw Manifest.Refuse($"the plugin {id} declares no route '{call.Route[(slash + 1)..]}'");
        var request = options.Bus.Open(new Request(Answerer + id, deadline, subject), asker);
        try { Deliver(id, new JsonObject { ["request"] = request, ["kind"] = "route.perform@1", ["subject"] = subject, ["body"] = JsonSerializer.SerializeToNode(call, Web) }, request); }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            options.Bus.End(request, Outcome.Broken, $"the plugin {id} could not be started: {e.Message}", self);
        }
        return request;
    }

    /// <summary>The plugin's emitted facts journaled, and its subscription while it is switched on and its surface granted, from its own cursor.</summary>
    void Attach(string id)
    {
        lock (gate)
        {
            if (!emitted.ContainsKey(id)) options.Bus.Attach("plugins", emitted[id] = new FactLog<Emitted>(Path.Combine(options.Folder, "emitted"), id, options.Clock));
            if (heard.Remove(id, out var was)) was.Dispose();
            IReadOnlyList<string> kinds;
            try { kinds = Served(id).Of("subscribes"); }
            catch (PluginRefusedException) { kinds = []; }
            if (kinds.Count > 0)
                heard[id] = options.Bus.Subscribe(new Subscriber("plugin." + id, kinds, (p, _) =>
                {
                    Served(id);
                    Deliver(id, (JsonObject)JsonSerializer.SerializeToNode(p, Web)!, null);
                    return Task.CompletedTask;
                }));
        }
        rows.Refresh();
    }

    /// <summary>One frame to the plugin's process, started first where none runs.</summary>
    void Deliver(string id, JsonObject frame, string? request)
    {
        Running r;
        lock (gate)
        {
            r = running.TryGetValue(id, out var live) ? live : running[id] = Start(id);
            if (request is not null) r.Open.Add(request);
            r.Rest.Cancel();
        }
        try { r.Peer!.Notify("deliver", frame); }
        catch (IOException) { }   // a process that no longer reads: its end ends the request
        Rest(r);
    }

    Running Start(string id)
    {
        var manifest = Served(id);
        var (app, data) = (AppOf(id), DataOf(id));
        string Fill(string word) => word.Replace("${plugin}", app).Replace("${data}", data);
        var spec = new ProcessSpec(Fill(manifest.Command[0]), [.. manifest.Command.Skip(1).Select(Fill)], data,
            new Dictionary<string, string?> { ["DAORIS_PLUGIN_ID"] = id, ["DAORIS_PLUGIN_DATA"] = data }, false, null);
        var actor = options.Actors.Mint(ActorKind.Plugin, self, false, new ActorScope(Answerer + id));
        HeldProcess process;
        try { process = options.Held.Start(spec, Answerer + id); }
        catch
        {
            options.Actors.End(actor, "did not start");
            throw;
        }
        var r = new Running(id, actor, process);
        r.Peer = new LinePeer(process, (method, message) => Heard(r, method, message));
        r.Done = r.Peer.Ended.ContinueWith(t => Ended(r, t.IsCompletedSuccessfully ? t.Result : -1), TaskScheduler.Default);
        _ = Task.Run(async () => { await foreach (var line in process.ErrorLines) options.Log($"plugin {id}: {line}"); });
        rows.Refresh();
        return r;
    }

    /// <summary>A frame from the plugin, in the order it wrote them; one it may not send is refused and logged.</summary>
    void Heard(Running r, string method, JsonObject message)
    {
        var p = message["params"] as JsonObject;
        var (request, kind, subject) = (LinePeer.Text(p?["request"]), LinePeer.Text(p?["kind"]), LinePeer.Text(p?["subject"]));
        if (method == "answer" && request is not null)
        {
            bool delivered;
            lock (gate) delivered = r.Open.Remove(request);
            var outcome = Enum.TryParse<Outcome>(LinePeer.Text(p?["outcome"]), out var o) && Enum.IsDefined(o) ? o : Outcome.Broken;
            if (delivered) options.Bus.End(request, outcome, LinePeer.Text(p?["words"]) ?? "", r.Actor);
            else options.Log($"plugin {r.Id}: refused its answer to {request}, which was never delivered to it");
            Rest(r);
        }
        else if (method == "emit" && kind is not null && subject is not null && !kind.Contains('/') && kind.IndexOf('@') > 0 && !kind.EndsWith('@'))
            lock (gate) emitted[r.Id].Append(new Emitted($"{r.Id}/{kind}", subject), new Envelope($"{r.Id}/{kind}", subject, r.Actor.Id));
        else options.Log($"plugin {r.Id}: refused a frame it may not send: {method} {kind}");
    }

    /// <summary>With nothing open, the process is ended once it has had nothing for the idle span; a frame delivered meanwhile keeps it.</summary>
    void Rest(Running r)
    {
        CancellationTokenSource rest;
        lock (gate)
        {
            if (r.Open.Count > 0) return;
            r.Rest.Cancel();
            rest = r.Rest = new CancellationTokenSource();
        }
        _ = options.Clock.UntilAsync(options.Clock.Now + options.Idle, rest.Token).ContinueWith(t =>
        {
            bool idle;
            lock (gate) idle = t.IsCompletedSuccessfully && r.Rest == rest && r.Open.Count == 0;
            if (idle) Stop(r.Id, "idle");
        }, TaskScheduler.Default);
    }

    /// <summary>Ends the plugin's process, if one runs; its end ends what it had open.</summary>
    void Stop(string id, string why)
    {
        Running? r;
        lock (gate)
        {
            if (!running.Remove(id, out r)) return;
            r.Why = why;
            r.Rest.Cancel();
        }
        r.Process.EndTreeAsync().Wait(TimeSpan.FromSeconds(30));
        r.Done.Wait(TimeSpan.FromSeconds(30));
    }

    void Ended(Running r, int code)
    {
        string[] open;
        lock (gate)
        {
            if (running.GetValueOrDefault(r.Id) == r) running.Remove(r.Id);
            open = [.. r.Open];
            r.Open.Clear();
        }
        foreach (var request in open) options.Bus.End(request, Outcome.Broken, $"the plugin {r.Id} ended (exit code {code}) before it answered", self);
        options.Actors.End(r.Actor, r.Why ?? $"exited with code {code}");
        rows.Refresh();
    }

    /// <summary>Ends every subscription and every process.</summary>
    public async ValueTask DisposeAsync()
    {
        string[] ids;
        lock (gate)
        {
            foreach (var subscription in heard.Values) subscription.Dispose();
            heard.Clear();
            ids = [.. running.Keys];
        }
        await Task.WhenAll(ids.Select(id => Task.Run(() => Stop(id, "the host ended"))));
    }
}
