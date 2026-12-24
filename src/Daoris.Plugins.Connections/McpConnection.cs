using System.Text.Json;
using Daoris.Driver;
using Daoris.Hal.Protocol;

namespace Daoris.Plugins.Connections;

/// <summary>A connector whose program speaks MCP: an <see cref="McpClient"/> over the program's streams, in the terms a plugin's caller has.</summary>
/// <param name="folder">The folder it works in, which the program may ask for.</param>
public sealed class McpConnection(ProgramStreams streams, string folder) : IConnection
{
    readonly McpClient client = new(streams.Input, streams.Output, "daoris", "1") { Folder = folder };

    public IReadOnlyList<Tool> Tools { get; private set; } = [];

    public async Task<IConnection> OpenAsync(CancellationToken ct)
    {
        await client.OpenAsync(ct).ConfigureAwait(false);
        Tools = [.. client.Tools.Select(t => new Tool(t.Name, t.Description, t.Input) { Title = t.Title, Destructive = t.Destructive })];
        return this;
    }

    public async Task<ToolResult> CallAsync(string tool, JsonElement arguments, CancellationToken ct)
    {
        var result = await client.CallAsync(tool, arguments, ct).ConfigureAwait(false);
        return new(result.Text, result.Failed) { Files = [.. result.Files.Select(f => new ResultFile(Extension(f.Type), f.Content))] };
    }

    // Only letters and digits, since it becomes part of a file's name.
    static string Extension(string? type) => type?.Split(';')[0].Split('/')[^1].Split('+')[0].ToLowerInvariant() switch
    {
        "jpeg" => "jpg", "mpeg" => "mp3", "plain" => "txt",
        { Length: > 0 and <= 8 } kind when kind.All(char.IsAsciiLetterOrDigit) => kind,
        _ => "bin",
    };

    public ValueTask DisposeAsync() => client.DisposeAsync();
}
