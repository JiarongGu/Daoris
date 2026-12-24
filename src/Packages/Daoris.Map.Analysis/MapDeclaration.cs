using System.Text.Json;

namespace Daoris.Map;

/// <summary>What a project says of itself in the `daoris.json` at its root: the folders no reader looks into, the kinds of surface it adds to its workspace, and
/// what it provides and uses that no reader can see.</summary>
public sealed record MapDeclaration(IReadOnlyList<string> Exclude, IReadOnlyList<string> Kinds)
{
    public const string File = "daoris.json", Reader = "declared";
    internal const int Version = 3;
    public static readonly MapDeclaration Empty = new([], []);

    /// <summary>The kinds every workspace has.</summary>
    public static readonly IReadOnlyList<string> StarterKinds = ["package", "api", "schema", "config", "infra"];

    /// <summary>Paths no reader looks into: what is fetched, built, fixed for tests or shown as an example. A name with a `/` is a folder path from the root or below any folder.</summary>
    static readonly string[] Excluded = ["node_modules", "vendor", "bin", "obj", "_fixtures", "test/fixtures", "examples"];

    public bool Excludes(string path) =>
        Excluded.Concat(Exclude).Select(x => x.Trim('/')).Any(x => ("/" + path).Contains("/" + x + "/", StringComparison.Ordinal));

    /// <summary>The kinds of a workspace whose projects declare these.</summary>
    public static string[] KindsOf(IEnumerable<MapDeclaration> declarations) =>
        [.. StarterKinds.Concat(declarations.SelectMany(d => d.Kinds)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The exclusions and kinds of a declaration. What is wrong with an unreadable one is told where its halves are read.</summary>
    public static MapDeclaration Parse(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text, JsonText.Lenient);
            if (MapOf(document.RootElement) is not { } map) return Empty;
            var excluded = map.TryGetProperty("exclude", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => x.Length > 0).ToArray() : [];
            return new(excluded, KindsIn(map) ?? []);
        }
        catch (JsonException) { return Empty; }
    }

    static JsonElement? MapOf(JsonElement root) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty("map", out var map) && map.ValueKind == JsonValueKind.Object ? map : null;

    static IReadOnlyList<string>? KindsIn(JsonElement map)
    {
        if (!map.TryGetProperty("kinds", out var list)) return [];
        if (list.ValueKind != JsonValueKind.Array || list.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString()))) return null;
        return [.. list.EnumerateArray().Select(x => x.GetString()!)];
    }

    internal static IReadOnlyList<Found> Halves(string text, IReadOnlyCollection<string> kinds)
    {
        using var document = JsonDocument.Parse(text, JsonText.Lenient);
        var root = JsonText.Root(document);
        if (MapOf(root) is { } map && KindsIn(map) is null) throw new Unreadable("map.kinds must list nonempty kind names");
        var lines = JsonText.Lines(text);
        var found = new List<Found>();
        foreach (var (section, side) in new[] { ("provides", Side.Provides), ("consumes", Side.Consumes) })
        {
            if (!root.TryGetProperty(section, out var list)) continue;
            if (list.ValueKind != JsonValueKind.Array) throw new Unreadable($"{section} is not a list");
            foreach (var entry in list.EnumerateArray())
            {
                string? Of(string name) => entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var (kind, key) = (Of("kind"), Of("key"));
                if (string.IsNullOrWhiteSpace(key)) throw new Unreadable($"an entry of {section} has no key");
                if (kind is null || !kinds.Contains(kind, StringComparer.OrdinalIgnoreCase)) throw new Unreadable($"{section}: the kind '{kind}' is not one this workspace lists ({string.Join(", ", kinds)})");
                var surface = new Surface(kind, key);
                if (surface.Problem() is { } problem) throw new Unreadable($"{section}: {problem}");
                found.Add(new(side, surface, lines[(section, "key")].Dequeue()));
            }
        }
        return found;
    }
}
