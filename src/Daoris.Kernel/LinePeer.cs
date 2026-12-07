using System.Collections.Concurrent;
using System.Diagnostics;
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
/// the reading loop, so a handler that takes time runs its work on its own. A message that cannot be acted on (a handler that throws among them) is
/// logged and passed over, and the loop reads on. Every reply still owed when the loop ends (the process's exit, or output it could not read) fails.
/// The ACP door speaks it to an agent, and the plugins unit to a plugin (`deliver` to it, `answer` and `emit` from it). `read` sees each message first, as it is
/// read and before a reply or <c>incoming</c> is given it (the agents' doors seal it there).</summary>
public sealed class LinePeer
{
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>> pending = new();
    readonly object write = new();
    readonly HeldProcess process;
    long next;

    public LinePeer(HeldProcess process, Action<string, JsonObject> incoming, Action<string>? log = null, Action<JsonObject>? read = null)
    {
        this.process = process;
        log ??= words => Trace.TraceError(words);
        Ended = Task.Run(async () =>
        {
            var why = "the process's output could not be read";
            try
            {
                await foreach (var line in process.Lines)
                {
                    try { Take(line, incoming, read); }
                    catch (Exception e) { log($"line peer: a message it could not act on was passed over ({e.GetType().Name}: {e.Message})"); }
                }
                var code = await process.Exited;
                why = $"the process exited with code {code}";
                return code;
            }
            finally
            {
                foreach (var reply in pending.Values) reply.TrySetException(new PeerError(why, fromExit: true));
            }
        });
    }

    void Take(string line, Action<string, JsonObject> incoming, Action<JsonObject>? read)
    {
        if (Parse(line) is not { } message) return;
        read?.Invoke(message);
        if (Text(message["method"]) is { } method) incoming(method, message);
        else if (message["id"] is JsonValue id && id.TryGetValue<long>(out var key) && pending.TryRemove(key, out var reply))
        {
            if (message["error"] is JsonObject error)
                reply.TrySetException(new PeerError(Text(error["message"]) ?? "the peer answered with an error", code: error["code"] is JsonValue c && c.TryGetValue<long>(out var n) ? n : null));
            else reply.TrySetResult(message["result"]);
        }
    }

    /// <summary>The process's exit code, once every line it wrote has been read; faulted where its output could not be read (a line past its bound).</summary>
    public Task<int> Ended { get; }

    /// <summary>The reply's result; a reply with an error, or the end of the process or of its output, throws <see cref="PeerError"/>.</summary>
    public async Task<JsonNode?> RequestAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref next);
        var reply = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = reply;
        try
        {
            Send(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters });
            if (Ended.IsCompleted)
                reply.TrySetException(new PeerError(Ended.IsCompletedSuccessfully ? $"the process exited with code {Ended.Result}" : "the process's output could not be read", fromExit: true));
            return await reply.Task.WaitAsync(ct);
        }
        finally { pending.TryRemove(id, out _); }
    }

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
