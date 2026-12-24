using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Daoris.Map;

/// <summary>An npm manifest provides its name and uses what each dependency section names, an alias by its target.</summary>
sealed partial class NpmReader : IFileReader
{
    static readonly string[] Sections = ["dependencies", "devDependencies", "peerDependencies", "optionalDependencies"];
    [GeneratedRegex(@"^npm:((?:@[^@/\s]+/)?[^@/:\s]+)(?:@.*)?$", RegexOptions.IgnoreCase)] private static partial Regex Alias();

    public string Name => "npm";
    public int Version => 2;
    public bool Claims(string path) => path == "package.json" || path.EndsWith("/package.json", StringComparison.Ordinal);

    public Findings Read(string path, string text)
    {
        using var document = JsonDocument.Parse(text, JsonText.Lenient);
        var root = JsonText.Root(document);
        var lines = JsonText.Lines(text);
        var found = new List<Found>();
        void Add(Side side, string name, Queue<int> at) => found.Add(new(side, new("package", "npm/" + name), at.Dequeue()));
        if (root.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String && name.GetString() is { Length: > 0 } provided)
            Add(Side.Provides, provided, lines[("", "name")]);
        foreach (var section in Sections)
        {
            if (!root.TryGetProperty(section, out var deps)) continue;
            if (deps.ValueKind != JsonValueKind.Object) throw new Unreadable($"{section} must be an object");
            foreach (var dep in deps.EnumerateObject())
            {
                if (dep.Value.ValueKind != JsonValueKind.String) throw new Unreadable($"{section}.{dep.Name} needs a package specifier");
                var spec = dep.Value.GetString()!.Trim();
                var target = dep.Name;
                if (spec.StartsWith("npm:", StringComparison.OrdinalIgnoreCase))
                {
                    var alias = Alias().Match(spec);
                    if (!alias.Success) throw new Unreadable($"Invalid npm alias for {dep.Name}");
                    target = alias.Groups[1].Value;
                }
                Add(Side.Consumes, target, lines[(section, dep.Name)]);
            }
        }
        return new(found, []);
    }
}

/// <summary>A .NET project provides its package and uses its package references, and the projects it references outside its own repository.</summary>
sealed class DotnetReader : IFileReader
{
    public string Name => "dotnet";
    public int Version => 1;
    public bool Claims(string path) => path.EndsWith(".csproj") || path.EndsWith(".fsproj") || path.EndsWith(".vbproj");

    public Findings Read(string path, string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var project = XDocument.Load(reader, LoadOptions.SetLineInfo).Root!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var (found, notes) = (new List<Found>(), new List<string>());
        int LineOf(XObject node) => ((IXmlLineInfo)node).LineNumber;
        void Add(Side side, string name, XObject at) => found.Add(new(side, new("package", "nuget/" + name), LineOf(at)));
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
        if (own is null) Add(Side.Provides, stem, project);
        else if (Resolved(own.Value, own) is { } provided) Add(Side.Provides, provided, own);
        foreach (var package in Named("PackageReference").Where(e => e.Attribute("Include") is not null))
            if (Resolved(package.Attribute("Include")!.Value, package) is { } id) Add(Side.Consumes, id, package);
        foreach (var reference in Named("ProjectReference").Where(e => e.Attribute("Include") is not null))
            if (Resolved(reference.Attribute("Include")!.Value, reference)?.Replace('\\', '/') is { } target && Leaves(path, target))
                Add(Side.Consumes, Path.GetFileNameWithoutExtension(target), reference);
        return new(found, notes);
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
}
