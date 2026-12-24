using System.Text.Json;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace Daoris.Map;

/// <summary>A YAML file's one document. YamlDotNet reads the format; what a merge key brings into a mapping is followed here, with the line it is written on.</summary>
static class Yaml
{
    // Nodes are built by recursion, so a file's depth is bounded as the platform bounds JSON's.
    const int Deepest = 64;

    sealed class Bounded(IParser inner) : IParser
    {
        int depth;
        public ParsingEvent? Current => inner.Current;

        public bool MoveNext()
        {
            if (!inner.MoveNext()) return false;
            if ((depth += Current!.NestingIncrease) > Deepest) throw new Unreadable($"line {Current.Start.Line} is nested too deeply");
            return true;
        }
    }

    public static YamlMappingNode Root(string text)
    {
        var stream = new YamlStream();
        stream.Load(new Bounded(new Parser(new StringReader(text))));
        if (stream.Documents.Count > 1) throw new Unreadable($"line {stream.Documents[1].RootNode.Start.Line} begins another document");
        var root = stream.Documents.FirstOrDefault()?.RootNode;
        return root is null || Empty(root) ? new() : root as YamlMappingNode ?? throw new Unreadable("it is not a mapping");
    }

    public static bool Empty(YamlNode node) => node is YamlScalarNode { Value: null or "" };

    /// <summary>A mapping's keys and values: its own, then what it merges in and does not have itself. No mapping is entered twice, so one that merges itself ends.</summary>
    public static IEnumerable<(YamlScalarNode Key, YamlNode Value)> Entries(YamlNode map)
    {
        var known = new HashSet<string?>();
        var entered = new HashSet<YamlNode>(ReferenceEqualityComparer.Instance);
        var left = new Stack<YamlNode>([map]);
        while (left.TryPop(out var node))
        {
            if (!entered.Add(node)) continue;
            // Of several, the first says it, with all it merges in itself.
            if (node is YamlSequenceNode several) foreach (var each in several.Reverse()) left.Push(each);
            if (node is not YamlMappingNode here) continue;
            foreach (var (key, value) in here)
                if (key is not YamlScalarNode name) continue;
                else if (name.Value == "<<") left.Push(value);
                else if (known.Add(name.Value)) yield return (name, value);
        }
    }

    public static YamlNode? Get(YamlNode map, string key) => Entries(map).FirstOrDefault(entry => entry.Key.Value == key).Value;

    public static int LineOf(YamlNode node) => (int)node.Start.Line;
}

/// <summary>A service that builds provides the image it names (else its own name); one that only runs an image uses it, its tag and digest cut. A name is joined to another by the same text only.</summary>
sealed partial class ComposeReader : IFileReader
{
    [GeneratedRegex(@"(^|/)(docker-)?compose[^/]*\.ya?ml$", RegexOptions.IgnoreCase)] private static partial Regex FileName();

    public string Name => "compose";
    public int Version => 3;
    public bool Claims(string path) => FileName().IsMatch(path);

    public Findings Read(string path, string text)
    {
        var (found, notes) = (new List<Found>(), new List<string>());
        if (Yaml.Get(Yaml.Root(text), "services") is not { } services || Yaml.Empty(services)) return new(found, notes);
        void Add(Side side, string image, YamlNode at) => found.Add(new(side, new("infra", "image/" + image), Yaml.LineOf(at)));
        foreach (var (name, service) in services is YamlMappingNode ? Yaml.Entries(services) : throw new Unreadable($"line {Yaml.LineOf(services)}: services needs a mapping"))
        {
            if (service is not YamlMappingNode && !Yaml.Empty(service)) throw new Unreadable($"line {Yaml.LineOf(service)}: the service {name.Value} needs a mapping");
            var builds = Yaml.Get(service, "build") is not null;
            if (Yaml.Get(service, "image") is not { } image)
            {
                if (builds) Add(Side.Provides, name.Value!, name);
                continue;
            }
            // `!reset` and `!override` change what another file says, so the name alone would not be what runs.
            if (image is not YamlScalarNode { Value: { Length: > 0 } written } || !image.Tag.IsEmpty) throw new Unreadable($"line {Yaml.LineOf(image)} needs an image name");
            if (written.Contains('$')) notes.Add($"line {Yaml.LineOf(image)}: the image of {name.Value} is written with a variable, so its name is not known");   // said, never read as a key
            else Add(builds ? Side.Provides : Side.Consumes, ImageName(written), image);
        }
        return new(found, notes);
    }

    static string ImageName(string image)
    {
        var name = image.Split('@')[0];
        var colon = name.IndexOf(':', name.LastIndexOf('/') + 1);
        return colon < 0 ? name : name[..colon];
    }
}

/// <summary>An OpenAPI description, in JSON or YAML, provides the API its title names. Who calls it is not in the file.</summary>
sealed partial class OpenApiReader : IFileReader
{
    [GeneratedRegex(@"(^|/)([\w.\-]*[.\-_])?(openapi|swagger)\.(json|ya?ml)$", RegexOptions.IgnoreCase)] private static partial Regex FileName();

    public string Name => "openapi";
    public int Version => 3;
    public bool Claims(string path) => FileName().IsMatch(path);

    public Findings Read(string path, string text)
    {
        var (title, line) = path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? FromJson(text) : FromYaml(text);
        return string.IsNullOrWhiteSpace(title) ? throw new Unreadable("it has no info.title") : new([new(Side.Provides, new("api", title), line)], []);
    }

    static (string?, int) FromJson(string text)
    {
        using var document = JsonDocument.Parse(text, JsonText.Lenient);
        return JsonText.Root(document).TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object && info.TryGetProperty("title", out var title) &&
            title.ValueKind == JsonValueKind.String ? (title.GetString(), JsonText.Lines(text)[("info", "title")].Dequeue()) : default;
    }

    static (string?, int) FromYaml(string text) =>
        Yaml.Get(Yaml.Root(text), "info") is { } info && Yaml.Get(info, "title") is YamlScalarNode title ? (title.Value, Yaml.LineOf(title)) : default;
}
