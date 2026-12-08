using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipelines;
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

/// <summary>The one line peer (D387): JSON-RPC 2.0, one message per line, over the lines the other side writes and a pipe it reads (a process's output reader
/// and input, or an in-memory pair). Requests it sends are matched to their replies by id; a message the other side sends with a method (a request or a
/// notification) is told to <c>incoming</c> in the order read, on the reading loop, so a handler that takes time runs its work on its own. A message that
/// cannot be acted on (a handler that throws among them) is logged and passed over, and the loop reads on. Every reply still owed when the output ends fails at
/// the program's exit, named by its code, or at the exit's grace where the program runs on (<see cref="ExitGrace"/>); output it could not read fails them at
/// once; and so does every request after. Writes wait without holding a thread. The peer knows no process: it is given the lines, the pipe and the end it
/// waits for once the output ended (a process's exit code). The ACP transport speaks it to an agent, and the plugins unit to a plugin (`deliver` to it,
/// `answer` and `emit` from it).</summary>
public sealed class JsonLinesPeer
{
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>> pending = new();
    readonly SemaphoreSlim writing = new(1, 1);
    readonly PipeWriter output;
    volatile string? closed;   // why no reply can come any more, once the output ended or could not be read
    long next;

    /// <summary>How long after its output ends the peer waits for the program's exit before it fails what is owed: a program's output ends as it exits, a
    /// moment before its exit is known, and the words name the code; one that closes its output and runs on is failed at it.</summary>
    internal static readonly TimeSpan ExitGrace = TimeSpan.FromSeconds(5);

    /// <param name="clock">The clock the exit's grace runs on (the units').</param>
    public JsonLinesPeer(IAsyncEnumerable<string> lines, PipeWriter output, Task<int> end, TimeProvider clock, Action<string, JsonObject> incoming, Action<string>? log = null)
    {
        this.output = output;
        log ??= words => Trace.TraceError(words);
        Ended = Task.Run(async () =>
        {
            try
            {
                await foreach (var line in lines)
                {
                    try { Take(line, incoming); }
                    catch (Exception e) { log($"line peer: a message it could not act on was passed over ({e.GetType().Name}: {e.Message})"); }
                }
            }
            catch
            {
                Close("the process's output could not be read");
                throw;
            }
            try { await end.WaitAsync(ExitGrace, clock); }
            catch (Exception e) when (e is TimeoutException || end.IsCompleted) { }   // past its grace, or an end that failed: said below, thrown by Ended
            Close(end.IsCompletedSuccessfully ? $"the process exited with code {end.Result}" : "the process ended its output and runs on");
            return await end;
        });
    }

    void Close(string why)
    {
        closed = why;
        foreach (var reply in pending.Values) reply.TrySetException(new PeerError(why, fromExit: true));
    }

    void Take(string line, Action<string, JsonObject> incoming)
    {
        if (Parse(line) is not { } message) return;
        if (Text(message["method"]) is { } method) incoming(method, message);
        else if (message["id"] is JsonValue id && id.TryGetValue<long>(out var key) && pending.TryRemove(key, out var reply))
        {
            if (message["error"] is JsonObject error)
                reply.TrySetException(new PeerError(Text(error["message"]) ?? "the peer answered with an error", code: error["code"] is JsonValue c && c.TryGetValue<long>(out var n) ? n : null));
            else reply.TrySetResult(message["result"]);
        }
    }

    /// <summary>The process's exit code, once every line it wrote has been read and it exited; faulted where its output could not be read (a line past its bound).</summary>
    public Task<int> Ended { get; }

    /// <summary>The reply's result; a reply with an error, or the end of the output, throws <see cref="PeerError"/>; the caller's cancellation ends the wait.</summary>
    public async Task<JsonNode?> RequestAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref next);
        var reply = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = reply;
        try
        {
            await SendAsync(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters }, ct);
            if (closed is { } why) reply.TrySetException(new PeerError(why, fromExit: true));
            return await reply.Task.WaitAsync(ct);
        }
        finally { pending.TryRemove(id, out _); }
    }

    /// <summary>One message as one line; an IOException where the other side no longer reads. The writes go out one at a time in the order asked, each awaited
    /// without a thread; the caller's cancellation ends its wait, never a write begun, which the next write waits for.</summary>
    public async Task SendAsync(JsonObject message, CancellationToken ct)
    {
        message["jsonrpc"] = "2.0";
        var line = message.ToJsonString();
        await writing.WaitAsync(ct);
        var write = Write(line);
        _ = write.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);   // a write its caller stopped waiting for is still observed
        await write.WaitAsync(ct);
    }

    async Task Write(string line)
    {
        try { await output.WriteLineAsync(line); }
        finally { writing.Release(); }
    }

    public static JsonObject? Parse(string line)
    {
        try { return JsonNode.Parse(line) as JsonObject; }
        catch (JsonException) { return null; }
    }

    public static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
