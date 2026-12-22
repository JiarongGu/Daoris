using System.IO.Pipes;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Grok;

// Grok starts each MCP server as a stdio child. Keep the doors and the session in the parent.
sealed class GrokDoors(RunStart start, Action<string> close)
{
    int turn, number;
    Pending? pending;
    sealed record Pending(ActId Id, TaskCompletionSource<object> Reply);

    public static async Task Main(string[] args)
    {
        using var pipe = new NamedPipeClientStream(".", args.Single(), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000);
        var send = Console.OpenStandardInput().CopyToAsync(pipe);
        var receive = pipe.CopyToAsync(Console.OpenStandardOutput());
        await await Task.WhenAny(send, receive);
    }

    public void Turn(int current) => Volatile.Write(ref turn, current);

    public void Result(ActId id, ActEnd end, string text)
    {
        if (Volatile.Read(ref pending) is { } call && call.Id == id)
            call.Reply.TrySetResult(Mcp.Result(end, text));
    }

    public void End(int? number)
    {
        if (Volatile.Read(ref pending) is { } call && (number is null || call.Id.Turn == number))
            Result(call.Id, ActEnd.Refused, "turn ended");
    }

    public Task Completion { get; private set; } = Task.CompletedTask;

    // The server is ready at _x.ai/mcp/server_status (name daoris, status ready).
    // Grok calls it through use_tool with rawInput.tool_name = daoris__<door>.
    public object[] Start(CancellationToken stop, Func<ActId, string, string, Task> propose)
    {
        if (start.Doors.IsEmpty) return [];
        var name = $"daoris-{Guid.NewGuid():N}";
        var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        Completion = Serve(pipe, propose, stop);
        return [new { name = "daoris", command = "dotnet", args = new[] { typeof(GrokDoors).Assembly.Location, name }, env = Array.Empty<object>() }];
    }

    async Task Serve(NamedPipeServerStream pipe, Func<ActId, string, string, Task> propose, CancellationToken stop)
    {
        using (pipe)
        try
        {
            await pipe.WaitForConnectionAsync(stop);
            using var input = new StreamReader(pipe);
            using var output = new StreamWriter(pipe) { AutoFlush = true };
            while (await input.ReadLineAsync(stop) is { } line)
            {
                var call = JsonElement.Parse(line);
                if (!call.TryGetProperty("id", out var id)) continue;
                var method = call.GetProperty("method").GetString();
                object? result = method switch
                {
                    "initialize" => Mcp.Initialize(),
                    "ping" => new { },
                    "tools/list" => Mcp.List(start.Doors),
                    "tools/call" => await Call(call.GetProperty("params"), propose, stop),
                    _ => null
                };
                var answer = result is null
                    ? JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code = -32601, message = "Method not found" } })
                    : JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result });
                await output.WriteLineAsync(answer.AsMemory(), stop);
            }
            if (!stop.IsCancellationRequested) close("Grok MCP disconnected");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (!stop.IsCancellationRequested) close($"Grok MCP: {e.Message}");
        }
    }

    async Task<object> Call(JsonElement args, Func<ActId, string, string, Task> propose, CancellationToken stop)
    {
        var name = args.GetProperty("name").GetString();
        if (name is null || !start.Doors.TryGetValue(name, out var door))
            return Mcp.Result(ActEnd.Refused, "No such door");
        string body;
        try { body = door.ReadInput(RunDoor.Arguments(args)); }
        catch (JsonException e) { return Mcp.Result(ActEnd.Refused, e.Message); }
        var call = new Pending(new(start.Run, Volatile.Read(ref turn), $"mcp-{++number}"),
            new(TaskCreationOptions.RunContinuationsAsynchronously));
        Volatile.Write(ref pending, call);
        try
        {
            await propose(call.Id, name, body);
            return await call.Reply.Task.WaitAsync(stop);
        }
        finally { Volatile.Write(ref pending, null); }
    }
}
