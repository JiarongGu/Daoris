using System.Text.Json.Nodes;

namespace Daoris.Doctrine;

/// <summary>What a repository says of itself in `daoris.json`. The sections this tool reads; `gates`, `delivery` and `copies` belong to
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
