using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Daoris.Lines;

namespace Daoris.Host;

/// <summary>An agent's press: one JSON line, no proof of the owner, because it is not the owner's.</summary>
sealed record AgentPress(string Verb, string[] Args);

/// <summary>The agents' own door: a second pipe, limited to the current user like the owner's, that takes `ask` and `say` for a line and
/// nothing else. It shares no verb, no code path and no channel with the owner's door: what comes through it is the agent's, so an answer, a
/// policy or any other press sent here is refused as not the owner's, and no verb of it closes, approves or lands.</summary>
static class AgentDoor
{
    public const string Verbs = "ask <line> <role> <words>, say <line> <words>";

    /// <summary>The pipe's name: the owner's, apart.</summary>
    public static string PipeOf(Home home) => home.Pipe + "-agents";

    /// <summary>What the door does with one press; the words it is refused with are the reply's.</summary>
    public static async Task<Reply> RunAsync(ILines lines, AgentPress? press, CancellationToken ct)
    {
        try
        {
            return (press?.Verb, press?.Args) switch
            {
                ("ask", [var line, var role, var words]) => new(true, await lines.AskAsync(new LineId(line), role, words, ct)),
                ("say", [var line, var words]) => new(true, await lines.SayToSupervisorAsync(new LineId(line), words, ct) ? "told" : "nobody supervises the build role"),
                _ => new(false, $"refused: not the owner's door: this door takes only {Verbs}; an answer, a policy or any other press is the owner's"),
            };
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return new(false, "refused: " + e.Message); }
    }

    public static async Task ListenAsync(string name, ILines lines, HostLog log, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var server = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(ct);
                _ = Task.Run(() => AnswerAsync(server, lines, log, ct), CancellationToken.None);
            }
        }
        catch (OperationCanceledException) { }
    }

    static async Task AnswerAsync(NamedPipeServerStream pipe, ILines lines, HostLog log, CancellationToken ct)
    {
        await using var _ = pipe;
        Reply reply;
        try
        {
            using var read = CancellationTokenSource.CreateLinkedTokenSource(ct);
            read.CancelAfter(TimeSpan.FromSeconds(10));
            var line = await new StreamReader(pipe, Encoding.UTF8, false, 4096, true).ReadLineAsync(read.Token);
            var press = line is null ? null : JsonSerializer.Deserialize<AgentPress>(line, Wire.Json);
            reply = await RunAsync(lines, press, ct);
        }
        catch (Exception e) when (e is JsonException or OperationCanceledException or IOException) { reply = new(false, "refused: the press could not be read: " + e.Message); }
        catch (Exception e)
        {
            log.Write($"agent door: {e}");
            reply = new(false, "the host failed: " + e.Message);
        }
        try
        {
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(reply, Wire.Json) + "\n"), CancellationToken.None);
            await pipe.FlushAsync(CancellationToken.None);
        }
        catch (IOException) { }
    }

    /// <summary>One press to the host serving the home, over the agents' pipe; its reply.</summary>
    public static async Task<Reply> SendAsync(Home home, string verb, string[] args, CancellationToken ct)
    {
        await using var client = new NamedPipeClientStream(".", PipeOf(home), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connect.CancelAfter(TimeSpan.FromSeconds(10));
        try { await client.ConnectAsync(connect.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(false, "no host is serving this home"); }
        await client.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new AgentPress(verb, args), Wire.Json) + "\n"), ct);
        await client.FlushAsync(ct);
        var line = await new StreamReader(client, Encoding.UTF8).ReadLineAsync(ct);
        return line is null ? new(false, "the host closed without answering") : JsonSerializer.Deserialize<Reply>(line, Wire.Json)!;
    }
}
