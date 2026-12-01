using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Host.Tests;

/// <summary>The window as a test sees it: a named pipe of the stand-in shell, which relays each line to the host's seat and each line the host
/// writes back, as the shell relays its page. Every message the host sent is kept, in order.</summary>
sealed class Window : IDisposable
{
    readonly NamedPipeClientStream pipe;
    readonly StreamWriter writer;
    readonly List<JsonObject> received = [];
    TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int n;

    Window(NamedPipeClientStream pipe)
    {
        this.pipe = pipe;
        writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        _ = Task.Run(async () =>
        {
            try
            {
                var reader = new StreamReader(pipe, Encoding.UTF8);
                while (await reader.ReadLineAsync() is { } line)
                {
                    TaskCompletionSource done;
                    lock (received)
                    {
                        received.Add(JsonNode.Parse(line)!.AsObject());
                        done = arrived;
                        arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    }
                    done.SetResult();
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        });
    }

    public static async Task<Window> ConnectAsync(string name)
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await pipe.ConnectAsync(stop.Token);
        return new Window(pipe);
    }

    /// <summary>The messages the host has sent, oldest first.</summary>
    public IReadOnlyList<JsonObject> Received { get { lock (received) return [.. received]; } }

    public Task SendAsync(object message) => writer.WriteLineAsync(JsonSerializer.Serialize(message));

    /// <summary>The first message after the first `from` ones that the test accepts; a wait that never ends fails with what arrived.</summary>
    public async Task<JsonObject> WaitAsync(string what, Func<JsonObject, bool> accept, int from = 0)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try
        {
            while (true)
            {
                Task next;
                lock (received) next = arrived.Task;   // taken before the look, so a message that arrives during it is not missed
                if (Received.Skip(from).FirstOrDefault(accept) is { } found) return found;
                await next.WaitAsync(stop.Token);
            }
        }
        catch (OperationCanceledException) { }
        throw new TimeoutException("the window never saw: " + what + "; it saw: " + string.Join("\n", Received.Select(m => m.ToJsonString())));
    }

    /// <summary>`open` a place; the snapshot the host sends for it.</summary>
    public async Task<JsonObject> OpenAsync(string place = "home")
    {
        var from = Received.Count;
        await SendAsync(new { type = "open", place });
        return await WaitAsync("a snapshot of " + place, m => (string?)m["type"] == "snapshot", from);
    }

    /// <summary>A press on a row: its `answer` or `refusal`.</summary>
    public async Task<JsonObject> PressAsync(string row, string verb, long version)
    {
        var id = Interlocked.Increment(ref n);
        await SendAsync(new { type = "press", n = id, row, verb, payload = (object?)null, version });
        return await WaitAsync("the reply to press " + id, m => (int?)m["n"] == id && (string?)m["type"] is "answer" or "refusal");
    }

    /// <summary>A typed press (a verb and its words): its `reply`, `{ ok, text }`.</summary>
    public async Task<JsonObject> VerbAsync(string[] words)
    {
        var id = Interlocked.Increment(ref n);
        await SendAsync(new { type = "verb", n = id, words });
        return await WaitAsync("the reply to verb " + id, m => (int?)m["n"] == id && (string?)m["type"] == "reply");
    }

    public void Dispose() => pipe.Dispose();
}
