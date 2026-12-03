using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Daoris.Host;

/// <summary>One press as the seat or the pipe carries it: one JSON line. Who pressed is the channel it came through, never what it says.</summary>
sealed record Press(string Verb, string[] Args);

/// <summary>The answer: one JSON line.</summary>
sealed record WireReply(bool Ok, string Text);

static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The press, sent to the host serving this home; its answer.</summary>
    public static async Task<WireReply> SendAsync(Home home, string verb, string[] args, CancellationToken ct)
    {
        var press = new Press(verb, args);
        await using var client = new NamedPipeClientStream(".", home.Pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connect.CancelAfter(TimeSpan.FromSeconds(10));
        try { await client.ConnectAsync(connect.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new Refusal("no host is serving this home"); }
        await client.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(press, Json) + "\n"), ct);
        await client.FlushAsync(ct);
        var line = await new StreamReader(client, Encoding.UTF8).ReadLineAsync(ct) ?? throw new Refusal("the host closed without answering");
        return JsonSerializer.Deserialize<WireReply>(line, Json)!;
    }
}
