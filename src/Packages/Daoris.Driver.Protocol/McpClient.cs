using System.Text.Json;

namespace Daoris.Driver;

/// <summary>A server answered that it will not do what it was asked. The talk goes on.</summary>
public sealed class McpRefused(long code, string message) : Exception(message)
{
    /// <summary>The error code of JSON-RPC, or the server's own.</summary>
    public long Code => code;
}

/// <summary>The caller's side of MCP over a server's own streams, which the caller opened and closes. Several calls may run at once.</summary>
/// <param name="to">What the server reads.</param>
/// <param name="from">What the server writes.</param>
/// <param name="name">What the server is told it speaks to.</param>
public sealed class McpClient(Stream to, Stream from, string name, string version) : LinePeer(to, from)
{
    /// <summary>The folder to work in, written with `/`, which the server may ask for. Without one it is told that folders are not offered.</summary>
    public string? Folder { get; init; }

    public IReadOnlyList<McpTool> Tools { get; private set; } = [];

    /// <summary>Greet the server and read its tools, none where it offers something else. A server that cannot be greeted is closed.</summary>
    public async Task OpenAsync(CancellationToken ct)
    {
        _ = Task.Run(ReadAsync, CancellationToken.None);
        try
        {
            object capabilities = Folder is null ? new { } : new { roots = new { } };
            await AskAsync(Mcp.Greeting, new { protocolVersion = Mcp.Version, capabilities, clientInfo = new { name, version } }, ct).ConfigureAwait(false);
            await SendAsync(JsonRpc.Notice(Mcp.Greeted), ct).ConfigureAwait(false);
            Tools = await ListAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    async Task<IReadOnlyList<McpTool>> ListAsync(CancellationToken ct)
    {
        List<McpTool> tools = [];
        try
        {
            string? page = null;
            do
            {
                var listed = await AskAsync(Mcp.List, page is null ? new { } : new { cursor = page }, ct).ConfigureAwait(false);
                if (listed.Field("tools") is { ValueKind: JsonValueKind.Array } some)
                    foreach (var tool in some.EnumerateArray())
                        if (tool.Said("name") is { } called)
                            tools.Add(new(called, tool.Said("description") ?? "", tool.Field("inputSchema") is { ValueKind: JsonValueKind.Object } input ? input
                                : JsonElement.Parse("""{"type":"object"}"""))
                            {
                                Title = tool.Said("title") ?? tool.Field("annotations").Said("title"),
                                Destructive = tool.Field("annotations").Field("destructiveHint").ValueKind == JsonValueKind.True,
                            });
                page = listed.Said("nextCursor");
            }
            while (page is not null);
        }
        catch (McpRefused e) when (e.Code == JsonRpc.UnknownMethod) { }   // It offers something other than tools.
        return tools;
    }

    /// <summary>A server that refuses the call has failed it. A cancelled call is told to the server, which goes on serving. One that stops speaking is an
    /// IOException.</summary>
    public async Task<McpResult> CallAsync(string tool, JsonElement arguments, CancellationToken ct)
    {
        try { return Mcp.Read(await AskAsync(Mcp.Call, new { name = tool, arguments }, ct).ConfigureAwait(false)); }
        catch (McpRefused e) { return new(e.Message, Failed: true); }
    }

    Task<JsonElement> AskAsync(string method, object parameters, CancellationToken ct) =>
        AskAsync(id => JsonRpc.Request(id, method, parameters), id => JsonRpc.Notice(Mcp.GivenUp, new { requestId = id }), ct);

    protected override void Read(JsonElement line)
    {
        if (line.Said("method") is { } method)
        {
            if (line.Has("id")) _ = AnswerAsync(line.Field("id"), method);
        }
        else if (line.ReadCount("id") is { } id)
        {
            if (line.Has("error")) Refuse(id, new McpRefused(line.Field("error").Field("code") is { ValueKind: JsonValueKind.Number } code
                && code.TryGetInt64(out var number) ? number : 0, line.Field("error").Said("message") ?? "It gave no reason."));
            else Answer(id, line.Field("result"));
        }
    }

    // What a server may ask back: whether anyone is there, and which folder it works in.
    async Task AnswerAsync(JsonElement id, string method)
    {
        var answer = method switch
        {
            Mcp.Ping => JsonRpc.Result(id, new { }),
            Mcp.Roots when Folder is { } folder =>
                JsonRpc.Result(id, new { roots = new[] { new { uri = Address(folder), name = folder[(folder.TrimEnd('/').LastIndexOf('/') + 1)..] } } }),
            _ => JsonRpc.Error(id, JsonRpc.UnknownMethod, $"{name} does not offer {method}."),
        };
        try { await SendAsync(answer, Closing).ConfigureAwait(false); }
        catch (Exception e) when (e is IOException or OperationCanceledException) { }   // Its reader tells of a lost server.
    }

    static string Address(string folder)
    {
        var path = string.Join('/', folder.Split('/').Select(Uri.EscapeDataString)).Replace("%3A", ":", StringComparison.Ordinal);
        return path.StartsWith("//", StringComparison.Ordinal) ? $"file:{path}" : path.StartsWith('/') ? $"file://{path}" : $"file:///{path}";
    }
}
