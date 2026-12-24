using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Runtime;

namespace Daoris.Driver.Acp;

/// <summary>What a session is opened with of the setup its person and project already have (note 117). The protocol hands over tool servers. What else a
/// program takes, its own driver says.</summary>
public sealed record AcpSetup(IReadOnlyList<Brought> Found)
{
    public static AcpSetup Nothing { get; } = new([]);

    /// <summary>The servers to hand over, each as the protocol writes one. Each is in <see cref="Found"/> too.</summary>
    public ImmutableArray<JsonObject> Servers { get; init; } = [];
    /// <summary>What the program takes beside them, under `_meta`.</summary>
    public JsonObject? Meta { get; init; }

    /// <summary>The setup of a described program. It reads its own, whatever a role chooses, and is handed the servers of the project.</summary>
    public static async Task<AcpSetup> ReadAsync(SetupReader setup, string program, IReadOnlyDictionary<string, string> variables)
    {
        setup.Add(SetupPart.Settings, SetupFrom.Personal, program, null, BroughtState.Always);
        var servers = setup.Places.Contains(SetupFrom.Project)
            ? await ServersAsync(setup, SetupFrom.Project, setup.Project + "/.mcp.json", variables).ConfigureAwait(false) : [];
        return new(setup.Found) { Servers = servers };
    }

    /// <summary>The servers a file names, told as they are chosen, and those to hand over.</summary>
    /// <param name="unchosen">What one that was not chosen is told as.</param>
    public static async Task<ImmutableArray<JsonObject>> ServersAsync(SetupReader setup, SetupFrom from, string path, IReadOnlyDictionary<string, string> variables,
        BroughtState unchosen = BroughtState.Unchosen)
    {
        if (setup.Look(SetupPart.Mcp, from) is not { } look || await setup.ServersAsync(from, path).ConfigureAwait(false) is not { } named) return [];
        var servers = ImmutableArray.CreateBuilder<JsonObject>();
        foreach (var (name, server) in named)
        {
            // The program knows Daoris's tools by that server's name.
            var written = look == BroughtState.Here && name != DoorServer.Name ? Written(name, SetupReader.Filled(server, variables)) : null;
            if (written is not null) servers.Add(written);
            setup.Add(SetupPart.Mcp, from, name, path, look == BroughtState.Unchosen ? unchosen : look == BroughtState.Here && written is null ? BroughtState.Unsupported : look);
        }
        return servers.ToImmutable();
    }

    static JsonObject? Written(string name, JsonNode? server)
    {
        if (server is not JsonObject given) return null;
        JsonArray Named(string field) => given[field] is JsonObject values
            ? new([.. values.Select(v => new JsonObject { ["name"] = v.Key, ["value"] = v.Value?.ToString() ?? "" })]) : [];
        if (given["command"] is { } command)
            return new() { ["name"] = name, ["command"] = command.DeepClone(), ["args"] = given["args"]?.DeepClone() ?? new JsonArray(), ["env"] = Named("env") };
        var type = given["type"]?.ToString() switch { null or "http" or "streamable-http" => "http", "sse" => "sse", _ => null };
        return type is null || given["url"] is not { } url ? null
            : new() { ["type"] = type, ["name"] = name, ["url"] = url.DeepClone(), ["headers"] = Named("headers") };
    }
}
