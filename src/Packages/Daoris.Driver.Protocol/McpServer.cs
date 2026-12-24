using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;

namespace Daoris.Driver;

/// <summary>One message of a client, read without judging it: a server answers one it cannot use too, under whatever number it has.</summary>
/// <param name="Id">The number to answer under, none for a notice.</param>
/// <param name="Method">What is asked, empty where the message asks nothing.</param>
public sealed record McpRequest(JsonElement? Id, string Method, JsonElement Parameters)
{
    public static McpRequest Read(JsonElement message) =>
        new(message.Field("id") is { ValueKind: JsonValueKind.String or JsonValueKind.Number } id ? id : null, message.Said("method") ?? "", message.Field("params"));

    /// <summary>A server of tools has an answer to it. Those of another kind, such as prompts, are offered by none.</summary>
    public bool Known => Notice || Method is Mcp.Greeting or Mcp.Ping or Mcp.List or Mcp.Call;
    public bool Notice => Method is Mcp.Greeted or Mcp.GivenUp;
    /// <summary>It calls a tool, so its answer takes as long as the tool does.</summary>
    public bool Calls => Method == Mcp.Call;
}

/// <summary>Tools offered to whatever speaks MCP. It holds no process, model or permission: who may call is for the host to say in the call itself. A host
/// that has the client's streams serves them (<see cref="ServeAsync"/>). One whose agent brings each message in an envelope of its own answers them one by
/// one (<see cref="Answer"/> and <see cref="Result"/>).</summary>
/// <param name="name">What the client may show for the server.</param>
/// <param name="tools">The tools offered, by names the client's maker accepts (<see cref="WireNames"/>).</param>
public sealed class McpServer(string name, string version, ImmutableArray<McpTool> tools)
{
    /// <summary>The answer to a request, none for a notice and for a call of a tool.</summary>
    public object? Answer(McpRequest request) => request.Method switch
    {
        Mcp.Greeting => JsonRpc.Result(request.Id, new
        {
            // A client that is told another version than one it asked for may leave.
            protocolVersion = request.Parameters.Said("protocolVersion") is { } asked && Mcp.Versions.Contains(asked) ? asked : Mcp.Version,
            capabilities = new { tools = new { } }, serverInfo = new { name, version },
        }),
        Mcp.Ping => JsonRpc.Result(request.Id, new { }),
        Mcp.List => JsonRpc.Result(request.Id, new { tools = tools.Select(Listed) }),
        _ when request.Notice || request.Calls => null,
        _ => JsonRpc.Error(request.Id, JsonRpc.UnknownMethod, $"{name} does not offer {request.Method}."),
    };

    /// <summary>The answer to a call. A failure is told in the result, where the model reads it.</summary>
    public static object Result(JsonElement? id, McpResult result) => JsonRpc.Result(id, Mcp.Written(result));

    static Dictionary<string, object> Listed(McpTool tool)
    {
        var listed = new Dictionary<string, object> { ["name"] = tool.Name, ["description"] = tool.Description, ["inputSchema"] = tool.Input };
        if (tool.Title is { } title) listed["title"] = title;
        if (tool.Destructive) listed["annotations"] = new { destructiveHint = true };
        return listed;
    }

    /// <summary>Answer one client until it closes its output. A tool that takes its time holds nothing else back. The end of the talk, and a client that
    /// gives a call up, cancel the call. A failure to read or write is an IOException.</summary>
    /// <param name="to">What the client reads.</param>
    /// <param name="from">What the client writes.</param>
    /// <param name="call">Does what a tool does, by its name and arguments. Calls begin in the order they came, so the next message waits for the part before
    /// the first await. What it throws is told to the client as the tool's failure.</param>
    /// <param name="listed">Runs once the client has been sent the tools.</param>
    public async Task ServeAsync(Stream to, Stream from, Func<string, JsonElement, CancellationToken, Task<McpResult>> call, CancellationToken ct, Action? listed = null)
    {
        await using var client = new Client(this, to, from, call, listed);
        using var stop = ct.Register(() => _ = client.DisposeAsync());
        var broke = await client.ServeAsync().ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (broke is not null) throw new IOException(broke.Message, broke);
    }

    sealed class Client(McpServer server, Stream to, Stream from, Func<string, JsonElement, CancellationToken, Task<McpResult>> call, Action? listed) : LinePeer(to, from)
    {
        readonly ConcurrentDictionary<string, CancellationTokenSource> open = [];

        public Task<Exception?> ServeAsync() => ReadAsync();

        protected override void Read(JsonElement line)
        {
            // Version 2025-03-26 lets a client put several messages in one line.
            if (line.ValueKind == JsonValueKind.Array)
                foreach (var message in line.EnumerateArray()) Take(McpRequest.Read(message));
            else Take(McpRequest.Read(line));
        }

        void Take(McpRequest request)
        {
            if (request.Method == Mcp.GivenUp) GiveUp(request.Parameters.Field("requestId"));
            else if (request is { Id: { } id, Method.Length: > 0, Notice: false }) _ = AnswerAsync(request, id);
        }

        void GiveUp(JsonElement id)
        {
            if (id.ValueKind == JsonValueKind.Undefined || !open.TryGetValue(id.GetRawText(), out var given)) return;
            try { given.Cancel(); }
            catch (ObjectDisposedException) { }   // It has just been answered.
        }

        async Task AnswerAsync(McpRequest request, JsonElement id)
        {
            try
            {
                if (request.Calls) await CallAsync(request, id).ConfigureAwait(false);
                else await SendAsync(server.Answer(request)!, Closing).ConfigureAwait(false);
                if (request.Method == Mcp.List) listed?.Invoke();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Break(e); }
        }

        async Task CallAsync(McpRequest request, JsonElement id)
        {
            var key = id.GetRawText();
            using var given = CancellationTokenSource.CreateLinkedTokenSource(Closing);
            if (request.Parameters.Said("name") is not { } tool || !open.TryAdd(key, given))
            {
                await SendAsync(JsonRpc.Error(id, JsonRpc.InvalidParameters, "A call names its tool and has a number of its own."), Closing).ConfigureAwait(false);
                return;
            }
            McpResult result;
            try
            {
                result = server.Offers(tool) ? await call(tool, Arguments(request), given.Token).ConfigureAwait(false) : new($"There is no tool {tool}.", Failed: true);
            }
            catch (Exception e) when (!given.IsCancellationRequested) { result = new(e.Message, Failed: true); }
            finally { open.TryRemove(key, out _); }
            // Nobody reads the answer to a call given up.
            given.Token.ThrowIfCancellationRequested();
            await SendAsync(Result(id, result), Closing).ConfigureAwait(false);
        }

        static JsonElement Arguments(McpRequest request) =>
            request.Parameters.Field("arguments") is { ValueKind: not JsonValueKind.Undefined } given ? given : JsonElement.Parse("{}");
    }

    bool Offers(string tool) => tools.Any(t => t.Name == tool);
}
