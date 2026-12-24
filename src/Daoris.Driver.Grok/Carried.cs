using System.Collections.Immutable;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Daoris.Configuration;
using Daoris.Driver.Acp;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Grok;

/// <summary>What a launch brings of the setup already made for Grok (note 117). Grok reads its account's home by itself, and the person's folders of other
/// makers, which it has switches for. A project's folder it leaves alone until the person trusts it there, so what a role chose of one is handed over.</summary>
public sealed partial record Carried
{
    public static Carried Nothing { get; } = new();

    /// <summary>What the program is told to leave out, by variable.</summary>
    internal ImmutableSortedDictionary<string, string> Switches { get; private init; } = ImmutableSortedDictionary<string, string>.Empty;
    /// <summary>Folders of skills and commands it is told of.</summary>
    internal ImmutableArray<string> Folders { get; private init; } = [];
    internal AcpSetup Session { get; private init; } = AcpSetup.Nothing;

    // Grok reads each of these that a folder has.
    static readonly string[] Named = ["AGENTS.md", "Agents.md", "AGENT.md", "CLAUDE.md", "Claude.md", "CLAUDE.local.md"];
    static readonly string[] Vendors = ["claude", "cursor"];
    static readonly (string Cell, SetupPart Part)[] Cells = [("rules", SetupPart.Instructions), ("agents", SetupPart.Instructions), ("skills", SetupPart.Skills), ("mcps", SetupPart.Mcp)];

    public static async Task<Carried> ReadAsync(SetupReader setup, IReadOnlyDictionary<string, string> variables, StringComparer paths)
    {
        bool Chosen(SetupPart part) => setup.Start.Setup.Has(SetupFrom.Personal, part);
        // A hook can approve in the person's place, and a trusted folder would let the project's run.
        var off = Vendors.SelectMany(vendor => Cells.Where(c => !Chosen(c.Part)).Select(c => c.Cell).Append("hooks").Select(cell => $"GROK_{vendor}_{cell}_ENABLED".ToUpperInvariant()));
        var switches = off.ToImmutableSortedDictionary(name => name, _ => "false").Add("GROK_FOLDER_TRUST", "1");
        // What Grok kept of other sessions is a habit of its own, and nothing on the record would say that it shaped this one.
        if (!Chosen(SetupPart.Settings)) switches = switches.Add("GROK_MEMORY", "0");

        var person = setup.Home + "/.grok";
        var home = SetupReader.Slashed(variables.GetValueOrDefault(Launch.Home) ?? person);
        List<string> told = [], folders = [];
        var servers = ImmutableArray<JsonObject>.Empty;
        string? trusts = null;
        foreach (var from in setup.Places)
        {
            var root = setup.Root(from);
            if (from == SetupFrom.Personal)
            {
                var config = await SettingsAsync(from, home, BroughtState.Here, BroughtState.Always).ConfigureAwait(false);
                await FolderAsync(from, home, handed: false, BroughtState.Always).ConfigureAwait(false);
                if (!paths.Equals(home, person) && setup.Home.Length > 0)
                {
                    await SettingsAsync(from, person, BroughtState.Unsupported, BroughtState.Unchosen).ConfigureAwait(false);
                    await FolderAsync(from, person, handed: true, BroughtState.Unchosen).ConfigureAwait(false);
                }
                await SkillsAsync(from, root + "/.agents", handed: false, BroughtState.Always).ConfigureAwait(false);
                foreach (var vendor in Vendors)
                {
                    // The person can have turned one off in Grok, and it stays off.
                    bool On(string cell) => !config.Any(t => t.Name is ["compat", var v] && v == vendor && t.Says(cell, "false"));
                    var folder = $"{root}/.{vendor}";
                    if (On("agents")) await FilesAsync(from, folder, Named, handed: false, BroughtState.Unchosen).ConfigureAwait(false);
                    if (On("rules")) await RulesAsync(from, folder, handed: false, BroughtState.Unchosen).ConfigureAwait(false);
                    if (On("skills")) await SkillsAsync(from, folder, handed: false, BroughtState.Unchosen).ConfigureAwait(false);
                    if (On("mcps")) await ServersAsync(from, vendor == "claude" ? root + "/.claude.json" : folder + "/mcp.json").ConfigureAwait(false);
                }
                continue;
            }
            // Where the person trusts the folder in Grok, Grok reads the project by itself.
            trusts = await setup.TextAsync(SetupPart.Settings, from, home + "/trusted_folders.toml").ConfigureAwait(false);
            var trusted = trusts is not null && Tables(trusts).Any(t => t.Name is ["folders", var place] && t.Says("trusted", "true")
                && paths.Equals(SetupReader.Slashed(place), root));
            var otherwise = trusted ? BroughtState.Always : BroughtState.Unchosen;
            await FilesAsync(from, root, Named, !trusted, otherwise).ConfigureAwait(false);
            await SettingsAsync(from, root + "/.grok", trusted ? BroughtState.Here : BroughtState.Unsupported, otherwise).ConfigureAwait(false);
            foreach (var name in new[] { ".grok", ".agents", ".claude" })
            {
                // The switches of another maker's folder count for a project's too.
                bool Reads(SetupPart part) => trusted && (name != ".claude" || Chosen(part));
                if (name == ".claude") await FilesAsync(from, $"{root}/{name}", ["CLAUDE.md"], !Reads(SetupPart.Instructions), Left(SetupPart.Instructions)).ConfigureAwait(false);
                if (name != ".agents") await RulesAsync(from, $"{root}/{name}", !Reads(SetupPart.Instructions), Left(SetupPart.Instructions)).ConfigureAwait(false);
                await SkillsAsync(from, $"{root}/{name}", !Reads(SetupPart.Skills), Left(SetupPart.Skills)).ConfigureAwait(false);
                BroughtState Left(SetupPart part) => Reads(part) ? BroughtState.Always : BroughtState.Unchosen;
            }
            servers = await AcpSetup.ServersAsync(setup, from, root + "/.mcp.json", variables, otherwise).ConfigureAwait(false);
        }
        return new()
        {
            Switches = switches, Folders = [.. folders],
            Session = new(setup.Found) { Servers = servers, Meta = told.Count > 0 ? new() { ["rules"] = string.Join("\n\n", told) } : null },
        };

        // One thing, told as what the choice makes of it: brought, or what is left where it was not chosen.
        BroughtState? State(SetupPart part, SetupFrom from, BroughtState brought, BroughtState otherwise) =>
            setup.Look(part, from) switch { BroughtState.Here => brought, BroughtState.Unchosen => otherwise, var state => state };

        async Task FolderAsync(SetupFrom from, string folder, bool handed, BroughtState otherwise)
        {
            await FilesAsync(from, folder, Named, handed, otherwise).ConfigureAwait(false);
            await RulesAsync(from, folder, handed, otherwise).ConfigureAwait(false);
            await SkillsAsync(from, folder, handed, otherwise).ConfigureAwait(false);
        }

        async Task FilesAsync(SetupFrom from, string folder, string[] names, bool handed, BroughtState otherwise)
        {
            var there = await setup.ListAsync(SetupPart.Instructions, from, folder).ConfigureAwait(false);
            foreach (var name in names.Where(name => there.TryGetValue(name, out var holds) && !holds)) await TellAsync(from, folder, name, handed, otherwise).ConfigureAwait(false);
        }

        async Task RulesAsync(SetupFrom from, string folder, bool handed, BroughtState otherwise)
        {
            foreach (var (name, holds) in await setup.ListAsync(SetupPart.Instructions, from, folder + "/rules").ConfigureAwait(false))
                if (!holds && name.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) await TellAsync(from, folder, "rules/" + name, handed, otherwise).ConfigureAwait(false);
        }

        async Task TellAsync(SetupFrom from, string folder, string name, bool handed, BroughtState otherwise)
        {
            if (State(SetupPart.Instructions, from, BroughtState.Here, otherwise) is not { } state) return;
            var path = $"{folder}/{name}";
            if (handed && state == BroughtState.Here)
            {
                if (await setup.TextAsync(SetupPart.Instructions, from, path).ConfigureAwait(false) is not { } text) return;
                if (!string.IsNullOrWhiteSpace(text) && !told.Contains(text)) told.Add(text);
            }
            setup.Add(SetupPart.Instructions, from, name, path, state);
        }

        async Task SkillsAsync(SetupFrom from, string folder, bool handed, BroughtState otherwise)
        {
            if (State(SetupPart.Skills, from, BroughtState.Here, otherwise) is not { } state) return;
            var inside = await setup.ListAsync(SetupPart.Skills, from, folder).ConfigureAwait(false);
            if (await setup.SkillsAsync(from, folder, inside, state).ConfigureAwait(false) && handed && state == BroughtState.Here) folders.Add(folder);
        }

        async Task ServersAsync(SetupFrom from, string path)
        {
            if (setup.Look(SetupPart.Mcp, from) is { } state)
                foreach (var (name, _) in await setup.ServersAsync(from, path).ConfigureAwait(false) ?? []) setup.Add(SetupPart.Mcp, from, name, path, state);
        }

        // Grok's own settings hold its servers and plugins, and only Grok reads them.
        async Task<ImmutableArray<Table>> SettingsAsync(SetupFrom from, string folder, BroughtState brought, BroughtState otherwise)
        {
            var path = folder + "/config.toml";
            if (await setup.TextAsync(SetupPart.Settings, from, path).ConfigureAwait(false) is not { } text) return [];
            var tables = Tables(text);
            void Tell(SetupPart part, string name)
            {
                if (State(part, from, brought, otherwise) is { } state) setup.Add(part, from, name, path, state);
            }
            Tell(SetupPart.Settings, "config.toml");
            foreach (var name in tables.Where(t => t.Name is ["mcp_servers", _] && !t.Says("enabled", "false")).Select(t => t.Name[1])) Tell(SetupPart.Mcp, name);
            foreach (Match name in tables.Where(t => t.Name is ["plugins"]).SelectMany(t => Enabled.Matches(t.Body)).SelectMany(m => Quoted.Matches(m.Groups[1].Value)))
                Tell(SetupPart.Plugins, name.Value.Trim('"', '\''));
            return tables;
        }
    }

    /// <summary>One table of a TOML file, read as far as naming what is in it. Nothing is handed over from one.</summary>
    readonly record struct Table(string[] Name, string Body)
    {
        internal bool Says(string key, string value) => Regex.IsMatch(Body, $@"^[ \t]*{key}[ \t]*=[ \t]*{value}\b", RegexOptions.Multiline);
    }

    static ImmutableArray<Table> Tables(string text)
    {
        var headers = Header.Matches(text);
        return [.. headers.Select((header, i) => new Table(
            [.. Key.Matches(header.Groups[1].Value).Select(k => k.Value is ['"', .., '"'] ? k.Value[1..^1].Replace(@"\\", @"\") : k.Value.Trim('\''))],
            text[(header.Index + header.Length)..(i + 1 < headers.Count ? headers[i + 1].Index : text.Length)]))];
    }

    [GeneratedRegex(@"^[ \t]*\[((?:""[^""\r\n]*""|'[^'\r\n]*'|[^\[\]""'\r\n])+)\][ \t]*(?:#.*)?\r?$", RegexOptions.Multiline)] private static partial Regex Header { get; }
    [GeneratedRegex(@"""[^""]*""|'[^']*'|[^.\s""']+")] private static partial Regex Key { get; }
    [GeneratedRegex(@"^[ \t]*enabled[ \t]*=[ \t]*\[([^\]]*)\]", RegexOptions.Multiline)] private static partial Regex Enabled { get; }
    [GeneratedRegex(@"""[^""]*""|'[^']*'")] private static partial Regex Quoted { get; }
}
