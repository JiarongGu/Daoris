using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Daoris.Host;

/// <summary>One press as the pipe carries it: one JSON line. `At` is milliseconds since the epoch; `Mac` is the lower-case hex HMAC-SHA256,
/// under the owner's key, of the JSON array [verb, args, at].</summary>
sealed record PressLine(string Verb, string[] Args, long At, string Mac);

/// <summary>The answer: one JSON line.</summary>
sealed record Reply(bool Ok, string Text);

static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Mac(byte[] key, string verb, string[] args, long at) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new object[] { verb, args, at }))));

    static PressLine Stamp(byte[] key, string verb, string[] args)
    {
        var at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new PressLine(verb, args, at, Mac(key, verb, args, at));
    }

    /// <summary>The press, sent to the host serving this home; its answer.</summary>
    public static async Task<Reply> SendAsync(Home home, string verb, string[] args, CancellationToken ct)
    {
        var press = Stamp(home.ReadKey(), verb, args);
        await using var client = new NamedPipeClientStream(".", home.Pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connect.CancelAfter(TimeSpan.FromSeconds(10));
        try { await client.ConnectAsync(connect.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new Refusal("no host is serving this home"); }
        await client.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(press, Json) + "\n"), ct);
        await client.FlushAsync(ct);
        var line = await new StreamReader(client, Encoding.UTF8).ReadLineAsync(ct) ?? throw new Refusal("the host closed without answering");
        return JsonSerializer.Deserialize<Reply>(line, Json)!;
    }
}

/// <summary>Proof of a press: its mac under the owner's key, its time within two minutes of this clock, and a mac not seen among the last
/// thousand.</summary>
sealed class Verifier(byte[] key, TimeProvider? time = null)
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    readonly TimeProvider clock = time ?? TimeProvider.System;
    readonly long started = (time ?? TimeProvider.System).GetUtcNow().ToUnixTimeMilliseconds();
    readonly object gate = new();
    // A mac is kept until the press that made it is stale anyway (its time plus the window), so none still inside its window is forgotten.
    readonly PriorityQueue<string, long> expiries = new();
    readonly HashSet<string> seen = [];

    /// <summary>Null when the press is the owner's; else the words it is refused with.</summary>
    public string? Check(PressLine press)
    {
        var right = Wire.Mac(key, press.Verb, press.Args, press.At);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(right), Encoding.ASCII.GetBytes(press.Mac ?? "")))
            return "refused: the press's mac is wrong";
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        if (Math.Abs(now - press.At) > Window.TotalMilliseconds)
            return "refused: the press is stale (its time is more than two minutes from this host's clock)";
        if (press.At < started) return "refused: the press is stamped before this host started (one captured earlier cannot be replayed)";
        lock (gate)
        {
            while (expiries.TryPeek(out var old, out var until) && until < now) { expiries.Dequeue(); seen.Remove(old); }
            if (!seen.Add(right)) return "refused: a replay of a press already answered (its mac was seen)";
            expiries.Enqueue(right, press.At + (long)Window.TotalMilliseconds);
        }
        return null;
    }
}
