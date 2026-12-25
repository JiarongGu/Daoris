using System.Text.Json;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>The editable text and hash are independent of the active settings. A null workspace keeps
/// following the repository's registration on the next read.</summary>
public record ScopeReading(ScopeChoice Selected, string? Workspace, IReadOnlyList<ScopeGroup> Scopes,
    IReadOnlyList<string> Workspaces, string Text, string Hash, string ActiveHash, IReadOnlyDictionary<string, string> Problems,
    GeneralSettings General, IReadOnlyList<ResolvedSetting> Settings, IReadOnlyList<RoleCast> Casts, string Revision,
    RolePermissions? Permissions)
{
    /// <summary>Whom a conversation or a task can be given to, in whatever scope the window reads.</summary>
    public IReadOnlyList<Companion> Companions { get; init; } = [];
    /// <summary>Whom the person usually works with at each project that says so, in whatever scope the window reads.</summary>
    public IReadOnlyList<RegularPlace> Regulars { get; init; } = [];

    public static ScopeReading FromBody(string body) => JsonSerializer.Deserialize<ScopeReading>(body, Given.Wire)!;
}

public sealed record RoleCast(string? Role, Cast Cast, IReadOnlyList<Cast> Next)
{
    public string Replacement() => JsonSerializer.Serialize(new
    {
        Cast.Provider, model = (object?)Cast.Model ?? false,
        account = (object?)Cast.Account ?? false, effort = (object?)Cast.Effort ?? false, Next,
    }, Given.Wire);
}

public enum Contribution { Sets, Removes, Overridden, Ignored, Adds, Constrains }
public sealed record SettingValue(string File, string Path, string? Value)
{
    internal static SettingValue Of(Origin origin, JsonElement value) => new(origin.File, origin.Path, value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    });
}

public sealed record SettingDeclaration(SettingValue Source, Contribution Effect);

/// <summary>Json edits just the selected file, even when the effective value combines several files.
/// Path is segmented because a role, door or variable name can itself contain a dot.</summary>
public sealed record ResolvedSetting(string Key, IReadOnlyList<string>? Path, SettingValue Effective,
    IReadOnlyList<SettingDeclaration> Declarations, bool Modified, bool Additive, string? Json, IReadOnlyList<string>? Choices);

/// <summary>Collect declarations only during an editor read. The profile resolver records applied,
/// removed and ignored cells as it encounters them, including those absent from the final profile.</summary>
sealed class SettingHistory(ScopeChoice selected, Dictionary<string, JsonElement> sources, string? role, StringComparer variables)
{
    sealed record Entry(Origin Origin, JsonElement Value, Contribution Effect, bool Local = false)
    {
        public bool Applies => Effect is Contribution.Sets or Contribution.Removes;
    }

    static ResolvedSetting Resolve(List<Entry> entries, string[] path, bool writable, JsonElement value = default,
        Origin? origin = null, string[]? choices = null, string? initial = null)
    {
        var key = string.Join('.', path);
        // Follow Profile's origin, including an account or outside rule. Removals,
        // built-ins and top-level declarations can have no profile origin.
        var active = entries.LastOrDefault(e => e.Applies && (origin is null || e.Origin == origin));
        if (active is null && origin is not null) entries.Add(active = new(origin, value, Contribution.Sets));
        if (value.ValueKind == JsonValueKind.Undefined && active is not null) value = active.Value;
        var effective = SettingValue.Of(active?.Origin ?? new("", key), value);
        var localJson = entries.LastOrDefault(e => e.Local && (!key.Contains(".env.", StringComparison.Ordinal) || e.Origin.Path == key))?.Value.GetRawText();
        var json = localJson ?? initial ?? (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? null : value.GetRawText());
        var additive = entries.Any(e => e.Effect is Contribution.Adds or Contribution.Constrains);
        return new(key, writable ? path : null, effective,
            [.. entries.Select(e => new SettingDeclaration(SettingValue.Of(e.Origin, e.Value),
                e.Applies && !ReferenceEquals(e, active) ? Contribution.Overridden : e.Effect))],
            localJson is not null, additive, json, choices);
    }

    static readonly Dictionary<string, JsonElement> builtIn = Given.BuiltIn.Values();
    readonly Dictionary<string, List<Entry>> cells = [];
    readonly Dictionary<string, (string[] Path, List<Entry> Entries)> declarations = [];
    // Keep the editable spelling of every declaration while following one history per system variable.
    readonly Dictionary<string, List<Entry>> environment = new(variables);
    bool Personal => selected.Kind == ScopeKind.Person && !selected.Grants;

    List<Entry> Cell(string key)
    {
        if (cells.TryGetValue(key, out var cell)) return cell;
        if (key.StartsWith("env.", StringComparison.Ordinal))
        {
            if (!environment.TryGetValue(key, out cell)) environment[key] = cell = [];
            return cells[key] = cell;
        }
        cells[key] = cell = new();
        if (builtIn.TryGetValue(key, out var value) && value.ValueKind != JsonValueKind.Null)
            cell.Add(new(new("", key), value, Contribution.Sets));
        return cell;
    }

    public void Record(SettingsFile file, string at, string key, Contribution effect)
    {
        var root = sources[file.Name];
        var value = at == "defaults" ? root.GetProperty(at) : root.GetProperty("roles").GetProperty(role!);
        foreach (var part in key.Split('.', 2)) value = value.GetProperty(part);
        Cell(key).Add(new(new(file.Name, $"{at}.{key}"), value, effect,
            file.Name == selected.File && (role is null || at != "defaults")));
    }

    void Add(string source, string[] path, JsonElement value, Contribution effect)
    {
        var key = string.Join('.', path);
        var entries = declarations.TryGetValue(key, out var prior) ? prior.Entries : [];
        entries.Add(new(new(source, key), value, effect, source == selected.File));
        declarations[key] = (path, entries);
    }

    // Each installed plugin starts on or off. Every scope can then change it, even where it is off now.
    void Installed(Plugin plugin) =>
        Add(Scope.Plugin(plugin.Id).File(false), ["plugins", plugin.Id], JsonSerializer.SerializeToElement(plugin.Enabled), Contribution.Sets);

    // A door declaration replaces its predecessor. Queue declarations agree on the kind.
    // Outside files each enforce their own constraints. A plugin's own file is not edited here.
    public void Declarations(SettingsFile file)
    {
        if (file.Plugin is not null || !sources.TryGetValue(file.Name, out var root)) return;
        foreach (var field in root.EnumerateObject())
        {
            if (field.Name is "version" or "general" or "defaults" or "roles" or "outsideRules") continue;
            if (field.Value.ValueKind == JsonValueKind.Object)
                foreach (var entry in field.Value.EnumerateObject())
                    Add(file.Name, [field.Name, entry.Name], entry.Value, field.Name == "queues" ? Contribution.Adds : Contribution.Sets);
            else Add(file.Name, [field.Name], field.Value, Contribution.Sets);
        }
        foreach (var list in file.Outside)
            Add(list.File, ["outsideRules"], list.File == file.Name ? root.GetProperty("outsideRules") :
                JsonSerializer.SerializeToElement(list.Paths), Contribution.Constrains);
    }

    IEnumerable<ResolvedSetting> Top()
    {
        foreach (var (path, entries) in declarations.Values)
        {
            var writable = !selected.Grants && (path[0] is not ("accounts" or "companions") || Personal) && path[0] != "outsideRules";
            yield return path[0] switch
            {
                "outsideRules" => Resolve(entries, path, writable,
                    JsonSerializer.SerializeToElement(entries.SelectMany(e => e.Value.EnumerateArray())), initial: "[]"),
                "queues" => Resolve(entries, path, writable, entries[0].Value),
                "plugins" => Resolve(entries, path, writable, choices: ["true", "false"]),
                "companions" => Companion.Told(Resolve(entries, path, writable)),
                _ => Resolve(entries, path, writable),
            };
        }
    }

    IEnumerable<ResolvedSetting> General()
    {
        var file = Scope.Machine.File(false);
        foreach (var field in JsonSerializer.SerializeToElement(new GeneralSettings(), Given.Wire).EnumerateObject())
        {
            var key = "general." + field.Name;
            List<Entry> entries = [new(new("", key), field.Value, Contribution.Sets)];
            if (sources.TryGetValue(file, out var root) && root.TryGetProperty("general", out var options)
                && options.TryGetProperty(field.Name, out var authored))
                entries.Add(new(new(file, key), authored, Contribution.Sets, Personal));
            yield return Resolve(entries, ["general", field.Name], Personal, choices: GeneralSettings.Choices[field.Name]);
        }
    }

    IEnumerable<ResolvedSetting> Block(Profile profile)
    {
        string[] prefix = role is null ? ["defaults"] : ["roles", role];
        var values = Given.Of(null, profile, "").Values();
        var names = profile.Env.Keys.ToHashSet(profile.Variables);
        foreach (var key in values.Keys.Union(cells.Keys))
        {
            var resolved = key.StartsWith("env.", StringComparison.Ordinal) && names.TryGetValue(key[4..], out var name) ? $"env.{name}" : key;
            var origin = profile.Origins.GetValueOrDefault(resolved);
            var value = values.GetValueOrDefault(resolved);
            var external = origin is not null && !sources.ContainsKey(origin.File);
            if (key.StartsWith("declared.", StringComparison.Ordinal))
            {
                if (role is null && external) yield return Resolve([], [key], false, value, origin);
                continue;
            }
            var parts = key.Split('.', 2);
            // An outside file's own rule is read only. What merely follows one can still be set here.
            var writable = !(external && origin == profile.Origins.GetValueOrDefault($"declared.{key}")) && (!selected.Grants || role is not null && parts[0] == "doors");
            var grant = selected.Grants && writable && profile.Doors.TryGetValue(parts[1], out var door)
                ? JsonSerializer.Serialize(door.Permission, Given.Wire) : null;
            yield return Resolve(Cell(key), [.. prefix, .. parts], writable, value, origin, selected.Grants ? null : SettingsFile.Choices(parts[0]), grant);
        }
    }

    public static IReadOnlyList<ResolvedSetting> Read(ScopeChoice selected, Dictionary<string, JsonElement> sources,
        List<SettingsFile> chain, IEnumerable<Plugin> installed, Place place, string? extraRole, Action<string?, Profile> include,
        StringComparer variables)
    {
        var defaults = new SettingHistory(selected, sources, null, variables);
        foreach (var plugin in installed) defaults.Installed(plugin);
        var rows = new List<ResolvedSetting>();
        if (defaults.Personal) rows.AddRange(defaults.General());
        void Include(SettingHistory history, string? role)
        {
            var profile = Profile.Inspect(chain, place, role, history, variables);
            include(role, profile);
            rows.AddRange(history.Block(profile));
        }
        Include(defaults, null);
        var roles = chain.SelectMany(f => f.Roles.Keys);
        if (!string.IsNullOrWhiteSpace(extraRole)) roles = roles.Append(extraRole);
        foreach (var role in roles.Distinct()) Include(new(selected, sources, role, variables), role);
        rows.AddRange(defaults.Top());
        if (!defaults.Personal) rows.AddRange(defaults.General());
        return rows;
    }
}
