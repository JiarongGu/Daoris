using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Claude;

/// <summary>What a launch hands Claude Code of the setup already made for it (note 117). Its own setting sources stay closed, since opening one brings all
/// of it with its hooks, approvals and model. Each part goes by its own way instead, and files go by path, so no secret in one is on a command line.</summary>
public sealed record Carried
{
    /// <summary>Has Claude Code read the instructions of the folders given beside its own.</summary>
    internal const string Instructed = "CLAUDE_CODE_ADDITIONAL_DIRECTORIES_CLAUDE_MD";
    public static Carried Nothing { get; } = new();

    /// <summary>Folders whose CLAUDE.md and rules it reads.</summary>
    public ImmutableArray<string> Folders { get; init; } = [];
    /// <summary>Folders whose skills, commands and agents it takes as a plugin's, and the plugins themselves.</summary>
    public ImmutableArray<string> Bundles { get; init; } = [];
    /// <summary>Instructions in a file whose name it does not look for.</summary>
    public string? Told { get; init; }
    public ImmutableArray<string> ServerFiles { get; init; } = [];
    public ImmutableArray<string> Servers { get; init; } = [];
    /// <summary>A plugin's servers start only where servers are not limited to the files named.</summary>
    public bool PluginServers { get; init; }
    public JsonObject Settings { get; init; } = [];
    public IReadOnlyList<Brought> Found { get; init; } = [];

    // The role and its account decide these. A hook could also answer for the person or start a turn nobody asked for (note 42).
    static readonly string[] Decided = ["model", "effortLevel", "availableModels", "agent", "hooks", "apiKeyHelper", "awsAuthRefresh", "awsCredentialExport",
        "gcpAuthRefresh", "forceLoginMethod", "forceLoginOrgUUID"];
    static readonly string[] Approvals = ["allow", "defaultMode", "disableBypassPermissionsMode"];
    // Read elsewhere here, or of no use to a session without a screen.
    static readonly string[] Silent = ["$schema", "enabledPlugins", "extraKnownMarketplaces", "enableAllProjectMcpServers", "enabledMcpjsonServers",
        "disabledMcpjsonServers", "statusLine", "disableAllHooks", "crossSessionInbound", "skipDangerousModePermissionPrompt"];

    public static async Task<Carried> ReadAsync(SetupReader setup)
    {
        List<string> folders = [], bundles = [], files = [], servers = [], denied = [];
        var settings = new JsonObject();
        var plugins = new SortedDictionary<string, SetupFrom>(StringComparer.Ordinal);
        string? told = null;
        foreach (var from in setup.Places)
        {
            var root = setup.Root(from);
            var own = root + "/.claude";
            var inside = await setup.ListAsync(SetupPart.Settings, from, own).ConfigureAwait(false);
            var beside = from == SetupFrom.Project ? await setup.ListAsync(SetupPart.Instructions, from, root).ConfigureAwait(false) : new();

            if (setup.Look(SetupPart.Instructions, from) is { } says)
            {
                var before = setup.Found.Count;
                if (beside.ContainsKey("CLAUDE.md")) setup.Add(SetupPart.Instructions, from, "CLAUDE.md", root + "/CLAUDE.md", says);
                if (inside.ContainsKey("CLAUDE.md")) setup.Add(SetupPart.Instructions, from, from == SetupFrom.Project ? ".claude/CLAUDE.md" : "CLAUDE.md", own + "/CLAUDE.md", says);
                if (inside.GetValueOrDefault("rules"))
                    foreach (var (name, _) in await setup.ListAsync(SetupPart.Instructions, from, own + "/rules").ConfigureAwait(false))
                        setup.Add(SetupPart.Instructions, from, "rules/" + name, $"{own}/rules/{name}", says);
                if (setup.Found.Count > before)
                {
                    if (says == BroughtState.Here) folders.Add(root);
                }
                else if (beside.ContainsKey("AGENTS.md"))
                {
                    if (says == BroughtState.Here) told = root + "/AGENTS.md";
                    setup.Add(SetupPart.Instructions, from, "AGENTS.md", root + "/AGENTS.md", says);
                }
                // It reads this one only with the setting source that also brings the person's local settings.
                if (beside.ContainsKey("CLAUDE.local.md")) setup.Add(SetupPart.Instructions, from, "CLAUDE.local.md", root + "/CLAUDE.local.md",
                    says == BroughtState.Here ? BroughtState.Unsupported : says);
            }

            if (setup.Look(SetupPart.Skills, from) is { } knows)
            {
                // A reader has no tool to use a skill with.
                var state = knows == BroughtState.Here && setup.Start.ReadOnly ? BroughtState.Unsupported : knows;
                var bundle = own;
                var any = await setup.SkillsAsync(from, own, inside, state).ConfigureAwait(false);
                if (!any && beside.GetValueOrDefault(".agents"))
                {
                    bundle = root + "/.agents";
                    any = await setup.SkillsAsync(from, bundle, await setup.ListAsync(SetupPart.Skills, from, bundle).ConfigureAwait(false), state).ConfigureAwait(false);
                }
                if (any && state == BroughtState.Here) bundles.Add(bundle);
            }

            List<(string Path, JsonObject Read)> read = [];
            if (!setup.Start.ReadOnly)
                foreach (var name in from == SetupFrom.Project ? new[] { "settings.json", "settings.local.json" } : ["settings.json"])
                    if (inside.ContainsKey(name) && await setup.ObjectAsync(SetupPart.Settings, from, $"{own}/{name}").ConfigureAwait(false) is { } file)
                        read.Add(($"{own}/{name}", file));
            // What the person turned away in a project stays away, whoever reads the rest of the file.
            denied.AddRange(read.SelectMany(f => f.Read["disabledMcpjsonServers"] is JsonArray off ? off.OfType<JsonValue>().Select(v => v.ToString()) : []));

            var path = from == SetupFrom.Project ? root + "/.mcp.json" : root + "/.claude.json";
            if (setup.Look(SetupPart.Mcp, from) is { } serves && (from == SetupFrom.Personal || beside.ContainsKey(".mcp.json"))
                && await setup.ServersAsync(from, path).ConfigureAwait(false) is { Count: > 0 } named)
            {
                foreach (var (name, _) in named)
                {
                    var state = name == "daoris" ? BroughtState.Unsupported : serves == BroughtState.Here && denied.Contains(name) ? BroughtState.Unchosen : serves;
                    setup.Add(SetupPart.Mcp, from, name, path, state);
                    if (state == BroughtState.Here) servers.Add(name);
                }
                if (serves == BroughtState.Here) files.Add(path);
            }

            foreach (var (file, given) in read)
            {
                if (given["enabledPlugins"] is JsonObject chosen)
                    foreach (var (name, on) in chosen)
                        if (on is JsonValue v && v.TryGetValue<bool>(out var yes) && !yes || on is null) plugins.Remove(name);
                        else plugins[name] = from;
                if (setup.Look(SetupPart.Settings, from) is not { } sets) continue;
                setup.Add(SetupPart.Settings, from, file[(file.LastIndexOf('/') + 1)..], file, sets);
                if (sets == BroughtState.Here) Merge(settings, Kept(setup, from, file, given));
            }
        }
        await Plugged(setup, plugins, bundles).ConfigureAwait(false);
        if (denied.Count > 0) settings["deniedMcpServers"] = new JsonArray([.. denied.Distinct().Select(name => new JsonObject { ["serverName"] = name })]);
        // A home given for its instructions is no project of the session.
        if (folders.Contains(setup.Home) && setup.Home != setup.Project) Merge(settings, new() { ["claudeMdExcludes"] = new JsonArray(setup.Home + "/CLAUDE.md") });
        return new()
        {
            Folders = [.. folders], Bundles = [.. bundles], Told = told, ServerFiles = [.. files], Servers = [.. servers], Settings = settings,
            PluginServers = plugins.Values.Any(from => setup.Wants(SetupPart.Plugins, from)) && setup.Start.Own[ActClass.Other] != Cell.Refused, Found = setup.Found,
        };
    }

    static async Task Plugged(SetupReader setup, SortedDictionary<string, SetupFrom> plugins, List<string> bundles)
    {
        if (plugins.Count == 0) return;
        var list = setup.Home + "/.claude/plugins/installed_plugins.json";
        var installed = (await setup.ObjectAsync(SetupPart.Plugins, SetupFrom.Personal, list).ConfigureAwait(false))?["plugins"] as JsonObject;
        foreach (var (name, from) in plugins)
        {
            if (setup.Look(SetupPart.Plugins, from) is not { } state) continue;
            var copies = installed?[name] is JsonArray all ? all.OfType<JsonObject>() : installed?[name] is JsonObject one ? [one] : [];
            // One installed for another project alone is not this one's.
            var place = copies.Where(c => c["installPath"] is not null && (c["projectPath"] is not { } only || SetupReader.Slashed(only.ToString()) == setup.Project))
                .Select(c => SetupReader.Slashed(c["installPath"]!.ToString())).FirstOrDefault();
            if (place is not null && state == BroughtState.Here) bundles.Add(place);
            setup.Add(SetupPart.Plugins, from, name.Split('@')[0], place ?? list, place is null && state == BroughtState.Here ? BroughtState.Unreadable : state,
                place is null ? "It is not installed." : null);
        }
    }

    static JsonObject Kept(SetupReader setup, SetupFrom from, string path, JsonObject file)
    {
        var kept = (JsonObject)file.DeepClone();
        void Leave(JsonObject holder, string key, string named)
        {
            if (holder.Remove(key)) setup.Add(SetupPart.Settings, from, named, path, BroughtState.Role);
        }
        foreach (var key in Silent) kept.Remove(key);
        foreach (var key in Decided) Leave(kept, key, key);
        if (kept["permissions"] is JsonObject permissions)
            foreach (var key in Approvals) Leave(permissions, key, "permissions." + key);
        if (kept["env"] is JsonObject env)
        {
            foreach (var name in env.Select(v => v.Key).ToArray())
                if (Launch.Decides(name) || setup.Start.Env.Keys.Contains(name, StringComparer.OrdinalIgnoreCase)) Leave(env, name, "env." + name);
            if (env.Count == 0) kept.Remove("env");
        }
        return kept;
    }

    /// <summary>As Claude Code joins its own sources: objects by key, lists one after the other, and otherwise the later one.</summary>
    internal static void Merge(JsonObject into, JsonObject later)
    {
        foreach (var (key, value) in later)
            if (into[key] is JsonObject held && value is JsonObject more) Merge(held, more);
            else if (into[key] is JsonArray list && value is JsonArray items)
                foreach (var item in items.Where(item => !list.Any(had => JsonNode.DeepEquals(had, item))).ToArray()) list.Add(item?.DeepClone());
            else into[key] = value?.DeepClone();
    }

    /// <summary>Whether Claude Code has servers to start that were not Daoris's own.</summary>
    internal bool Starts => PluginServers || !Servers.IsEmpty;

    /// <summary>What was found, with what Claude Code says of its servers once they had time to start. One it does not list had nothing to start.</summary>
    internal IReadOnlyList<Brought> Served(JsonElement status)
    {
        var said = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var server in status.GetProperty("mcpServers").EnumerateArray()) said[server.Name("name")] = server;
        static Brought Told(Brought brought, JsonElement server) => server.Said("status") switch
        {
            "connected" => brought,
            "disabled" => brought with { State = BroughtState.Unchosen },
            "pending" => brought with { Detail = "pending" },
            var status => brought with { State = BroughtState.Failed, Detail = server.Said("error") ?? status },
        };
        var plugged = from server in said where server.Key.StartsWith("plugin:", StringComparison.Ordinal)
                      let name = server.Key["plugin:".Length..]
                      let plugin = Found.FirstOrDefault(b => b.Part == SetupPart.Plugins && b.State == BroughtState.Here && name.StartsWith(b.Name + ":", StringComparison.Ordinal))
                      where plugin is not null select Told(new(SetupPart.Mcp, plugin.From, name, plugin.Path), server.Value);
        return [.. Found.Select(b => b.Part == SetupPart.Mcp && b.State == BroughtState.Here ? Told(b, said.GetValueOrDefault(b.Name)) : b), .. plugged];
    }

    internal static bool Pending(JsonElement status) => status.GetProperty("mcpServers").EnumerateArray().Any(s => s.Said("status") == "pending");
}
