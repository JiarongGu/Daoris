using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Daoris.Map;

/// <summary>A half a reader found and the line it stands on.</summary>
internal sealed record Found(Side Side, Surface Surface, int Line);

/// <summary>A file a reader claims and cannot read; the message says why (it is shown in coverage).</summary>
internal sealed class Unreadable(string why) : Exception(why);

internal sealed record MapDeclaration(IReadOnlyList<string> Exclude, IReadOnlyList<string> Kinds)
{
    public static readonly MapDeclaration Empty = new([], []);
}

/// <summary>The starter readers, each over the platform's JSON or XML reader or the YAML subset (<see cref="Yaml"/>), and the one rule of which reader claims a path. A reader reports halves only and never runs anything;
/// what it saw and could not turn into a key it reports as a note, which coverage shows.</summary>
internal static partial class Readers
{
    [GeneratedRegex(@"^(docker-)?compose(\..+)?\.ya?ml$", RegexOptions.IgnoreCase)] private static partial Regex ComposeName();
    [GeneratedRegex(@"^([\w.\-]*[.\-_])?(openapi|swagger)\.(json|ya?ml)$", RegexOptions.IgnoreCase)] private static partial Regex SpecName();

    static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    static readonly string[] NpmSections = ["dependencies", "devDependencies", "peerDependencies", "optionalDependencies"];

    /// <summary>Each reader's version: a change re-reads that reader's files though their blobs match, and tries again the files it could not read.</summary>
    public static readonly IReadOnlyDictionary<string, int> Versions = new Dictionary<string, int> { ["npm"] = 1, ["dotnet"] = 1, ["compose"] = 1, ["openapi"] = 1, ["declared"] = 1 };

    /// <summary>Paths no reader looks into unless the repository's declaration says otherwise: what is fetched, built, fixed for tests or shown as an example. A name with a `/` is a folder path from the root or below any folder.</summary>
    static readonly string[] Excluded = ["node_modules", "vendor", "bin", "obj", "_fixtures", "test/fixtures", "examples"];

    public static bool IsExcluded(string path, IEnumerable<string> declared) =>
        Excluded.Concat(declared).Select(x => x.Trim('/')).Any(x => ("/" + path).Contains("/" + x + "/", StringComparison.Ordinal));

    /// <summary>The exclusions and surface kinds a committed declaration adds. The declared reader reports an unreadable declaration in coverage.</summary>
    public static MapDeclaration Options(string declaration)
    {
        try
        {
            using var document = JsonDocument.Parse(declaration, Lenient);
            if (MapOf(document.RootElement) is not { } map) return MapDeclaration.Empty;
            var excluded = map.TryGetProperty("exclude", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => x.Length > 0).ToArray() : [];
            return new MapDeclaration(excluded, KindsOf(map));
        }
        catch (Exception e) when (e is JsonException or Unreadable) { return MapDeclaration.Empty; }
    }

    static JsonElement? MapOf(JsonElement root) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty("map", out var map) && map.ValueKind == JsonValueKind.Object ? map : null;

    static IReadOnlyList<string> KindsOf(JsonElement map)
    {
        if (!map.TryGetProperty("kinds", out var list)) return [];
        if (list.ValueKind != JsonValueKind.Array || list.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString())))
            throw new Unreadable("map.kinds must list nonempty kind names");
        return [.. list.EnumerateArray().Select(x => x.GetString()!)];
    }

    /// <summary>The name of the reader that reads a path (a repository-relative path with `/`), or null: the declaration only at the root, a manifest or project file anywhere.</summary>
    public static string? Claim(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        return path == "daoris.json" ? "declared" : name == "package.json" ? "npm"
            : name.EndsWith(".csproj") || name.EndsWith(".fsproj") || name.EndsWith(".vbproj") ? "dotnet"
            : ComposeName().IsMatch(name) ? "compose" : SpecName().IsMatch(name) ? "openapi" : null;
    }

    /// <summary>The halves a claimed file reports and its notes, or null where no reader claims it; throws <see cref="Unreadable"/> where the claimed file cannot be read.</summary>
    public static (string Reader, IReadOnlyList<Found> Halves, IReadOnlyList<string> Notes)? Read(string path, string text, IReadOnlyCollection<string> kinds)
    {
        if (Claim(path) is not { } reader) return null;
        var notes = new List<string>();
        try
        {
            return (reader, reader switch
            {
                "npm" => Npm(text),
                "dotnet" => Dotnet(path, text, notes),
                "compose" => Yaml.Compose(text, notes),
                "openapi" => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? Spec(text) : Yaml.Spec(text),
                _ => Declared(text, kinds),
            }, notes);
        }
        catch (Exception e) when (e is JsonException or XmlException) { throw new Unreadable(e.Message); }
    }

    static Found Make(Side side, string kind, string key, int line) => new(side, new Surface(kind, key), line);

    /// <summary>The line of the first `needle` at or after the offset `from` (the offset itself where it is not found).</summary>
    static (int Line, int At) Find(string text, string needle, int from = 0)
    {
        var at = Math.Max(text.IndexOf(needle, from, StringComparison.Ordinal), from);
        return (1 + text.AsSpan(0, at).Count('\n'), at);
    }

    static JsonElement Root(JsonDocument document) =>
        document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement : throw new Unreadable("it is not a JSON object");

    static IReadOnlyList<Found> Npm(string text)
    {
        using var document = JsonDocument.Parse(text, Lenient);
        var root = Root(document);
        if (MapOf(root) is { } map) _ = KindsOf(map);
        var found = new List<Found>();
        if (root.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String && name.GetString() is { Length: > 0 } provided)
            found.Add(Make(Side.Provides, "package", "npm/" + provided, Find(text, "\"name\"").Line));
        foreach (var section in NpmSections)
        {
            if (!root.TryGetProperty(section, out var deps) || deps.ValueKind != JsonValueKind.Object) continue;
            var from = Find(text, $"\"{section}\"").At;
            foreach (var dep in deps.EnumerateObject())
                found.Add(Make(Side.Consumes, "package", "npm/" + dep.Name, Find(text, $"\"{dep.Name}\"", from).Line));
        }
        return found;
    }

    static IReadOnlyList<Found> Dotnet(string path, string text, List<string> notes)
    {
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var project = XDocument.Load(reader, LoadOptions.SetLineInfo).Root!;
        var stem = Path.GetFileNameWithoutExtension(path);
        int LineOf(XObject node) => ((IXmlLineInfo)node).LineNumber;
        IEnumerable<XElement> Named(string name) => project.Descendants().Where(e => e.Name.LocalName == name);
        // The project's own name reads as the file's; any other property is not known without building, so it is said and never a key.
        string? Resolved(string value, XObject at)
        {
            value = value.Trim().Replace("$(MSBuildProjectName)", stem, StringComparison.Ordinal);
            if (!value.Contains("$(", StringComparison.Ordinal)) return value;
            notes.Add($"line {LineOf(at)}: unresolved property in '{value}'");
            return null;
        }
        var own = Named("PackageId").Concat(Named("AssemblyName")).FirstOrDefault(e => e.Value.Trim().Length > 0);
        var found = new List<Found>();
        if (own is null) found.Add(Make(Side.Provides, "package", "nuget/" + stem, LineOf(project)));
        else if (Resolved(own.Value, own) is { } provided) found.Add(Make(Side.Provides, "package", "nuget/" + provided, LineOf(own)));
        foreach (var package in Named("PackageReference").Where(e => e.Attribute("Include") is not null))
            if (Resolved(package.Attribute("Include")!.Value, package) is { } id) found.Add(Make(Side.Consumes, "package", "nuget/" + id, LineOf(package)));
        foreach (var reference in Named("ProjectReference").Where(e => e.Attribute("Include") is not null))
            if (Resolved(reference.Attribute("Include")!.Value, reference) is { } target && Leaves(path, target.Replace('\\', '/')))
                found.Add(Make(Side.Consumes, "package", "nuget/" + Path.GetFileNameWithoutExtension(target), LineOf(reference)));
        return found;
    }

    /// <summary>Whether a project's relative path to another project climbs out of the repository's root.</summary>
    static bool Leaves(string file, string target)
    {
        var depth = file.Count(c => c == '/');
        foreach (var part in target.Split('/'))
            if (part == "..") { if (--depth < 0) return true; }
            else if (part is not ("." or "")) depth++;
        return false;
    }

    static IReadOnlyList<Found> Spec(string text)
    {
        using var document = JsonDocument.Parse(text, Lenient);
        var title = Root(document).TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object && info.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        return string.IsNullOrWhiteSpace(title) ? throw new Unreadable("it has no info.title") : [Make(Side.Provides, "api", title, Find(text, "\"title\"", Find(text, "\"info\"").At).Line)];
    }

    static IReadOnlyList<Found> Declared(string text, IReadOnlyCollection<string> kinds)
    {
        using var document = JsonDocument.Parse(text, Lenient);
        var root = Root(document);
        var found = new List<Found>();
        foreach (var (section, side) in new[] { ("provides", Side.Provides), ("consumes", Side.Consumes) })
        {
            if (!root.TryGetProperty(section, out var list)) continue;
            if (list.ValueKind != JsonValueKind.Array) throw new Unreadable($"{section} is not a list");
            var from = Find(text, $"\"{section}\"").At;
            foreach (var entry in list.EnumerateArray())
            {
                string? Of(string name) => entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var (kind, key) = (Of("kind"), Of("key"));
                if (string.IsNullOrWhiteSpace(key)) throw new Unreadable($"an entry of {section} has no key");
                if (kind is null || !kinds.Contains(kind, StringComparer.OrdinalIgnoreCase)) throw new Unreadable($"{section}: the kind '{kind}' is not one this workspace lists ({string.Join(", ", kinds)})");
                found.Add(Make(side, kind, key, Find(text, $"\"{key}\"", from).Line));
            }
        }
        return found;
    }
}
