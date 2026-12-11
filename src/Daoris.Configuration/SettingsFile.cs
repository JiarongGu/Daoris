using System.Collections.Immutable;
using System.Text.Json;

namespace Daoris.Configuration;

/// <summary>`"full"`, the agent's own harness as free as without Daoris, or `"restricted"`, only Daoris's doors and never asked.</summary>
public enum Harness { Full, Restricted }

/// <summary>A door's cell: `false` (not provided, refused), `"ask"` or `"allow"`.</summary>
public enum Cell { Refused, Ask, Allow }

/// <summary>What a door is: a tool, an MCP server or a plugin's interface.</summary>
public enum DoorIs { Tool, Mcp, Plugin }

/// <summary>A door, declared once at a scope's top: a public bus entry by address and kind, and what it is.</summary>
public sealed record Declaration(string Address, string Kind, DoorIs Is);

/// <summary>Who plays the role.</summary>
public sealed record Cast(string? Provider = null, string? Model = null, string? Effort = null);

/// <summary>The defaults or a role's block, holding only the keys it sets; a variable of `env` set `false` is null.</summary>
public sealed record Block(Harness? Harness, ImmutableSortedDictionary<string, Cell> Doors, ImmutableSortedDictionary<string, string?> Env, Cast Cast);

/// <summary>Where a settings file applies: the machine, or a workspace, a repository or a room by name.</summary>
public sealed record Scope
{
    readonly string at;
    Scope(string folder, string name) => at = name.EndsWith(".grants", StringComparison.OrdinalIgnoreCase)
        ? throw new ArgumentException($"the name {name} is refused: it is a grants file's, where a name not ending .grants is expected") : folder + name;
    public static readonly Scope Machine = new("", "machine");
    public static Scope Workspace(string name) => new("workspaces/", name);
    public static Scope Repository(string name) => new("repositories/", name);
    public static Scope Room(string name) => new("rooms/", name);

    /// <summary>The file's name under Daoris's home: the scope's settings, or the grants beside them.</summary>
    public string File(bool grants) => $"settings/{at}{(grants ? ".grants" : "")}.json";
}

/// <summary>One settings file, read; its queues are addresses, each with the role that serves it.</summary>
public sealed record SettingsFile(Scope Scope, bool Grants, Block Defaults, ImmutableSortedDictionary<string, Block> Roles,
    ImmutableSortedDictionary<string, Declaration> Doors, ImmutableSortedDictionary<string, string> Queues)
{
    public string Name => Scope.File(Grants);

    /// <summary>A file's text in its shape; a grants file holds only its roles' doors, each `"allow"`. A version other than 1, a key the shape does
    /// not hold or a value of the wrong kind is refused with one sentence naming the file, the key's path and what was expected.</summary>
    public static SettingsFile Read(string text, Scope scope, bool grants = false)
    {
        var reader = new Reader(scope.File(grants), grants);
        JsonDocument json;
        try { json = JsonDocument.Parse(text); }
        catch (JsonException e) { throw reader.Refused($"it does not parse at line {e.LineNumber + 1}", "JSON"); }
        using (json) return reader.File(json.RootElement, scope);
    }

    sealed class Reader(string file, bool grants)
    {
        static readonly (string Json, Harness Value)[] Harnesses = [("\"full\"", Harness.Full), ("\"restricted\"", Harness.Restricted)];
        static readonly (string Json, Cell Value)[] Cells = [("false", Cell.Refused), ("\"ask\"", Cell.Ask), ("\"allow\"", Cell.Allow)];
        static readonly (string Json, Cell Value)[] Granted = [("\"allow\"", Cell.Allow)];
        static readonly (string Json, DoorIs Value)[] Kinds = [("\"tool\"", DoorIs.Tool), ("\"mcp\"", DoorIs.Mcp), ("\"plugin\"", DoorIs.Plugin)];

        public FormatException Refused(string what, string expected) => new($"{file} is refused: {what}, where {expected} is expected");

        public SettingsFile File(JsonElement root, Scope scope)
        {
            var version = Shown(root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out var v) ? v : default);
            if (version != "1") throw Refused($"version is {version}", "1");
            var top = Fields(root, "", grants ? ["version", "roles"] : ["version", "defaults", "roles", "doors", "queues"]);
            return new(scope, grants, Block(top.GetValueOrDefault("defaults"), "defaults"), Map(top.GetValueOrDefault("roles"), "roles", Block),
                Map(top.GetValueOrDefault("doors"), "doors", Declaration), Map(top.GetValueOrDefault("queues"), "queues", (e, at) => Text(e, at, "a role's name")));
        }

        Block Block(JsonElement e, string at)
        {
            var keys = Fields(e, at, grants ? ["doors"] : ["harness", "doors", "env", "cast"]);
            var cast = Fields(keys.GetValueOrDefault("cast"), Join(at, "cast"), ["provider", "model", "effort"]);
            string? Field(string key) => cast.TryGetValue(key, out var v) ? Text(v, Join(at, "cast." + key), "a text") : null;
            return new(keys.TryGetValue("harness", out var harness) ? One(Harnesses, harness, Join(at, "harness")) : null,
                Map(keys.GetValueOrDefault("doors"), Join(at, "doors"), (v, path) => One(grants ? Granted : Cells, v, path)),
                Map(keys.GetValueOrDefault("env"), Join(at, "env"), (v, path) => v.ValueKind == JsonValueKind.False ? null : Text(v, path, "a text or false")),
                new(Field("provider"), Field("model"), Field("effort")));
        }

        Declaration Declaration(JsonElement e, string at)
        {
            var keys = Fields(e, at, ["address", "kind", "is"]);
            return new(Text(keys.GetValueOrDefault("address"), Join(at, "address"), "a text"), Text(keys.GetValueOrDefault("kind"), Join(at, "kind"), "a text"),
                One(Kinds, keys.GetValueOrDefault("is"), Join(at, "is")));
        }

        /// <summary>An object's keys, none where it is absent; a key held twice is refused, and where keys are named, any other.</summary>
        Dictionary<string, JsonElement> Fields(JsonElement e, string at, string[]? keys = null)
        {
            if (e.ValueKind == JsonValueKind.Undefined) return [];
            if (e.ValueKind != JsonValueKind.Object) throw Refused($"{at} is {Shown(e)}", "an object");
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var p in e.EnumerateObject())
            {
                if (keys is not null && !keys.Contains(p.Name)) throw Refused($"it holds {Join(at, p.Name)}", Listed(keys));
                if (!fields.TryAdd(p.Name, p.Value)) throw Refused($"it holds {Join(at, p.Name)} twice", "each key once");
            }
            return fields;
        }

        ImmutableSortedDictionary<string, T> Map<T>(JsonElement e, string at, Func<JsonElement, string, T> read) =>
            Fields(e, at).ToImmutableSortedDictionary(f => f.Key, f => read(f.Value, Join(at, f.Key)), StringComparer.Ordinal);

        T One<T>((string Json, T Value)[] words, JsonElement e, string at) =>
            words.FirstOrDefault(w => w.Json == Shown(e)) is { Json: not null } word ? word.Value : throw Refused($"{at} is {Shown(e)}", Listed([.. words.Select(w => w.Json)]));

        string Text(JsonElement e, string at, string expected) => e.ValueKind == JsonValueKind.String ? e.GetString()! : throw Refused($"{at} is {Shown(e)}", expected);

        static string Shown(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.Undefined => "missing",
            JsonValueKind.String => $"\"{e.GetString()}\"",
            JsonValueKind.Object => "an object",
            JsonValueKind.Array => "an array",
            _ => e.GetRawText(),
        };

        static string Join(string at, string key) => at == "" ? key : $"{at}.{key}";

        static string Listed(string[] words) => words.Length == 1 ? words[0] : $"{string.Join(", ", words[..^1])} or {words[^1]}";
    }
}
