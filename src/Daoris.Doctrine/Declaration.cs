using System.Text.Json.Nodes;

namespace Daoris.Doctrine;

/// <summary>What a repository says of itself in `daoris.json`. The sections this tool reads; `checks`, `delivery` and `copies` belong to
/// the tools that read them from the same file.</summary>
sealed record Declaration(
    IReadOnlyList<(string Name, string Path)> Paths,
    IReadOnlySet<int> Drop,
    string Brief,
    int? BriefWords,
    string NamesList,
    IReadOnlyList<string> NamesExclude,
    string? Entries)
{
    public const string File = "daoris.json";

    static readonly System.Text.Json.JsonSerializerOptions Indented = new() { WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The declaration with the old form (`gates`, `delivery.readers`) rewritten as one `checks` list (`gates` where it stood, the readers a check of the role `reader`
    /// keeping its minutes), every other key kept; comments and blank lines are lost. None where it holds neither key; a Stop where it holds the old and the new. Deleted with
    /// the old form (rebuild slice 11).</summary>
    /// <summary>A gate as a check: the old `heavy` mark is dropped, for nothing reads it now (the scheduler admits every command check from what the machine reads).</summary>
    static System.Text.Json.Nodes.JsonNode? Unheavy(System.Text.Json.Nodes.JsonNode? gate)
    {
        (gate as System.Text.Json.Nodes.JsonObject)?.Remove("heavy");
        return gate;
    }

    public static (string? Text, string? Stop) Rewritten(string root)
    {
        var path = System.IO.Path.Combine(root, File);
        if (!System.IO.File.Exists(path) || JsonNode.Parse(Text.Read(path), documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip }) is not JsonObject json) return (null, null);
        var asked = (json["delivery"] as JsonObject)?["readers"];
        var readers = asked as JsonObject;
        if (!json.ContainsKey("gates") && asked is null) return (null, null);
        var old = string.Join(" and ", new[] { json.ContainsKey("gates") ? "gates" : null, asked is not null ? "delivery.readers" : null }.OfType<string>());
        if (json.ContainsKey("checks")) return (null, $"daoris.json holds both {old} and checks, so nothing was rewritten: remove the old key by hand");
        if (json["gates"] is { } gl && gl is not JsonArray) return (null, "daoris.json: gates is not a list, so nothing was rewritten: make it the list of checks, or remove it, by hand");
        if (asked is not null && readers is null) return (null, "daoris.json: delivery.readers is not an object, so nothing was rewritten: remove it by hand, and add a check { \"name\": \"reader\", \"role\": \"reader\" } if the changes are to be read");
        var list = new JsonArray([.. (json["gates"] as JsonArray ?? []).Select(g => Unheavy(g?.DeepClone()))]);
        if (readers is not null)
        {
            var reading = new JsonObject { ["name"] = "reader", ["role"] = "reader" };
            if (readers["minutes"] is { } minutes) reading["minutes"] = minutes.DeepClone();
            list.Add(reading);
        }
        var at = json.IndexOf("gates");
        json.Remove("gates");
        if (json["delivery"] is JsonObject delivery)
        {
            delivery.Remove("readers");
            if (delivery.Count == 0) json.Remove("delivery");
        }
        if (list.Count > 0) json.Insert(at < 0 ? json.Count : at, "checks", list);
        return (json.ToJsonString(Indented) + "\n", null);
    }

    public static Declaration Read(string root)
    {
        var path = System.IO.Path.Combine(root, File);
        var json = System.IO.File.Exists(path) ? JsonNode.Parse(Text.Read(path), documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip }) : null;
        string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        var paths = (json?["paths"] as JsonObject)?.Select(p => (p.Key, Str(p.Value) ?? "")).Where(p => p.Item2.Length > 0).ToList() ?? [];
        var drop = (json?["drop"] as JsonArray)?.Select(n => n is JsonValue v && v.TryGetValue<int>(out var i) ? i : -1).ToHashSet() ?? [];
        var words = json?["brief"]?["words"] is JsonValue w && w.TryGetValue<int>(out var count) ? count : (int?)null;
        var exclude = (json?["names"]?["exclude"] as JsonArray)?.Select(Str).OfType<string>().ToList() ?? [];
        return new Declaration(paths, drop, Str(json?["brief"]?["path"]) ?? "AGENTS.md", words,
            Str(json?["names"]?["list"]) ?? "local/sensitive-patterns.txt", exclude, Str(json?["entries"]));
    }
}
