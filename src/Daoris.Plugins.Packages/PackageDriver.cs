using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Commands;
using Daoris.Driver;
using Daoris.Extension;
using Daoris.Hal.Protocol;
using Daoris.Plugins.Connections;

namespace Daoris.Plugins.Packages;

/// <summary>The plugin folder that agents of several makers already read: a plugin.json, skills as SKILL.md files, and programs that offer tools over MCP.
/// plugin.json lies in the folder itself, or in the hidden folder a maker keeps it in, whose name ends in `plugin`. A marketplace.json in either place
/// lists several such folders. No maker is named here: one whose layout differs in more than that brings a format of its own.</summary>
public sealed partial class PackageDriver : IPluginDriver, IExtension<IReadOnlyList<IPluginDriver>>
{
    const string Manifest = "plugin.json", Catalogue = "marketplace.json", Root = "PLUGIN_ROOT", Data = "PLUGIN_DATA";

    static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    // What the window shows of a plugin, or what this driver uses. Any other part of a manifest that brings something is named as not used.
    static readonly HashSet<string> Known = ["skills", "commands", "mcpServers", "author", "keywords", "interface", "tags", "repository"];
    static readonly string[] Foreign = ["agents", "hooks", "output-styles"];

    public string Format => Manifest;

    public IReadOnlyList<IPluginDriver> Extend(IReadOnlyList<IPluginDriver> current, Start start) => [.. current, this];

    sealed record Instructions(Skill Skill, string File, string Body);

    /// <summary>One plugin read whole. Prefix is how its maker's variables begin, as in `${PLUGIN_ROOT}`.</summary>
    sealed record Reading(Package Package, string Prefix, IReadOnlyList<Instructions> Skills, IReadOnlyDictionary<string, JsonElement> Servers);

    public async Task<IReadOnlyList<Package>> ReadAsync(ILease files, CancellationToken ct) =>
        [.. (await FindAsync(files, null, ct).ConfigureAwait(false)).Select(r => r.Package)];

    public async Task<string> RenderAsync(InUse plugin, string skill, string arguments, CancellationToken ct)
    {
        var found = (await OneAsync(plugin, ct).ConfigureAwait(false)).Skills.FirstOrDefault(s => s.Skill.Name == skill)
            ?? throw new JsonException($"The plugin has no skill {skill} any more. Read it again in Settings.");
        // Its file is named from the folder that was chosen, which may hold several plugins.
        var folder = Under(plugin.Folder, Parent(found.File)[plugin.Path.Length..].TrimStart('/'));
        var text = Variable().Replace(found.Body, match => match.Groups["name"].Value switch
        {
            var name when Names(name, Root) => plugin.Folder,
            var name when Names(name, Data) => plugin.Data,
            var name when Names(name, "SKILL_DIR") => folder,
            _ => match.Value,
        });
        var asked = arguments.Trim();
        if (text.Contains("$ARGUMENTS", StringComparison.Ordinal)) text = text.Replace("$ARGUMENTS", asked, StringComparison.Ordinal);
        else if (asked.Length > 0) text = $"{text.TrimEnd()}\n\nArguments: {asked}";
        return $"Files this skill names are in {folder}.\n\n{text.Trim()}";
    }

    public async Task<ConnectorStart> StartAsync(InUse plugin, string connector, CancellationToken ct)
    {
        var reading = await OneAsync(plugin, ct).ConfigureAwait(false);
        if (!reading.Servers.TryGetValue(connector, out var server) || server.Said("command") is not { } program)
            throw new JsonException($"The plugin has no program {connector} any more. Read it again in Settings.");
        string Fill(string text) => Variable().Replace(text, match =>
        {
            var name = match.Groups["name"].Value;
            return Names(name, Root) ? plugin.Folder : Names(name, Data) ? plugin.Data
                : plugin.Variables.TryGetValue(name, out var value) ? value
                : match.Groups["otherwise"] is { Success: true, Value: var otherwise } ? otherwise
                : throw new IOException($"{connector} needs the environment variable {name}, which is not set.");
        });
        // A program written with a folder is the plugin's own. A bare name is found on the PATH.
        string Own(string path) => Rooted(path) ? path : Under(plugin.Folder, Plain(path));
        program = Fill(program);
        if (program.StartsWith("./", StringComparison.Ordinal) || program.StartsWith(".\\", StringComparison.Ordinal)) program = Own(program);

        var environment = new Dictionary<string, string> { [Root] = plugin.Folder, [Data] = plugin.Data };
        (environment[$"{reading.Prefix}_ROOT"], environment[$"{reading.Prefix}_DATA"]) = (plugin.Folder, plugin.Data);
        if (server.Field("env") is { ValueKind: JsonValueKind.Object } own)
            foreach (var variable in own.EnumerateObject()) environment[variable.Name] = Fill(Text(variable.Value));
        return new([program, .. Items(server.Field("args")).Select(a => Fill(Text(a)))], server.Said("cwd") is { } folder ? Own(Fill(folder)) : plugin.Work ?? plugin.Folder, environment,
            server.ReadCount("timeout") is long limit and > 0 ? TimeSpan.FromMilliseconds(limit) : null);
    }

    public Task<IConnection> ConnectAsync(ProgramStreams streams, string folder, CancellationToken ct) =>
        new McpConnection(streams, folder).OpenAsync(ct);

    async Task<Reading> OneAsync(InUse plugin, CancellationToken ct) =>
        (await FindAsync(plugin.Files, plugin.Path, ct).ConfigureAwait(false)).FirstOrDefault()
            ?? throw new JsonException($"There is no plugin in {plugin.Folder} any more.");

    /// <summary>Every plugin the folder holds, or the one at a path in it.</summary>
    async Task<IReadOnlyList<Reading>> FindAsync(ILease files, string? only, CancellationToken ct)
    {
        List<Reading> found = [];
        if (await DescribedAsync(files, "", Catalogue, ct).ConfigureAwait(false) is { } listing)
            foreach (var entry in Items(listing.Content.Field("plugins")))
            {
                var name = entry.Said("name") ?? "?";
                // An entry that points outside this folder would have to be fetched first, which reading a folder never does.
                if (entry.Said("source") is not { } source || source.Contains("://", StringComparison.Ordinal))
                {
                    if (only is null) found.Add(Broken(name, "", "Its files are not in this folder. Get them, then choose the folder they are in."));
                    continue;
                }
                var path = Plain(source);
                if (only is not null && only != path) continue;
                try
                {
                    found.Add(await IsFolderAsync(files, path).ConfigureAwait(false) ? await PackageAsync(files, path, entry, listing.Prefix, ct).ConfigureAwait(false)
                        : Broken(name, path, $"Its folder, {path}, is not there."));
                }
                catch (Exception e) when (e is JsonException or HalFault or IOException) { found.Add(Broken(name, path, e.Message)); }
            }
        if (only is null or "" && found.All(r => r.Package.Path.Length > 0 || r.Package.Problem is not null)
            && await DescribedAsync(files, "", Manifest, ct).ConfigureAwait(false) is not null)
            found.Insert(0, await PackageAsync(files, "", default, "PLUGIN", ct).ConfigureAwait(false));
        return found;
    }

    static Reading Broken(string name, string path, string problem) =>
        new(new(name, name, path) { Problem = problem }, "PLUGIN", [], ImmutableDictionary<string, JsonElement>.Empty);

    async Task<Reading> PackageAsync(ILease files, string folder, JsonElement entry, string prefix, CancellationToken ct)
    {
        var described = await DescribedAsync(files, folder, Manifest, ct).ConfigureAwait(false);
        var manifest = described?.Content ?? default;
        // The plugin's own words come first. What lists it speaks for one that says nothing of itself.
        string? Said(string key) => manifest.Said(key) ?? entry.Said(key);
        var id = Said("name") ?? throw new JsonException($"{described?.File ?? Manifest} gives the plugin no name.");
        var skills = await SkillsAsync(files, folder, [manifest, entry], ct).ConfigureAwait(false);
        var servers = await ServersAsync(files, folder, [manifest, entry], ct).ConfigureAwait(false);
        List<string> unused = [];
        foreach (var part in Foreign) if (await IsFolderAsync(files, Under(folder, part)).ConfigureAwait(false)) unused.Add(part);
        if (manifest.ValueKind == JsonValueKind.Object)
            unused.AddRange(manifest.EnumerateObject().Where(p => Brings(p.Value) && !Known.Contains(p.Name) && !Foreign.Contains(p.Name)).Select(p => p.Name)
                .Concat(Foreign.Where(part => !unused.Contains(part) && Brings(manifest.Field(part)))).ToList());
        var package = new Package(id, Said("displayName") ?? Said("title") ?? manifest.Field("interface").Said("displayName") ?? id, folder)
        {
            Version = Said("version"), Description = Said("description"),
            Author = Said("author") ?? manifest.Field("author").Said("name") ?? entry.Field("author").Said("name"),
            Skills = [.. skills.Select(s => s.Skill)],
            Connectors = [.. servers.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => Program(s.Key, s.Value))],
            Unused = [.. unused],
            Problem = id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? null : $"Its name, {id}, may hold only letters, digits, - and _.",
        };
        return new(package, described?.Prefix ?? prefix, skills, servers);
    }

    // A part itself, or the path of the file or folder that holds it. Plain words only describe.
    static bool Brings(JsonElement value) => value.ValueKind is JsonValueKind.Object or JsonValueKind.Array
        || value.ValueKind == JsonValueKind.String && value.GetString()!.StartsWith("./", StringComparison.Ordinal);

    static Connector Program(string name, JsonElement server) => server.Said("command") is { } command
        ? new(name, CommandLine.Write(Items(server.Field("args")).Select(Text).Prepend(command)))
        : new(name, server.Said("url") ?? "") { Problem = server.Said("url") is null ? "It names no program to start." : "It is reached over the network. Daoris uses only the programs a plugin starts here." };

    /// <summary>A file of this name in the folder, or in a hidden one whose name ends in `plugin`. Prefix is what that maker's variables begin with.</summary>
    static async Task<(JsonElement Content, string File, string Prefix)?> DescribedAsync(ILease files, string folder, string name, CancellationToken ct)
    {
        if (!await IsFolderAsync(files, folder).ConfigureAwait(false)) return null;
        var hidden = (await files.ListAsync(folder).ConfigureAwait(false)).Where(e => e.Entry.Folder).Select(e => e.Path)
            .Where(path => Last(path) is ['.', ..] at && at.EndsWith("plugin", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal);
        foreach (var place in hidden.Prepend(folder))
            if (await JsonAsync(files, Under(place, name), ct).ConfigureAwait(false) is { } content)
                return (content, Under(place, name), place == folder ? "PLUGIN" : Last(place)[1..].Replace('-', '_').ToUpperInvariant());
        return null;
    }

    static async Task<IReadOnlyList<Instructions>> SkillsAsync(ILease files, string folder, JsonElement[] described, CancellationToken ct)
    {
        List<string> found = [];
        foreach (var at in Places(folder, "skills", described))
        {
            if (await files.StatAsync(Under(at, "SKILL.md")).ConfigureAwait(false) is not null) { found.Add(Under(at, "SKILL.md")); continue; }
            if (!await IsFolderAsync(files, at).ConfigureAwait(false)) continue;
            foreach (var (path, entry) in (await files.ListAsync(at).ConfigureAwait(false)).OrderBy(e => e.Path, StringComparer.Ordinal))
                if (entry.Folder && await files.StatAsync(Under(path, "SKILL.md")).ConfigureAwait(false) is not null) found.Add(Under(path, "SKILL.md"));
        }
        foreach (var at in Places(folder, "commands", described))
        {
            if (await IsFolderAsync(files, at).ConfigureAwait(false))
                found.AddRange((await files.ListAsync(at).ConfigureAwait(false)).Where(e => !e.Entry.Folder).Select(e => e.Path)
                    .Where(path => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal));
            else if (await files.StatAsync(at).ConfigureAwait(false) is not null) found.Add(at);
        }
        List<Instructions> read = [];
        foreach (var file in found.Distinct())
        {
            if (await files.ReadAsync(file, ct).ConfigureAwait(false) is not { } bytes) continue;
            var (fields, body) = FrontMatter.Read(Words(bytes));
            var name = fields.GetValueOrDefault("name") is { Length: > 0 } said ? said
                : Last(file) == "SKILL.md" ? Parent(file) is { Length: > 0 } parent ? Last(parent) : "skill" : Last(file)[..^3];
            var description = fields.GetValueOrDefault("description") is { Length: > 0 } told ? told
                : body.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0 && line[0] != '#') ?? name;
            if (read.All(r => r.Skill.Name != name))
                read.Add(new(new(name, description)
                {
                    Hint = fields.GetValueOrDefault("argument-hint") is { Length: > 0 } hint ? hint : null,
                    Asked = fields.GetValueOrDefault("disable-model-invocation") == "true", Hidden = fields.GetValueOrDefault("user-invocable") == "false",
                }, file, body));
        }
        return read;
    }

    static async Task<IReadOnlyDictionary<string, JsonElement>> ServersAsync(ILease files, string folder, JsonElement[] described, CancellationToken ct)
    {
        var servers = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        void Add(JsonElement content)
        {
            var listed = content.Field("mcpServers") is { ValueKind: JsonValueKind.Object } inner ? inner : content;
            if (listed.ValueKind == JsonValueKind.Object)
                foreach (var server in listed.EnumerateObject()) servers.TryAdd(server.Name, server.Value);
        }
        if (await JsonAsync(files, Under(folder, ".mcp.json"), ct).ConfigureAwait(false) is { } usual) Add(usual);
        foreach (var item in described.SelectMany(d => Items(d.Field("mcpServers"))))
            if (item.ValueKind != JsonValueKind.String) Add(item);
            else Add(await JsonAsync(files, Under(folder, Plain(item.GetString()!)), ct).ConfigureAwait(false)
                ?? throw new JsonException($"The plugin names {item.GetString()}, which is not there."));
        return servers;
    }

    // The usual folder, then each one the manifest names beside it.
    static IEnumerable<string> Places(string folder, string key, JsonElement[] described) =>
        described.SelectMany(d => Items(d.Field(key))).Where(i => i.ValueKind == JsonValueKind.String).Select(i => Plain(i.GetString()!))
            .Prepend(key).Select(path => Under(folder, path)).Distinct();

    /// <summary>One value, or each of several.</summary>
    static IEnumerable<JsonElement> Items(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.EnumerateArray(), JsonValueKind.Undefined or JsonValueKind.Null => [], _ => [value],
    };

    static string Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    static async Task<JsonElement?> JsonAsync(ILease files, string path, CancellationToken ct)
    {
        if (await files.ReadAsync(path, ct).ConfigureAwait(false) is not { } bytes) return null;
        try { return JsonElement.Parse(Words(bytes), Lenient); }
        catch (JsonException e) { throw new JsonException($"{path} is not JSON: {e.Message}", e); }
    }

    // An editor may write a mark before the first letter.
    static string Words(byte[] bytes) => System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');

    static async Task<bool> IsFolderAsync(ILease files, string path) => await files.StatAsync(path).ConfigureAwait(false) is { Folder: true };

    static string Plain(string path) => string.Join('/', path.Replace('\\', '/').Split('/').Where(name => name is not ("" or ".")));
    static string Under(string folder, string path) => folder.Length == 0 ? path : path.Length == 0 ? folder : $"{folder.TrimEnd('/')}/{path}";
    static string Last(string path) => path[(path.LastIndexOf('/') + 1)..];
    static string Parent(string path) => path.LastIndexOf('/') is >= 0 and var at ? path[..at] : "";
    static bool Rooted(string path) => path is ['/' or '\\', ..] or [_, ':', ..];
    static bool Names(string variable, string what) => variable == what || variable.EndsWith("_" + what, StringComparison.Ordinal);

    [GeneratedRegex(@"\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(:-(?<otherwise>[^}]*))?\}")]
    private static partial Regex Variable();
}
