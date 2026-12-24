using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Plugins;

/// <summary>What this service keeps in a plugin's registration: where its files are, and what it offered when they were last read. A session is offered exactly
/// this, so a package that changed since shows its new words to nobody until the person reads it again.</summary>
public sealed record Installed(string Format, string Folder, string Path, string Read)
{
    public string? Version { get; init; }
    public string? Description { get; init; }
    public string? Author { get; init; }
    public ImmutableArray<Offer> Offers { get; init; } = [];
    public ImmutableArray<Listing> Connectors { get; init; } = [];
    public ImmutableArray<string> Unused { get; init; } = [];

    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>The registration of an installed plugin, none where another build wrote what this one cannot read.</summary>
    public static Installed? Of(Plugin plugin)
    {
        try { return plugin.Package.Deserialize<Installed>(Wire) is { Format: not null, Folder: not null, Path: not null } read ? read : null; }
        catch (JsonException) { return null; }
    }

    internal static string Print<T>(T value) => Convert.ToHexStringLower(
        System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, Wire)))[..16];

    // One line of a tool's description, enough to recognise it. Agents read the whole one from its door.
    static string Summary(string text)
    {
        var line = text.Trim().Split('\n', 2)[0].Trim();
        return line.Length <= 200 ? line : line[..(char.IsHighSurrogate(line[198]) ? 198 : 199)] + "…";
    }

    /// <summary>The settings file that registers a package with the tools its connectors listed. Every tool and every skill is one of its doors.</summary>
    internal static string Register(string format, string folder, Package package, bool? enabled,
        IReadOnlyList<(Connector Connector, IReadOnlyList<Tool> Tools)> listed)
    {
        const int longest = 4096;
        var (offers, doors, cells) = (new List<Offer>(), new JsonObject(), new JsonObject());
        void Add(string name, string description, JsonNode input, Func<string, Offer> offer, bool asks = false)
        {
            // A door is plain letters. What the package calls its tool stays in the offer.
            var plain = string.Concat(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));
            var door = $"plugin.{package.Id}.{plain}";
            for (var n = 2; doors.ContainsKey(door); n++) door = $"plugin.{package.Id}.{plain}_{n}";
            doors[door] = new JsonObject
            {
                ["kind"] = RuntimeProtocol.Act(door), ["is"] = "plugin", ["input"] = input,
                ["description"] = description.Length <= longest ? description : description[..longest],
            };
            if (asks) cells[door] = "ask";
            offers.Add(offer(door));
        }

        foreach (var (connector, tools) in listed)
        foreach (var tool in tools)
            Add(connector.Name == package.Id ? tool.Name : $"{connector.Name}.{tool.Name}",
                string.IsNullOrWhiteSpace(tool.Description) ? $"{tool.Title ?? tool.Name} of {package.Title}." : tool.Description,
                JsonNode.Parse(tool.Input.GetRawText())!,
                door => new(door, tool.Name, tool.Title ?? tool.Name, Summary(tool.Description)) { Connector = connector.Name, Asks = tool.Destructive },
                tool.Destructive);
        foreach (var skill in package.Skills)
            Add($"skill.{skill.Name}", $"{(skill.Asked ? "Only when the person asks for it by name. " : "")}{skill.Description}\n\n" +
                $"This is the skill {skill.Name} of {package.Title}. Call it for its instructions, then follow them.",
                new JsonObject
                {
                    ["type"] = "object", ["additionalProperties"] = false,
                    ["properties"] = new JsonObject { ["arguments"] = new JsonObject
                        { ["type"] = "string", ["description"] = $"What to use it on{(skill.Hint is { } hint ? $": {hint}" : ", if anything")}." } },
                },
                door => new(door, skill.Name, skill.Name, Summary(skill.Description)) { Hint = skill.Hint, Hidden = skill.Hidden });

        var installed = new Installed(format, folder, package.Path, Print(package))
        {
            Version = package.Version, Description = package.Description, Author = package.Author, Offers = [.. offers], Unused = package.Unused,
            Connectors = [.. listed.Select(l => new Listing(l.Connector.Name, l.Connector.Runs, Print(l.Tools)) { Problem = l.Connector.Problem })],
        };
        var registration = new JsonObject
        {
            ["version"] = 1,
            ["plugin"] = new JsonObject
            {
                ["title"] = package.Title, ["enabled"] = enabled ?? package.Enabled, ["package"] = JsonSerializer.SerializeToNode(installed, Wire),
            },
            ["doors"] = doors, ["defaults"] = new JsonObject { ["doors"] = cells },
        };
        return registration.ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}

/// <summary>One of its tools, by the door agents call it through. A skill has no connector.</summary>
public sealed record Offer(string Door, string Name, string Title, string Summary)
{
    public string? Connector { get; init; }
    public string? Hint { get; init; }
    public bool Asks { get; init; }
    public bool Hidden { get; init; }
}

/// <summary>A connector as its tools were listed. Problem says why there are none.</summary>
public sealed record Listing(string Name, string Runs, string Read)
{
    public string? Problem { get; init; }
}

/// <summary>A plugin a folder holds. Installed is the folder one of its name was already installed from.</summary>
public sealed record Found(string Format, Package Package, string? Installed);
