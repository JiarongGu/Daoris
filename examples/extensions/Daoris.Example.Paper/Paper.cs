using System.Text;
using System.Text.Json;
using Daoris.Driver;
using Daoris.Extension;
using Daoris.Hal.Protocol;
using Daoris.Plugins;
using Daoris.Plugins.Connections;

namespace Daoris.Example.Paper;

/// <summary>A plugin format of its own (README.md): a folder with one paper.json, which holds its skills as text and names the programs behind its tools. A
/// shelf.json lists several such folders. Daoris installs what this reads, judges each call and runs the programs. This only translates.</summary>
public sealed class PaperFormat : IExtension<IReadOnlyList<IPluginDriver>>, IPluginDriver
{
    sealed record Paper(string Id, string Title, Dictionary<string, string>? Skills = null, Dictionary<string, string[]>? Connectors = null);

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    public string Format => "paper";

    public IReadOnlyList<IPluginDriver> Extend(IReadOnlyList<IPluginDriver> current, Start start) => [.. current, this];

    static async Task<Paper?> OpenAsync(ILease files, string path, CancellationToken ct) =>
        await files.ReadAsync(path.Length == 0 ? "paper.json" : $"{path}/paper.json", ct).ConfigureAwait(false) is { } bytes
            ? JsonSerializer.Deserialize<Paper>(bytes, Json) : null;

    // The files are the person's and can change or go after the plugin was installed.
    static async Task<Paper> InstalledAsync(InUse plugin, CancellationToken ct) =>
        await OpenAsync(plugin.Files, plugin.Path, ct).ConfigureAwait(false) ?? throw new JsonException($"There is no paper.json in {plugin.Folder} any more.");

    public async Task<IReadOnlyList<Package>> ReadAsync(ILease files, CancellationToken ct)
    {
        var paths = await files.ReadAsync("shelf.json", ct).ConfigureAwait(false) is { } shelf ? JsonSerializer.Deserialize<string[]>(shelf, Json)! : [""];
        var found = new List<Package>();
        foreach (var path in paths)
            if (await OpenAsync(files, path, ct).ConfigureAwait(false) is { } paper)
                found.Add(new(paper.Id, paper.Title, path)
                {
                    Skills = [.. (paper.Skills ?? []).Select(s => new Skill(s.Key, $"How to {s.Key}"))],
                    Connectors = [.. (paper.Connectors ?? []).Select(c => new Connector(c.Key, string.Join(' ', c.Value)))],
                });
        return found;
    }

    public async Task<string> RenderAsync(InUse plugin, string skill, string arguments, CancellationToken ct) =>
        (await InstalledAsync(plugin, ct).ConfigureAwait(false)).Skills?.GetValueOrDefault(skill) is { } text
            ? text.Replace("{folder}", plugin.Folder, StringComparison.Ordinal).Replace("{arguments}", arguments, StringComparison.Ordinal)
            : throw new JsonException($"The paper has no skill {skill} any more. Read it again in Settings.");

    /// <summary>The program works in the folder of the session that uses it, so its own files are named by {folder}.</summary>
    public async Task<ConnectorStart> StartAsync(InUse plugin, string connector, CancellationToken ct) =>
        (await InstalledAsync(plugin, ct).ConfigureAwait(false)).Connectors?.GetValueOrDefault(connector) is { Length: > 0 } command
            ? new([.. command.Select(part => part.Replace("{folder}", plugin.Folder, StringComparison.Ordinal))], plugin.Work ?? plugin.Folder,
                new Dictionary<string, string> { ["PAPER"] = plugin.Folder, ["KEEP"] = plugin.Data })
            : throw new JsonException($"The paper has no program {connector} any more. Read it again in Settings.");

    // Tools that speak MCP need no class below: new McpConnection(streams, folder).OpenAsync(ct)
    public Task<IConnection> ConnectAsync(ProgramStreams streams, string folder, CancellationToken ct) => new PaperConnection(streams).OpenAsync(ct);
}

/// <summary>The programs' own protocol. LineConnection numbers the calls, keeps their lines apart and tells each one of a program that stopped.</summary>
sealed class PaperConnection(ProgramStreams streams) : LineConnection(streams)
{
    Task<JsonElement> AskAsync(Func<long, object> line, CancellationToken ct) => AskAsync(line, id => new { id, cancelled = true }, ct);

    protected override async Task<IReadOnlyList<Tool>> GreetAsync(CancellationToken ct) =>
        [.. (await AskAsync(id => new { id, list = true }, ct).ConfigureAwait(false)).GetProperty("tools").EnumerateArray()
            .Select(t => new Tool(t.Name("name"), t.Text("description"), t.GetProperty("input")) { Destructive = t.Flag("destructive") })];

    public override async Task<ToolResult> CallAsync(string tool, JsonElement arguments, CancellationToken ct)
    {
        var said = await AskAsync(id => new { id, tool, arguments }, ct).ConfigureAwait(false);
        return new(said.Text("text"), said.Flag("failed")) { Files = said.Optional("file") is { } file ? [new("txt", Encoding.UTF8.GetBytes(file))] : [] };
    }

    protected override void Read(JsonElement line)
    {
        if (line.ReadCount("id") is { } id) Answer(id, line);
    }
}
