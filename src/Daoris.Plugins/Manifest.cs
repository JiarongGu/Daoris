using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Kernel;

namespace Daoris.Plugins;

/// <summary>Why a plugin or a press about one was refused: a manifest that does not read, a press that is not the owner's, a route nobody serves.</summary>
/// <summary>A refusal: its message is the console's and the log's, its reason the catalogue's words the window says it in.</summary>
public sealed class PluginRefusedException(string message, Daoris.Kernel.Rows.Words reason) : InvalidOperationException(message)
{
    public Daoris.Kernel.Rows.Words Reason { get; } = reason;
}

/// <summary>A plugin's `plugin.json` (D64, D387), read whole before anything runs: its id, its version, the wire it speaks, the command that starts it where
/// it speaks, and its sections (`agents`, `servers`, `tools`, `routes`, `subscribes`, `rows`). Surface is what the owner grants: the command and each section's
/// entries (`routes/land`), each with its declaration; a grant names the surface's digest, so a changed surface needs a new grant and a new version alone
/// does not. Daoris knows no plugin by name: what one offers is what its manifest declares. Its sign-in is in its surface too (D389): `secrets`, each a secret of
/// the owner's it asks for by name with what it is for, handed to its process alone on its request; `cli`, each a host CLI whose own login it uses.</summary>
public sealed partial record Manifest(string Id, string Version, int Wire, IReadOnlyList<string> Command, IReadOnlyDictionary<string, string> Surface)
{
    public const string File = "plugin.json";
    /// <summary>The one wire this build speaks: `deliver` to the plugin, `answer` and `emit` from it, JSON-RPC notifications on its stdio.</summary>
    public const int SpokenWire = 1;

    static readonly string[] Sections = ["agents", "servers", "tools", "routes", "subscribes", "rows", "secrets", "cli"];
    /// <summary>The sections a plugin serves or uses through its own process, so a manifest that declares one names the command that starts it.</summary>
    static readonly string[] Spoken = ["tools", "routes", "subscribes", "rows", "secrets", "cli"];

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex Named();

    public string Digest => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('\n', Surface.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} {p.Value}")))));

    /// <summary>The entries' names of one section.</summary>
    public IReadOnlyList<string> Of(string section) => [.. Surface.Keys.Where(k => k.StartsWith(section + "/", StringComparison.Ordinal)).Select(k => k[(section.Length + 1)..])];

    /// <summary>The secrets it asks for, each with what it is for, as the owner's switch names them.</summary>
    public IReadOnlyList<(string Name, string For)> Asks() => [.. Of("secrets").Select(name => (name, JsonDocument.Parse(Surface["secrets/" + name]).RootElement.GetProperty("for").GetString()!))];

    /// <summary>The manifest in <paramref name="folder"/>; refused, with its reason, where any part of it does not read.</summary>
    public static Manifest Read(string folder)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(folder, File)));
            root = document.RootElement.Clone();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { throw Refuse($"{File} does not read: {e.Message}", "plugins.refused.unreadable"); }
        if (root.ValueKind != JsonValueKind.Object) throw Refuse($"{File} is not an object", "plugins.refused.unreadable");
        foreach (var part in root.EnumerateObject())
            if (part.Name is not ("id" or "version" or "wire" or "command" or "name" or "description") && !Sections.Contains(part.Name))
                throw Refuse($"{File} has a part this build does not read: '{part.Name}'", "plugins.refused.part", ("part", part.Name));
        var id = Text(root, "id") is { } named && Named().IsMatch(named) ? named : throw Refuse("its id is missing, or not lower-case letters, digits and '-'", "plugins.refused.manifest", ("field", "id"));
        if (id is "held" or "emitted") throw Refuse($"its id '{id}' is reserved: the plugins unit keeps a folder of that name beside the plugins'", "plugins.refused.reserved", ("plugin", id));
        var version = Text(root, "version") ?? throw Refuse("its version is missing", "plugins.refused.manifest", ("field", "version"));
        var wire = root.TryGetProperty("wire", out var w) && w.ValueKind == JsonValueKind.Number && w.TryGetInt32(out var n) ? n : throw Refuse("its wire is missing or not an integer", "plugins.refused.manifest", ("field", "wire"));
        if (wire != SpokenWire) throw Refuse($"it speaks wire {wire}; this build speaks wire {SpokenWire}", "plugins.refused.wire", ("wire", wire.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("spoken", SpokenWire.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var surface = new Dictionary<string, string>();
        List<string> command = [];
        if (root.TryGetProperty("command", out var c))
        {
            if (c.ValueKind != JsonValueKind.Array || c.GetArrayLength() == 0 || c.EnumerateArray().Any(word => word.ValueKind != JsonValueKind.String))
                throw Refuse("its command is not a list of words", "plugins.refused.manifest", ("field", "command"));
            command = [.. c.EnumerateArray().Select(word => word.GetString()!)];
            surface["command"] = JsonSerializer.Serialize(c);
        }
        foreach (var section in Sections.Where(s => root.TryGetProperty(s, out _)))
        {
            var entries = root.GetProperty(section);
            if (entries.ValueKind != JsonValueKind.Array) throw Refuse($"its '{section}' is not a list", "plugins.refused.section", ("section", section));
            foreach (var entry in entries.EnumerateArray())
            {
                var name = section is "subscribes" or "cli" ? (entry.ValueKind == JsonValueKind.String ? entry.GetString() : null) : Text(entry, "name");
                if (string.IsNullOrEmpty(name) || name.Contains('/') || name.Contains('@')) throw Refuse($"an entry of its '{section}' has no plain name", "plugins.refused.entry", ("section", section));
                if (section == "secrets" && !ISecrets.Named(name)) throw Refuse($"its secret '{name}' is not a secret's name: letters, digits, '-', '_' and '.'", "plugins.refused.secret-name", ("name", name));
                if (section == "secrets" && string.IsNullOrWhiteSpace(Text(entry, "for"))) throw Refuse($"its secret {name} does not say what it is for", "plugins.refused.for", ("name", name));
                if (!surface.TryAdd($"{section}/{name}", JsonSerializer.Serialize(entry))) throw Refuse($"its '{section}' names {name} twice", "plugins.refused.twice", ("section", section), ("name", name));
            }
        }
        if (command.Count == 0 && Spoken.Any(s => surface.Keys.Any(k => k.StartsWith(s + "/", StringComparison.Ordinal))))
            throw Refuse("it declares what its own process serves but no command that starts it", "plugins.refused.no-command");
        var manifest = new Manifest(id, version, wire, command, surface);
        if (command.Count > 0) manifest.Program(folder);   // its folder stands for the app folder it is copied to
        return manifest;
    }

    /// <summary>The program its command starts: a path the manifest declares absolute, as written (the owner saw it in the surface), else a file of its
    /// app folder, resolved there. One that leads out of the app folder, its data folder among them, is refused: nothing a plugin wrote into its data
    /// can be started as it.</summary>
    public string Program(string app)
    {
        var word = Command[0];
        if (Path.IsPathFullyQualified(word)) return word;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(app)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(word.Replace("${plugin}", root), root);
        return !word.Contains("${data}") && full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full
            : throw Refuse($"its command '{word}' starts a program outside its app folder: name one in it, or one by its full path", "plugins.refused.outside", ("command", word));
    }

    /// <summary>What a surface gains (`+`), loses (`-`) and declares anew (`~`) against the one granted, in order.</summary>
    public static IReadOnlyList<string> Changes(Manifest from, Manifest to) =>
    [
        .. to.Surface.Keys.Except(from.Surface.Keys).Order(StringComparer.Ordinal).Select(k => "+ " + k),
        .. from.Surface.Keys.Except(to.Surface.Keys).Order(StringComparer.Ordinal).Select(k => "- " + k),
        .. to.Surface.Where(p => from.Surface.TryGetValue(p.Key, out var was) && was != p.Value).Select(p => "~ " + p.Key).Order(StringComparer.Ordinal),
    ];

    static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal static PluginRefusedException Refuse(string why, string key, params (string Name, string Value)[] args) =>
        new(why, new Daoris.Kernel.Rows.Words(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value)));
}
