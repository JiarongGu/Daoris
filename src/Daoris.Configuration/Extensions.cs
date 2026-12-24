using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>An installed plugin as its registration tells it. Package belongs to the plugin service: Configuration keeps it and never reads it.
/// Enabled holds where no scope says otherwise.</summary>
public sealed record Plugin(string Id, string Title, bool Enabled, JsonElement Package);

public sealed partial record SettingsFile
{
    internal sealed record Addition(Door Door, Origin Origin);
    internal ImmutableDictionary<string, Addition> Additions { get; init; } = ImmutableDictionary<string, Addition>.Empty;
    internal Repository? Registration { get; init; }
    internal Plugin? Plugin { get; init; }
    /// <summary>The plugins this scope turns on or off, by id. One not installed waits for its installation.</summary>
    internal ImmutableSortedDictionary<string, bool> Plugins { get; init; } = ImmutableSortedDictionary<string, bool>.Empty;
    internal string? RepositoryFolder => Registration?.Folder;
    /// <summary>The identity of the registered folder as it was read, which every name that leads to it shares: a mapped drive letter, the share's own name, a
    /// link. None where it could not be read or its file system gives none, and then only its name tells it.</summary>
    internal string? FolderIdentity { get; init; }
    internal sealed record OutsideList(string File, ImmutableArray<string> Paths);
    internal ImmutableArray<OutsideList> Outside { get; init; } = [];
    internal ImmutableDictionary<string, string> Sources { get; init; } = ImmutableDictionary<string, string>.Empty;
    internal string? Refusal { get; init; }
    internal bool Extended => RepositoryFolder is not null || Outside.Any(list => !list.Paths.IsEmpty) || !Additions.IsEmpty;

    // A file may add exact actions. It may never replace another declaration or use an
    // allow on a pattern to authorize unrelated acts. Rules have their own cells.
    internal void CheckExtensions(IEnumerable<SettingsFile> others)
    {
        static bool Together(Scope a, Scope b) => a == b || a.Depth != b.Depth;
        var files = others.Where(f => Together(f.Scope, Scope)).Append(this).ToList();
        foreach (var owner in files)
        foreach (var (name, addition) in owner.Additions)
        {
            var origin = addition.Origin;
            var door = addition.Door;
            FormatException Conflict(string reason) => new($"{origin.File} refuses {origin.Path}: {reason}");
            foreach (var peer in files.Where(p => Together(p.Scope, owner.Scope)))
            {
                if (peer.Doors.ContainsKey(name) || peer.Additions.TryGetValue(name, out var other) && !ReferenceEquals(other, addition))
                    throw Conflict($"cannot replace {name} in {peer.Name}");
                if (door.Cell != Cell.Ask) continue;
                foreach (var (key, prior) in peer.Doors.Concat(peer.Additions.Select(a => KeyValuePair.Create(a.Key, a.Value.Door))))
                    if (Glob.Overlap(door.Kind, prior.Kind) && (prior.Cell == Cell.Refused ||
                        files.Any(p => Together(p.Scope, peer.Scope) && Together(p.Scope, owner.Scope) &&
                            p.Roles.Values.Append(p.Defaults).Any(b => b.Doors.GetValueOrDefault(key)?.Cell == Cell.Refused))))
                        throw Conflict($"ask would loosen a refusal on {key} ({prior.Kind})");
            }
        }
    }

    internal SettingsFile Include(Services services, string path, byte[] bytes, bool repository)
    {
        try
        {
            var root = JsonElement.Parse(Content(bytes), new JsonDocumentOptions { AllowDuplicateProperties = false });
            var reader = new Reader(path, false, services);
            return reader.Include(this, root, repository) with { Sources = Sources.SetItem($"outside/{Scope.Name}/{path}", Hashes.Of(bytes)) };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new FormatException($"{path} is refused: {e.Message}", e);
        }
    }

    sealed partial class Reader
    {
        string Required(JsonElement value, string path) => !string.IsNullOrWhiteSpace(Text(value, path, "text"))
            ? Decode(value.GetString) : throw Refused($"{path} is blank", "nonblank text");

        public SettingsFile Extend(SettingsFile settings, Dictionary<string, JsonElement> top)
        {
            if (top.TryGetValue("repositoryFolder", out var folder))
                settings = settings with { Registration = new(settings.Scope.Member,
                    Required(folder, "repositoryFolder"),
                    top.TryGetValue("mainLine", out var line) ? Required(line, "mainLine") : "main",
                    top.TryGetValue("workspace", out var workspace) ? Required(workspace, "workspace") : null) };
            else if (top.ContainsKey("mainLine") || top.ContainsKey("workspace"))
                throw Refused("mainLine and workspace need a repositoryFolder", "a registered repository");
            return Extensions(settings, top, false);
        }

        public SettingsFile Include(SettingsFile settings, JsonElement root, bool repository)
        {
            var fields = Fields(root, "", repository ? null : ["doors", "rules"]);
            return Extensions(settings, fields, true);
        }

        SettingsFile Extensions(SettingsFile settings, Dictionary<string, JsonElement> fields, bool external)
        {
            var added = settings.Additions.ToBuilder();
            void Add(string name, Door door, string path)
            {
                if (settings.Doors.ContainsKey(name) || !added.TryAdd(name, new(door, new(file, path))))
                    throw Refused($"{path} would replace {name}", "a new action");
            }
            if (external)
            {
                foreach (var (name, value) in Fields(fields.GetValueOrDefault("doors"), "doors"))
                {
                    var key = Join("doors", name);
                    var door = Declaration(value, key, "doors.");
                    if (door.Is is DoorIs.Own or DoorIs.Plugin || Glob.Wild(door.Kind) || door.Kind != RuntimeProtocol.Act(name)
                        || name.StartsWith("own.", StringComparison.Ordinal) || name.StartsWith("plugin.", StringComparison.Ordinal)
                        // A declaration is everybody's until a setting refuses it, so a checkout's would hand out a starters' action the settings gave nobody.
                        || Starters.Doors.ContainsKey(name) || Starters.Asking.ContainsKey(name) || Profile.BuiltInDoors.ContainsKey(name))
                        throw Refused(key, "a new, exact tool action without a reserved name");
                    Add(name, door, key);
                }
                foreach (var (kind, value) in Fields(fields.GetValueOrDefault("rules"), "rules"))
                {
                    var key = Join("rules", kind);
                    var cell = One(Cells, value, key);
                    if (cell == Cell.Allow || string.IsNullOrWhiteSpace(kind))
                        throw Refused($"{key} is {Shown(value)}", "a kind narrowed with ask or false");
                    Add($"outside/{settings.Scope.Name}/{added.Count}", new(kind, DoorIs.Own, cell), key);
                }
            }
            var outside = settings.Outside;
            if (fields.TryGetValue("outsideRules", out var paths)) outside = outside.Add(new(file, List(paths, "outsideRules", Required)));
            return settings with { Additions = added.ToImmutable(), Outside = outside };
        }

        ImmutableSortedDictionary<string, bool> Switches(Dictionary<string, JsonElement> top) => Map(top.GetValueOrDefault("plugins"), "plugins",
            (value, path) => Scope.IsPlugin(path["plugins.".Length..]) ? One(Booleans, value, path) : throw Refused(path, "a plugin's id"));

        // A registration declares its own plugin's tools and how each starts out. Everything else stays with the scopes.
        SettingsFile Registered(SettingsFile settings, string id, Dictionary<string, JsonElement> top)
        {
            var plugin = Fields(top.GetValueOrDefault("plugin"), "plugin", ["title", "enabled", "package"]);
            foreach (var (name, door) in settings.Doors)
                if (!name.StartsWith($"plugin.{id}.", StringComparison.Ordinal) || door.Is != DoorIs.Plugin || door.Kind != RuntimeProtocol.Act(name))
                    throw Refused($"doors.{name}", $"a tool of plugin.{id}");
            Fields(top.GetValueOrDefault("defaults"), "defaults", ["doors"]);
            return settings with
            {
                Plugin = new(id, Required(plugin.GetValueOrDefault("title"), "plugin.title"),
                    !plugin.TryGetValue("enabled", out var enabled) || One(Booleans, enabled, "plugin.enabled"),
                    plugin.TryGetValue("package", out var package) ? package.Clone() : throw Refused("plugin.package is missing", "the plugin's package")),
            };
        }
    }
}
