using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;

namespace Daoris.Views;

/// <summary>The path is an array for edits. A role, door or variable can itself contain a dot.</summary>
public sealed record SettingRow(string Key, IReadOnlyList<string>? Path, RoleSetting Effective,
    IReadOnlyList<RoleSetting> Previous, bool Modified, string? Json, IReadOnlyList<string>? Choices);

public sealed record SettingsView(string Scope, string? Workspace, string Text, string Hash, string ActiveHash,
    IReadOnlyList<string> Scopes, IReadOnlyDictionary<string, string> Problems, GeneralSettings General, IReadOnlyList<SettingRow> Rows)
{
    static readonly Dictionary<string, string?> builtIn = RolePreview.Values(Given.BuiltIn);
    static readonly JsonSerializerOptions indented = new()
    {
        WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // Assemble the whole replacement from the draft's own base, never the
    // latest read. Avoid rounding numbers in untouched schemas in JavaScript.
    public static string Replacement(PressRequest press)
    {
        var text = press.Field("text");
        if (press.Value("path") is not { } path) return text ?? throw new JsonException();
        if (path.Deserialize<string[]>() is not { Length: > 0 } keys || keys.Any(k => k is null)
            || press.Field("source") is not { } source) throw new JsonException();
        var strict = new JsonDocumentOptions { AllowDuplicateProperties = false };
        var root = JsonNode.Parse(source, documentOptions: strict) as JsonObject ?? throw new JsonException();
        var node = root;
        foreach (var key in keys[..^1])
        {
            if (!node.ContainsKey(key)) node[key] = new JsonObject();
            node = node[key] as JsonObject ?? throw new JsonException();
        }
        if (press.Value("reset") is { ValueKind: JsonValueKind.True }) node.Remove(keys[^1]);
        else node[keys[^1]] = JsonNode.Parse(text ?? throw new JsonException(), documentOptions: strict);
        return root.ToJsonString(indented);
    }

    public static SettingsView Read(string body)
    {
        var read = ScopeReading.FromBody(body);
        var file = Configuration.Scope.Named(read.Scope);
        var grants = Configuration.Scope.Of(file)!.Value.Grants;
        var personal = read.Scope == Configuration.Scope.Machine.Name;
        var sources = read.Sources.Select(s => (s.Key, Root: JsonElement.Parse(s.Value))).ToArray();
        List<SettingRow> rows = [];

        // Authored values explain the chain. Only configuration decides which
        // actually won, including account substitutions and matching grants.
        void Add(string[] path, IEnumerable<CellValue> chain, RoleSetting? winner = null, bool writable = true)
        {
            var key = string.Join('.', path);
            var values = chain.ToList();
            var local = values.LastOrDefault(v => v.Source.File == file && v.Source.Path == key);
            var effective = winner ?? values[^1].Source;
            var prior = values.Where(v => v.Source.File != effective.File || v.Source.Path != effective.Path);
            var selected = local ?? values.LastOrDefault(v => v.Source.File == effective.File && v.Source.Path == effective.Path);
            // Grants store a declaration. The ordinary role block takes a cell.
            var json = local is null && !grants && effective.File.EndsWith(".grants.json", StringComparison.Ordinal)
                ? JsonSerializer.Serialize(effective.Value) : selected?.Json;
            rows.Add(new(key, writable ? path : null, effective, [.. prior.Select(v => v.Source)], local is not null, json,
                path[0] == "general" ? GeneralSettings.Choices[path[1]] : null));
        }

        void General()
        {
            foreach (var option in JsonSerializer.SerializeToElement(new GeneralSettings(), Messages.Json).EnumerateObject())
            {
                string[] path = ["general", option.Name];
                Add(path, Sources(path).Prepend(CellValue.Of("", path, option.Value)), writable: personal);
            }
        }

        IEnumerable<CellValue> Sources(string[] path)
        {
            foreach (var (name, root) in sources)
                if (At(root, path) is { } value) yield return CellValue.Of(name, path, value);
        }

        void Block(string? role, Given given)
        {
            string[] prefix = role is null ? ["defaults"] : ["roles", role];
            Dictionary<string, List<CellValue>> history = [];
            foreach (var (name, root) in sources)
            {
                void Include(string[] at)
                {
                    if (At(root, at) is not { } block) return;
                    foreach (var path in Keys(block))
                    {
                        var key = string.Join('.', path);
                        if (!history.TryGetValue(key, out var list)) history[key] = list = [];
                        list.Add(CellValue.Of(name, [.. at, .. path], At(block, path)!.Value));
                    }
                }
                Include(["defaults"]);
                if (role is not null) Include(prefix);
            }
            var values = RolePreview.Values(given);
            foreach (var key in values.Keys.Union(history.Keys))
            {
                var origin = given.Origins!.GetValueOrDefault(key);
                var value = values.GetValueOrDefault(key);
                if (key.StartsWith("declared.", StringComparison.Ordinal))
                {
                    if (role is null && origin is not null && !read.Sources.ContainsKey(origin.File))
                        Add([key], [], new(origin.File, origin.Path, value), writable: false);
                    continue;
                }
                var cells = history.GetValueOrDefault(key) ?? [];
                var parts = key.Split('.', 2);
                var outside = origin is not null && (!read.Sources.ContainsKey(origin.File) || origin.Path.StartsWith("plugins.", StringComparison.Ordinal));
                // A false environment or queue entry deliberately removes the
                // key from Given. An unmatched grant, in contrast, has no effect.
                var removed = cells.LastOrDefault()?.Json == "false" && (parts[0] == "env" ||
                    parts[0] == "queues" && given.Origins!.ContainsKey("declared." + key));
                var winner = origin is not null ? new RoleSetting(origin.File, origin.Path, value)
                    : removed ? cells[^1].Source : new RoleSetting("", key, value);
                var editable = !outside && (!grants || role is not null && parts[0] == "doors");
                if (builtIn.GetValueOrDefault(key) is { } initial)
                {
                    var json = key is "harness" or "instructions" ? JsonSerializer.Serialize(initial) : initial;
                    cells.Insert(0, new(new("", key, initial), json));
                }
                Add([.. prefix, .. parts], cells, winner, editable);
            }
        }
        if (personal) General();
        Block(null, read.Defaults);
        foreach (var (role, given) in read.Roles) Block(role, given);

        // Declarations, registrations, plugins and account lists belong to the
        // scope itself. Their JSON is a single editable value per named entry.
        foreach (var path in sources.SelectMany(s => Keys(s.Root, top: true)).DistinctBy(p => string.Join('.', p)))
            Add(path, Sources(path), writable: !grants && (path[0] != "accounts" || personal));
        if (!personal) General();
        return new(read.Scope, read.Workspace, read.Text, read.Hash, read.ActiveHash, read.Scopes, read.Problems, read.General, rows);
    }

    static JsonElement? At(JsonElement element, string[] path)
    {
        foreach (var name in path)
            if (!element.TryGetProperty(name, out element)) return null;
        return element;
    }

    static IEnumerable<string[]> Keys(JsonElement block, bool top = false)
    {
        foreach (var property in block.EnumerateObject())
        {
            var (name, value) = (property.Name, property.Value);
            if (top && name is "version" or "general" or "defaults" or "roles") continue;
            if (value.ValueKind == JsonValueKind.Object)
                foreach (var member in value.EnumerateObject()) yield return [name, member.Name];
            else yield return [name];
        }
    }

    sealed record CellValue(RoleSetting Source, string Json)
    {
        public static CellValue Of(string file, string[] path, JsonElement value) => new(
            new(file, string.Join('.', path), value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText()), value.GetRawText());
    }
}
