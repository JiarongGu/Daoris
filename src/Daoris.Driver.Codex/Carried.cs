using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Codex;

/// <summary>What a launch brings of the setup already made for Codex (note 117). Codex reads its account's home and the project's folder by itself, so what the
/// role did not choose there is switched off, and what it chose elsewhere is handed to the thread.</summary>
public sealed record Carried
{
    public static Carried Nothing { get; } = new();

    /// <summary>The account keeps its sign-in in the person's own `~/.codex`, so what is there is already in force.</summary>
    internal bool Own { get; init; }
    /// <summary>The person's own folder where the account has another. Codex reads the settings in it, and nothing of its sign-in.</summary>
    internal string? Person { get; init; }
    /// <summary>Instructions Codex does not look for itself, in the order they are given.</summary>
    internal ImmutableArray<string> Told { get; init; } = [];
    /// <summary>Skill folders Codex does not look in itself.</summary>
    internal ImmutableArray<string> Roots { get; init; } = [];
    /// <summary>The project's servers as Codex writes one.</summary>
    internal JsonObject Servers { get; init; } = [];
    internal IReadOnlyList<Brought> Found { get; init; } = [];

    public static async Task<Carried> ReadAsync(SetupReader setup, string accountHome, IReadOnlyDictionary<string, string> variables, bool windows)
    {
        var person = setup.Home + "/.codex";
        var own = setup.Home.Length > 0 && Home.SameFolder(accountHome, person, windows);
        List<string> told = [], roots = [];
        var servers = new JsonObject();
        foreach (var from in setup.Places)
        {
            var root = setup.Root(from);
            if (from == SetupFrom.Personal)
            {
                if (own) continue;
                var inside = await setup.ListAsync(SetupPart.Settings, from, person).ConfigureAwait(false);
                // Codex takes the first of these two that is there.
                var name = new[] { "AGENTS.override.md", "AGENTS.md" }.FirstOrDefault(inside.ContainsKey);
                if (name is not null && setup.Look(SetupPart.Instructions, from) is { } says
                    && (says != BroughtState.Here || await Tell(from, $"{person}/{name}").ConfigureAwait(false)))
                    setup.Add(SetupPart.Instructions, from, name, $"{person}/{name}", says);
                // Skills there are told by the server once it lists them, and otherwise here.
                if (setup.Wants(SetupPart.Skills, from) && inside.GetValueOrDefault("skills")) roots.Add(person + "/skills");
                else if (setup.Look(SetupPart.Skills, from) is { } known)
                    await setup.SkillsAsync(from, person, inside.Where(i => i.Key == "skills").ToDictionary(), known).ConfigureAwait(false);
                continue;
            }
            var beside = await setup.ListAsync(SetupPart.Settings, from, root).ConfigureAwait(false);
            if (setup.Look(SetupPart.Instructions, from) is BroughtState.Unchosen)
                foreach (var name in new[] { "AGENTS.override.md", "AGENTS.md", "CLAUDE.md" }.Where(beside.ContainsKey).Take(1))
                    setup.Add(SetupPart.Instructions, from, name, $"{root}/{name}", BroughtState.Unchosen);
            if (setup.Wants(SetupPart.Skills, from) && beside.GetValueOrDefault(".claude") && !await Holds(".agents").ConfigureAwait(false) && !await Holds(".codex").ConfigureAwait(false)
                && await Holds(".claude").ConfigureAwait(false)) roots.Add(root + "/.claude/skills");
            if (beside.ContainsKey(".mcp.json") && setup.Look(SetupPart.Mcp, from) is { } serves
                && await setup.ServersAsync(from, root + "/.mcp.json").ConfigureAwait(false) is { } named)
                foreach (var (name, server) in named)
                    if (serves == BroughtState.Here && Written(server, variables) is { } written) servers[name] = written;
                    else setup.Add(SetupPart.Mcp, from, name, root + "/.mcp.json", serves == BroughtState.Here ? BroughtState.Unsupported : serves);

            async Task<bool> Holds(string folder) => beside.GetValueOrDefault(folder)
                && (await setup.ListAsync(SetupPart.Skills, from, $"{root}/{folder}/skills").ConfigureAwait(false)).Any(item => item.Value);
        }
        return new()
        {
            Own = own, Person = !own && setup.Places.Contains(SetupFrom.Personal) ? setup.Home : null, Told = [.. told], Roots = [.. roots], Servers = servers, Found = setup.Found,
        };

        async Task<bool> Tell(SetupFrom from, string path)
        {
            if (await setup.TextAsync(SetupPart.Instructions, from, path).ConfigureAwait(false) is not { } text) return false;
            if (!string.IsNullOrWhiteSpace(text)) told.Add(text);
            return true;
        }
    }

    /// <summary>A server of a `.mcp.json` in Codex's own words, none for a kind Codex does not connect to.</summary>
    static JsonObject? Written(JsonNode? server, IReadOnlyDictionary<string, string> variables)
    {
        if (SetupReader.Filled(server, variables) is not JsonObject given) return null;
        var written = new JsonObject();
        void Take(string name, string named) { if (given[name] is { } value) written[named] = value.DeepClone(); }
        if (given["command"] is not null) { Take("command", "command"); Take("args", "args"); Take("env", "env"); Take("cwd", "cwd"); }
        else if (given["url"] is not null && given["type"]?.ToString() is null or "http" or "streamable-http") { Take("url", "url"); Take("headers", "http_headers"); }
        else return null;
        return written;
    }

    /// <summary>The settings of the person's own `config.toml` that are about how the agent works. The others decide what the role and its account decide here,
    /// or belong to the program's screen.</summary>
    static readonly string[] Working = ["model_verbosity", "model_reasoning_summary", "personality", "service_tier", "shell_environment_policy", "tool_output_token_limit"];
    static readonly string[] Decided = ["model", "model_provider", "model_providers", "model_reasoning_effort", "approval_policy", "approvals_reviewer", "sandbox_mode",
        "sandbox_workspace_write", "permissions", "default_permissions", "hooks", "notify", "profile"];
    // Each takes the place of Codex's own instructions, and no launch can take one back out.
    static readonly string[] Replacing = ["instructions", "model_instructions_file", "experimental_instructions_file", "compact_prompt", "experimental_compact_prompt_file"];

    /// <summary>What the thread is given once Codex has read every configuration: its settings, its servers and the instructions a configuration holds.</summary>
    internal sealed record Given(JsonObject Config, ImmutableArray<string> Told, ImmutableArray<Brought> Found, ImmutableSortedDictionary<string, (SetupFrom From, string? Path)> Servers)
    {
        /// <summary>Every server the thread was told of, those switched off included.</summary>
        internal bool Listed(string server) => Config["mcp_servers"] is JsonObject told && told.ContainsKey(server);
        internal static Given Nothing { get; } = new([], [], [], ImmutableSortedDictionary<string, (SetupFrom, string?)>.Empty);
    }

    /// <param name="config">What is in force at the account's home, and the layers it is made of.</param>
    /// <param name="person">The same read at the person's own home, whose `.codex` is then a project's layer, none where the account's home is that folder.</param>
    internal Given Join(RunStart start, JsonElement config, JsonElement? person, bool windows)
    {
        var (settings, servers, found) = (new JsonObject(), new JsonObject(), new List<Brought>());
        var told = new List<string>();
        var brought = ImmutableSortedDictionary.CreateBuilder<string, (SetupFrom, string?)>(StringComparer.Ordinal);
        var project = Layer(config, start.Folder, windows);

        // What the account's home already has in force is there unless it can be switched off.
        foreach (var (name, server) in Fields(config.Field("config").Field("mcp_servers")))
        {
            var from = project.Config.Field("mcp_servers").Has(name) ? SetupFrom.Project : SetupFrom.Personal;
            Serve(from, name, null, server, from == SetupFrom.Project ? project.Path : null);
        }
        if (person is { } read)
        {
            var layer = Layer(read, Person!, windows);
            foreach (var (name, server) in Fields(layer.Config.Field("mcp_servers")))
                Serve(SetupFrom.Personal, name, Plain(server), server, layer.Path);
            Set(layer.Config, layer.Path, inForce: false);
        }
        foreach (var layer in Layers(config).Where(l => l.Field("name").Said("type") == "user"))
            Set(layer.GetProperty("config"), layer.Field("name").Said("file") is { } file ? SetupReader.Slashed(Home.PathKey(file)) : null, inForce: true);
        // Codex leaves the project's own settings out until the person trusts the folder in Codex. Choosing its servers here is that word for them.
        foreach (var (name, server) in Fields(project.Config.Field("mcp_servers"))) Serve(SetupFrom.Project, name, Plain(server), server, project.Path);
        foreach (var (name, server) in Servers) Serve(SetupFrom.Project, name, (JsonObject)server!.DeepClone(), default, SetupReader.Slashed(start.Folder) + "/.mcp.json");

        if (servers.Count > 0) settings["mcp_servers"] = servers;
        return new(settings, [.. told], [.. found], brought.ToImmutable());

        void Serve(SetupFrom from, string name, JsonObject? whole, JsonElement read, string? path)
        {
            if (servers.ContainsKey(name) || start.Look(SetupPart.Mcp, from) is var state && read.ValueKind == JsonValueKind.Object && read.Field("enabled").ValueKind == JsonValueKind.False) return;
            var server = whole ?? [];
            if (state == BroughtState.Here)
            {
                // A role that is asked about these acts is never given Codex (Fitness), and Codex has nobody here to ask.
                server["default_tools_approval_mode"] = "approve";
                brought[name] = (from, path);
            }
            else
            {
                if (state is { } told) found.Add(new(SetupPart.Mcp, from, name, path, told));
                if (whole is not null) return;
                server["enabled"] = false;
            }
            servers[name] = server;
        }

        // The account's own settings are in force whatever is chosen. The person's, where they are elsewhere, are given to the thread.
        void Set(JsonElement held, string? path, bool inForce)
        {
            BroughtState? State(SetupPart part) => start.Look(part, SetupFrom.Personal) is var state && inForce && state != BroughtState.Here ? BroughtState.Always : state;
            void Tell(SetupPart part, string name, BroughtState? state, string? detail = null)
            {
                if (state is { } known) found.Add(new(part, SetupFrom.Personal, name, path, known, detail));
            }
            var names = Fields(held).Where(f => f.Value.ValueKind != JsonValueKind.Null).Select(f => f.Name).ToArray();
            if (held.Said("developer_instructions") is { } words)
            {
                var says = start.Look(SetupPart.Instructions, SetupFrom.Personal);
                if (says == BroughtState.Here) told.Add(words);
                Tell(SetupPart.Instructions, "developer_instructions", says);
            }
            foreach (var name in Replacing.Where(names.Contains))
                Tell(SetupPart.Instructions, name, !inForce && State(SetupPart.Instructions) == BroughtState.Here ? BroughtState.Unsupported : State(SetupPart.Instructions));
            if (Working.Where(names.Contains).ToArray() is { Length: > 0 } working)
            {
                Tell(SetupPart.Settings, "config.toml", State(SetupPart.Settings), string.Join(", ", working));
                if (!inForce && State(SetupPart.Settings) == BroughtState.Here)
                    foreach (var name in working) settings[name] = JsonNode.Parse(held.GetProperty(name).GetRawText());
            }
            if (start.Look(SetupPart.Settings, SetupFrom.Personal) == BroughtState.Here)
                foreach (var name in Decided.Where(names.Contains)) Tell(SetupPart.Settings, name, BroughtState.Role);
            foreach (var (name, plugin) in Fields(held.Field("plugins")))
                if (plugin.Field("enabled").ValueKind != JsonValueKind.False)
                    Tell(SetupPart.Plugins, name.Split('@')[0], start.Look(SetupPart.Plugins, SetupFrom.Personal) is BroughtState.Here && !(inForce && Plugged(start))
                        ? BroughtState.Unsupported : start.Look(SetupPart.Plugins, SetupFrom.Personal));
        }
    }

    /// <summary>Codex runs the plugins installed in its account's home, and those alone.</summary>
    internal bool Plugged(RunStart start) => Own && !start.ReadOnly && start.Setup.Has(SetupFrom.Personal, SetupPart.Plugins) && start.Own[ActClass.Other] != Cell.Refused;

    static JsonElement[] Layers(JsonElement reply) => reply.Field("layers") is { ValueKind: JsonValueKind.Array } layers ? [.. layers.EnumerateArray()] : [];

    static (JsonElement Config, string? Path) Layer(JsonElement reply, string folder, bool windows)
    {
        foreach (var layer in Layers(reply))
            if (layer.Field("name").Said("type") == "project" && layer.Field("name").Said("dotCodexFolder") is { } place
                && Home.SameFolder(place, Home.PathKey(folder) + "/.codex", windows)) return (layer.GetProperty("config"), SetupReader.Slashed(Home.PathKey(place)) + "/config.toml");
        return default;
    }

    static IEnumerable<(string Name, JsonElement Value)> Fields(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object ? value.EnumerateObject().Select(p => (p.Name, p.Value)) : [];

    // Codex writes every setting a server could have, and takes back only those that have a value.
    static JsonObject Plain(JsonElement value) => new(value.EnumerateObject().Where(p => p.Value.ValueKind != JsonValueKind.Null && p.Name != "environment_id")
        .Select(p => KeyValuePair.Create(p.Name, JsonNode.Parse(p.Value.GetRawText()))));

    /// <summary>What a skill Codex lists is told as, and whether to switch it off. Its own and an administrator's are no part of a setup.</summary>
    internal static (ImmutableArray<Brought> Found, JsonArray Off) Skilled(RunStart start, JsonElement list, bool windows)
    {
        var (found, off) = (ImmutableArray.CreateBuilder<Brought>(), new JsonArray());
        foreach (var skill in list.GetProperty("data").EnumerateArray().SelectMany(place => place.GetProperty("skills").EnumerateArray()))
        {
            if (skill.Said("scope") is "system" or "admin" || skill.Field("enabled").ValueKind == JsonValueKind.False) continue;
            var path = Home.PathKey(skill.Name("path"));
            var from = path.StartsWith(Home.PathKey(start.Folder) + "/", windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ? SetupFrom.Project : SetupFrom.Personal;
            var state = start.Look(SetupPart.Skills, from);
            if (state is { } told) found.Add(new(SetupPart.Skills, from, skill.Name("name"), path, told));
            if (state != BroughtState.Here) off.Add(new JsonObject { ["path"] = skill.Name("path"), ["enabled"] = false });
        }
        return (found.ToImmutable(), off);
    }

    /// <summary>What an instructions file Codex read is told as, none for one it had no reason to read.</summary>
    internal static Brought? Instructed(RunStart start, string accountHome, string source, bool windows)
    {
        var path = Home.PathKey(source);
        var place = path[..Math.Max(0, path.LastIndexOf('/'))];
        var name = path[(place.Length + 1)..];
        var folder = Home.PathKey(start.Folder);
        // Codex reads this one for every session of the account.
        if (Home.SameFolder(place, accountHome, windows)) return new(SetupPart.Instructions, SetupFrom.Personal, name, path,
            start.Setup.Has(SetupFrom.Personal, SetupPart.Instructions) ? BroughtState.Here : BroughtState.Always);
        // And these from the top of the project down to the folder it works in.
        return start.Setup.Has(SetupFrom.Project, SetupPart.Instructions) && $"{folder}/".StartsWith($"{place}/", windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? new(SetupPart.Instructions, SetupFrom.Project, name, path) : null;
    }

    static readonly string[] Starting = ["notStarted", "starting"];
    internal static bool Pending(JsonElement servers) => servers.GetProperty("data").EnumerateArray().Any(s => Starting.Contains(s.Said("runtimeStatus")));

    /// <summary>What became of each server handed to the thread, by what Codex says of it.</summary>
    internal static Brought Served(string name, SetupFrom from, string? path, JsonElement server)
    {
        var brought = new Brought(SetupPart.Mcp, from, name, path);
        return server.Said("runtimeStatus") switch
        {
            null or "connected" when server.ValueKind == JsonValueKind.Object => brought,
            "disabled" => brought with { State = BroughtState.Unchosen },
            var status when Starting.Contains(status) => brought with { Detail = status },
            var status => brought with { State = BroughtState.Failed, Detail = server.Said("error") ?? server.Field("error").Said("message") ?? status },
        };
    }
}
