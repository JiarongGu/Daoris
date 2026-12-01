using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>A refusal or an end the other side of a line peer gave: its words, the protocol's code where it named one, and whether it came of the
/// process's exit.</summary>
public sealed class PeerError(string words, bool fromExit = false, long? code = null) : Exception(words)
{
    public bool FromExit { get; } = fromExit;
    public long? Code { get; set; } = code;
}

/// <summary>The one line peer (D387): JSON-RPC 2.0, one message per line, over a held process's input and output. Requests it sends are matched to
/// their replies by id; a message the other side sends with a method (a request or a notification) is told to <c>incoming</c> in the order read, on
/// the reading loop, so a handler that takes time runs its work on its own. Every reply still owed when the process ends fails with its exit. The ACP
/// door speaks it to an agent, and the plugins unit to a plugin (`deliver` to it, `answer` and `emit` from it).</summary>
public sealed class LinePeer
{
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>> pending = new();
    readonly object write = new();
    readonly HeldProcess process;
    long next;

    public LinePeer(HeldProcess process, Action<string, JsonObject> incoming)
    {
        this.process = process;
        Ended = Task.Run(async () =>
        {
            await foreach (var line in process.Lines)
            {
                if (Parse(line) is not { } message) continue;
                if (Text(message["method"]) is { } method) incoming(method, message);
                else if (message["id"] is JsonValue id && id.TryGetValue<long>(out var key) && pending.TryRemove(key, out var reply))
                {
                    if (message["error"] is JsonObject error)
                        reply.TrySetException(new PeerError(Text(error["message"]) ?? "the peer answered with an error", code: error["code"] is JsonValue c && c.TryGetValue<long>(out var n) ? n : null));
                    else reply.TrySetResult(message["result"]);
                }
            }
            var code = await process.Exited;
            foreach (var reply in pending.Values) reply.TrySetException(new PeerError($"the process exited with code {code}", fromExit: true));
            return code;
        });
    }

    /// <summary>The process's exit code, once every line it wrote has been read.</summary>
    public Task<int> Ended { get; }

    /// <summary>The reply's result; a reply with an error, or the process's end, throws <see cref="PeerError"/>.</summary>
    public async Task<JsonNode?> RequestAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref next);
        var reply = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = reply;
        try
        {
            Send(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters });
            if (Ended.IsCompleted) reply.TrySetException(new PeerError($"the process exited with code {await Ended}", fromExit: true));
            return await reply.Task.WaitAsync(ct);
        }
        finally { pending.TryRemove(id, out _); }
    }

    /// <summary>A message that wants no reply.</summary>
    public void Notify(string method, JsonObject parameters) => Send(new JsonObject { ["method"] = method, ["params"] = parameters });

    /// <summary>One line; an IOException where the process no longer reads.</summary>
    public void Send(JsonObject message)
    {
        message["jsonrpc"] = "2.0";
        lock (write) process.Input.WriteLine(message.ToJsonString());
    }

    public static JsonObject? Parse(string line)
    {
        try { return JsonNode.Parse(line) as JsonObject; }
        catch (JsonException) { return null; }
    }

    public static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
