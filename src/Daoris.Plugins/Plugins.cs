using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Plugins;

/// <summary>Where a home keeps its plugins, the bus and actors they act through, and how long one that speaks stays started with nothing to do.</summary>
public sealed record PluginOptions(string Folder, Bus Bus, IActors Actors, TimeProvider Clock, IPermits Permits)
{
    public TimeSpan Idle { get; init; } = TimeSpan.FromMinutes(5);
    /// <summary>Told what a plugin did that was refused or could not be acted on, and what it wrote to its error stream.</summary>
    public Action<string> Log { get; init; } = _ => { };
    /// <summary>How many emits, and how many lines to its error stream, a plugin may send in one second; past either it is ended Broken.</summary>
    public int Rate { get; init; } = 200;
    /// <summary>How many frames may wait to be written to a plugin; one that lets more pile up is not reading, and is ended Broken.</summary>
    public int Queue { get; init; } = 256;
    /// <summary>How long one frame's write may take; past it the plugin is not reading, and is ended Broken.</summary>
    public TimeSpan WriteBound { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>Starts the plugins' processes and keeps their records while they live (the Host's process port).</summary>
    public required IProcesses Processes { get; init; }
}

/// <summary>An installed plugin: its version, the folder it was added from, the surface digest root granted, and its one switch.</summary>
public sealed record PluginState(string Id, string Version, string Source, string Granted, bool On);

/// <summary>What an update of a plugin from its source is: applied at once where the surface is the one granted, else the change shown, which root
/// accepts by its digest.</summary>
public sealed record PluginUpdate(bool Applied, string Version, string Digest, IReadOnlyList<string> Changes);

/// <summary>A home's plugins (D387, `docs/rebuild/15-bus.md`): each a folder copied to `&lt;id&gt;/app` from the source it was added from (recorded), with a
/// data folder of its own (`&lt;id&gt;/data`) an update never touches. Each act is held by the caller (`plugin.accept` adds, updates and accepts, `plugin.switch` switches; D397) and the unit records who acted; it is added off,
/// its surface granted by the digest root saw. The facts are `plugins.jsonl`; a state is their fold. A plugin that speaks is started when due and
/// ended when idle (`Running.cs`); its process's record is kept in `held` (by the process port the Host gives it there), and what it emits in `emitted`, the
/// unit's own folders beside the plugins'.</summary>
public sealed partial class Plugins : IRoutes, IAsyncDisposable
{
    sealed record PluginFact(string Type, string Id, string By, string? Source = null, string? Version = null, string? Digest = null, bool? On = null);

    readonly PluginOptions options;
    readonly FactLog<PluginFact> facts;
    readonly Actor self;
    readonly object gate = new();
    readonly PluginRows rows;
    readonly ServedRows served;

    /// <summary>The plugins' processes, as the options gave them.</summary>
    internal IProcesses Held => options.Processes;

    public Plugins(PluginOptions options)
    {
        this.options = options;
        Directory.CreateDirectory(options.Folder);
        facts = new FactLog<PluginFact>(options.Folder, "plugins", options.Clock);
        self = options.Actors.Mint(ActorKind.Job, null, new ActorScope("plugins"));
        rows = new PluginRows(this, options.Clock);
        served = new ServedRows(this, options.Actors.Describe, options.Clock);
        foreach (var open in options.Bus.Unended().Where(r => r.Asked.Answerer.StartsWith(Answerer, StringComparison.Ordinal)))
            options.Bus.End(open.Id, Outcome.Broken, "the plugin's process ended with the host before it answered", self);   // its process was the last host's
        foreach (var plugin in List()) Attach(plugin.Id);
    }

    /// <summary>Kind `plugin`: one row each, switched on and off by its act (Settings, Plugins).</summary>
    public IRowSource Rows => rows;

    /// <summary>Kind `plugin-row`: the rows the switched-on plugins serve for the entries of their `rows` section (Settings, Plugins), each a press away from its plugin.</summary>
    public IRowSource Served => served;

    public IReadOnlyList<PluginState> List() => [.. Fold().Values.OrderBy(p => p.Id, StringComparer.Ordinal)];

    public PluginState? Get(string id) => Fold().GetValueOrDefault(id);

    /// <summary>The plugin's own folder for what it keeps, kept across updates, a token root gave its own row among it: only its process is pointed to it, and
    /// its path is handed to no agent and no row (D390).</summary>
    public string DataOf(string id) => Directory.CreateDirectory(Path.Combine(options.Folder, id, "data")).FullName;

    string AppOf(string id) => Path.Combine(options.Folder, id, "app");

    /// <summary>Installs the folder's plugin off, its source recorded and the surface it declares granted: the press of a caller holding `plugin.accept`.</summary>
    public PluginState Add(string folder, Actor by)
    {
        Require(by, Acts.PluginAccept);
        var source = Path.GetFullPath(folder);
        var manifest = Manifest.Read(source);
        lock (gate)
        {
            if (Get(manifest.Id) is not null) throw Manifest.Refuse($"a plugin named {manifest.Id} is installed: update it instead", "plugins.refused.installed", ("plugin", manifest.Id));
            Install(source, manifest.Id);
            facts.Append(new PluginFact("added", manifest.Id, by.Id, source, manifest.Version, manifest.Digest));
        }
        Attach(manifest.Id);
        return Get(manifest.Id)!;
    }

    /// <summary>The plugin's one switch, a caller's holding `plugin.switch`. On takes the digest of the surface root was shown (`plugin add` and `plugin on` show it, and
    /// its row names what it declares), so nothing is switched on unseen; off ends its process, and what it had open ends Broken.</summary>
    public void Switch(string id, bool on, Actor by, string? digest = null)
    {
        Require(by, Acts.PluginSwitch);
        var plugin = Known(id);
        if (on && digest != plugin.Granted) throw Manifest.Refuse($"{id} goes on with the digest of what it declares, as `plugin on {id}` shows it", "plugins.refused.digest", ("plugin", id));
        if (plugin.On == on) return;
        facts.Append(new PluginFact("switched", id, by.Id, On: on));
        if (!on) Stop(id, "switched off");
        Attach(id);
    }

    /// <summary>Reads the plugin's source again: where its surface is the one granted, the new version is installed now; else nothing changes and the
    /// change is shown, for root to accept by its digest.</summary>
    public PluginUpdate Update(string id, Actor by)
    {
        Require(by, Acts.PluginAccept);
        var plugin = Known(id);
        var offered = Manifest.Read(plugin.Source);
        var update = new PluginUpdate(offered.Digest == plugin.Granted, offered.Version, offered.Digest, Manifest.Changes(Installed(id), offered));
        if (update.Applied) Apply(plugin, offered, by);
        return update;
    }

    /// <summary>Installs the source whose change root was shown, granting its surface; refused where the source changed since.</summary>
    public PluginState Accept(string id, string digest, Actor by)
    {
        Require(by, Acts.PluginAccept);
        var plugin = Known(id);
        var offered = Manifest.Read(plugin.Source);
        if (offered.Digest != digest) throw Manifest.Refuse($"{id}'s source changed since its update was shown: update it again to see what it changes", "plugins.refused.source", ("plugin", id));
        Apply(plugin, offered, by);
        return Get(id)!;
    }

    /// <summary>Refuses a caller that does not hold the act (D397): adding, updating and accepting grant a surface, switching starts what was granted.</summary>
    void Require(Actor by, string act)
    {
        if (!options.Permits.Holds(by, act)) throw Manifest.Refuse($"no permission for {act}", "plugins.refused.permission", ("act", act));
    }

    void Apply(PluginState plugin, Manifest offered, Actor by)
    {
        Stop(plugin.Id, "updated");
        lock (gate)
        {
            Install(plugin.Source, plugin.Id);
            facts.Append(new PluginFact("updated", plugin.Id, by.Id, Version: offered.Version, Digest: offered.Digest));
        }
        Attach(plugin.Id);
    }

    /// <summary>The app folder becomes the source's files: copied whole beside it first (`app.new`), then swapped in, so a copy that fails leaves the one
    /// installed as it was (refused, with why). The data folder is not touched.</summary>
    void Install(string source, string id)
    {
        var app = AppOf(id);
        var (next, old) = (app + ".new", app + ".old");
        try
        {
            foreach (var stale in new[] { next, old }) if (Directory.Exists(stale)) Directory.Delete(stale, true);
            Copy(source, next);
            if (Directory.Exists(app)) Directory.Move(app, old);
            Directory.Move(next, app);
            if (Directory.Exists(old)) Directory.Delete(old, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw Manifest.Refuse($"{id}'s folder could not be copied, and what was installed stands: {e.Message}", "plugins.refused.copy", ("plugin", id));
        }
        DataOf(id);
    }

    /// <summary>Files and folders, never a link or a junction: one could lead outside the plugin's folder, or back into it without end.</summary>
    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var entry in new DirectoryInfo(from).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            if (entry is DirectoryInfo folder) Copy(folder.FullName, Path.Combine(to, folder.Name));
            else File.Copy(entry.FullName, Path.Combine(to, entry.Name));
        }
    }

    /// <summary>The manifest installed now: what the plugin declares, and its digest.</summary>
    public Manifest Installed(string id) => Manifest.Read(AppOf(id));

    /// <summary>What a plugin may serve now: installed, switched on, and the surface installed is the one granted.</summary>
    Manifest Serving(string id)
    {
        var plugin = Known(id);
        if (!plugin.On) throw Manifest.Refuse($"the plugin {id} is off: root switches it on", "plugins.refused.off", ("plugin", id));
        var manifest = Installed(id);
        if (manifest.Digest != plugin.Granted) throw Manifest.Refuse($"the plugin {id}'s surface is not the one granted: root accepts its update first", "plugins.refused.surface", ("plugin", id));
        return manifest;
    }

    PluginState Known(string id) => Get(id) ?? throw Manifest.Refuse($"no plugin named {id} is installed", "plugins.refused.unknown", ("plugin", id));

    Dictionary<string, PluginState> Fold() => facts.Fold(new Dictionary<string, PluginState>(), (all, f) =>
    {
        if (f.Type == "added") all[f.Id] = new PluginState(f.Id, f.Version!, f.Source!, f.Digest!, false);
        else if (all.TryGetValue(f.Id, out var was))
            all[f.Id] = f.Type == "switched" ? was with { On = f.On == true } : was with { Version = f.Version!, Granted = f.Digest! };
        return all;
    });
}
