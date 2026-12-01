using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Daoris.Doctrine;

/// <summary>One entry: a procedure and the moment it applies. A file of at most 60 lines with front matter `name` and `when`.</summary>
public sealed record Entry(string Name, string When, string Body)
{
    /// <summary>The agent's skill file: front matter `name` and `description` (the moment it applies), then the body.</summary>
    public string Skill => $"---\nname: {Name}\ndescription: {When}\n---\n{Body}";

    public static Entry Parse(string text, string fallbackName)
    {
        var lines = Text.Normal(text).Split('\n');
        var fields = new Dictionary<string, string>();
        var at = 0;
        if (lines.Length > 0 && lines[0].Trim() == "---")
        {
            for (at = 1; at < lines.Length && lines[at].Trim() != "---"; at++)
            {
                var colon = lines[at].IndexOf(':');
                if (colon > 0) fields[lines[at][..colon].Trim()] = lines[at][(colon + 1)..].Trim();
            }
            at++;
        }
        var body = string.Join('\n', lines.Skip(at)).TrimStart('\n');
        return new Entry(fields.GetValueOrDefault("name", fallbackName), fields.GetValueOrDefault("when", ""), body.EndsWith('\n') ? body : body + "\n");
    }
}

/// <summary>What the tool installs: the rules and the entries. Its version is a digest of both, so a changed canon is a new version.</summary>
public sealed class Canon
{
    public string Rules { get; }
    public IReadOnlyList<Entry> Entries { get; }
    public string Version { get; }

    Canon(string rules, IEnumerable<Entry> entries)
    {
        Rules = Text.Normal(rules);
        Entries = [.. entries.OrderBy(e => e.Name, StringComparer.Ordinal)];
        Version = Text.Sha(Rules + string.Concat(Entries.Select(e => "\0" + e.Skill)))[..12].ToLowerInvariant();
    }

    public static Canon FromFolder(string folder)
    {
        var entries = Directory.Exists(Path.Combine(folder, "entries"))
            ? Directory.EnumerateFiles(Path.Combine(folder, "entries"), "*.md").Select(f => Entry.Parse(File.ReadAllText(f), Path.GetFileNameWithoutExtension(f)))
            : [];
        return new Canon(File.ReadAllText(Path.Combine(folder, "rules.md")), entries);
    }

    public static Canon Embedded()
    {
        var assembly = Assembly.GetExecutingAssembly();
        string Read(string name)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        var entries = assembly.GetManifestResourceNames().Where(n => n.StartsWith("entries/", StringComparison.Ordinal))
            .Select(n => Entry.Parse(Read(n), Path.GetFileNameWithoutExtension(n)));
        return new Canon(Read("rules.md"), entries);
    }
}

static class Text
{
    public static string Normal(string text) => text.Replace("\r\n", "\n");

    public static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normal(text))));

    /// <summary>A file's text exactly: a byte-order mark stays a character, so writing it back is the same bytes.</summary>
    public static string Read(string path) => Encoding.UTF8.GetString(File.ReadAllBytes(path));

    /// <summary>A write that never leaves half a file: the text beside it first, then moved over.</summary>
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, new UTF8Encoding(false).GetBytes(text));
        File.Move(temp, path, true);
    }
}
