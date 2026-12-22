using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

public sealed record Plugin(string Id, string Tool, string Folder, ImmutableArray<string> Command);
public sealed record Repository(string Name, string Folder, string Line, string? Workspace)
{
    public bool At(string folder, StringComparer folders) => folders.Equals(Folder.TrimEnd('/'), folder.TrimEnd('/'));
}

public sealed partial record SettingsFile
{
    internal sealed record Addition(Door Door, Origin Origin);
    internal ImmutableDictionary<string, Addition> Additions { get; init; } = ImmutableDictionary<string, Addition>.Empty;
    internal Repository? Registration { get; init; }
    internal string? RepositoryFolder => Registration?.Folder;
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
                settings = settings with { Registration = new(settings.Scope.Name["repositories/".Length..],
                    Required(folder, "repositoryFolder"),
                    top.TryGetValue("mainLine", out var line) ? Required(line, "mainLine") : "main",
                    top.TryGetValue("workspace", out var workspace) ? Required(workspace, "workspace") : null) };
            else if (top.ContainsKey("mainLine") || top.ContainsKey("workspace"))
                throw Refused("mainLine and workspace need a repositoryFolder", "a registered repository");
            return Extensions(settings, top, "", false);
        }

        public SettingsFile Include(SettingsFile settings, JsonElement root, bool repository)
        {
            var fields = Fields(root, "", repository ? null : ["doors", "rules"]);
            return Extensions(settings, fields, "", true);
        }

        SettingsFile Extensions(SettingsFile settings, Dictionary<string, JsonElement> fields, string at, bool external)
        {
            var added = settings.Additions.ToBuilder();
            void Add(string name, Door door, string path)
            {
                if (settings.Doors.ContainsKey(name) || !added.TryAdd(name, new(door, new(file, path))))
                    throw Refused($"{path} would replace {name}", "a new action");
            }
            void RulesAndDoors(Dictionary<string, JsonElement> parts, string prefix)
            {
                var doors = Join(prefix, "doors");
                foreach (var (name, value) in Fields(parts.GetValueOrDefault("doors"), doors))
                {
                    var key = Join(doors, name);
                    var door = Declaration(value, key, doors + ".");
                    if (door.Is is DoorIs.Own or DoorIs.Plugin || Glob.Wild(door.Kind) || door.Kind != RuntimeProtocol.Act(name)
                        || name.StartsWith("own.", StringComparison.Ordinal) || name.StartsWith("plugin.", StringComparison.Ordinal)
                        || name is RuntimeProtocol.AskDoor or RuntimeProtocol.HelperDoor or RuntimeProtocol.HandOverDoor || Profile.BuiltInDoors.ContainsKey(name))
                        throw Refused(key, "a new, exact tool action without a reserved name");
                    Add(name, door, key);
                }
                var rules = Join(prefix, "rules");
                foreach (var (kind, value) in Fields(parts.GetValueOrDefault("rules"), rules))
                {
                    var key = Join(rules, kind);
                    var cell = One(Cells, value, key);
                    if (cell == Cell.Allow || string.IsNullOrWhiteSpace(kind))
                        throw Refused($"{key} is {Shown(value)}", "a kind narrowed with ask or false");
                    Add($"outside/{settings.Scope.Name}/{added.Count}", new(kind, DoorIs.Own, cell), key);
                }
            }
            if (external) RulesAndDoors(fields, at);
            foreach (var (id, element) in Fields(fields.GetValueOrDefault("plugins"), "plugins"))
            {
                var path = $"plugins.{id}";
                CheckName(id, path);
                var plugin = Fields(element, path, ["command", "folder", "tools", "doors", "rules"]);
                var command = List(plugin.GetValueOrDefault("command"), $"{path}.command", (e, p) => Text(e, p, "text"));
                if (command.IsEmpty || string.IsNullOrWhiteSpace(command[0])) throw Refused($"{path}.command", "a program and its arguments");
                var folder = plugin.TryGetValue("folder", out var dir) ? Required(dir, $"{path}.folder") :
                    settings.RepositoryFolder ?? throw Refused($"{path}.folder is missing", "a working folder");
                var tools = Fields(plugin.GetValueOrDefault("tools"), $"{path}.tools");
                if (tools.Count == 0) throw Refused($"{path}.tools is empty", "at least one tool");
                foreach (var (tool, item) in tools)
                {
                    var key = $"{path}.tools.{tool}";
                    CheckName(tool, key);
                    var parts = Fields(item, key, ["description", "input"]);
                    var name = $"plugin.{id}.{tool}";
                    var description = Required(parts.GetValueOrDefault("description"), $"{key}.description");
                    if (!parts.TryGetValue("input", out var input)) throw Refused($"{key}.input is missing", "an argument schema");
                    try
                    {
                        Add(name, new(RuntimeProtocol.Act(name), DoorIs.Plugin, Cell.Allow)
                        {
                            Description = description, Input = input, Plugin = new(id, tool, folder, command),
                        }, key);
                    }
                    catch (JsonException e) { throw Refused($"{key}.input: {e.Message}", "an argument schema"); }
                }
                RulesAndDoors(plugin, path);
            }
            var outside = settings.Outside;
            if (fields.TryGetValue("outsideRules", out var paths)) outside = outside.Add(new(file, List(paths, "outsideRules", Required)));
            return settings with { Additions = added.ToImmutable(), Outside = outside };
        }

        void CheckName(string name, string key)
        {
            if (name.Length == 0 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
                throw Refused(key, "letters, digits, '-' or '_'");
        }
    }
}
