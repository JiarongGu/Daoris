using System.Text.Json;

namespace Daoris.Driver.Acp;

/// <summary>One request at a time over a program's ACP lines, outside any run: what a check of an account asks. How a line is written, read and declined
/// stands here for the session too, so that a check and a run meet a program alike.</summary>
public sealed class AcpExchange(TextReader input, TextWriter output)
{
    /// <summary>The code of a request that needs a sign-in first.</summary>
    public const int SignInRequired = -32000;

    /// <summary>What a program is greeted with. It is offered no files and no terminal of this side.</summary>
    internal static readonly object Hello = new
    {
        protocolVersion = 1, clientCapabilities = new { fs = new { readTextFile = false, writeTextFile = false }, terminal = false },
    };

    int last;

    /// <summary>The whole reply. What the program tells meanwhile is passed over, and what it asks is declined: it can wait for that before it replies.</summary>
    public async Task<JsonElement> AskAsync(string method, object parameters, CancellationToken ct)
    {
        var id = ++last;
        await output.WriteLineAsync(Request(id, method, parameters).AsMemory(), ct).ConfigureAwait(false);
        while (await input.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            var frame = Frame(line) ?? default;
            if (frame.Said("method") is not { } asked)
            {
                if (frame.Field("id") is { ValueKind: JsonValueKind.Number } to && to.TryGetInt32(out var number) && number == id) return frame;
            }
            else if (frame.Has("id")) await output.WriteLineAsync(Declined(frame.GetProperty("id"), asked).AsMemory(), ct).ConfigureAwait(false);
        }
        throw new EndOfStreamException();
    }

    internal static string Request(long id, string method, object @params) => JsonSerializer.Serialize(JsonRpc.Request(id, method, @params));

    /// <summary>A line of the program, none where it is no message. A program can print there what it has to say as it starts.</summary>
    internal static JsonElement? Frame(string line)
    {
        try { return JsonElement.Parse(line); }
        catch (JsonException) { return null; }
    }

    internal static bool Speaks(JsonElement hello) => hello.ReadCount("protocolVersion") == 1;

    /// <summary>The answer to a request nobody here takes: leave is cancelled, and anything else was never offered.</summary>
    internal static string Declined(JsonElement id, string method) => method == Leave ? Chosen(id, null)
        : JsonSerializer.Serialize(JsonRpc.Error(id, JsonRpc.UnknownMethod, $"{method} is not offered"));

    internal const string Leave = "session/request_permission";
    internal static string Chosen(JsonElement id, string? option)
    {
        object outcome = option is null ? new { outcome = "cancelled" } : new { outcome = "selected", optionId = option };
        return JsonSerializer.Serialize(JsonRpc.Result(id, new { outcome }));
    }

    public static bool NeedsSignIn(JsonElement reply) => Failed(reply, SignInRequired);
    internal static bool Failed(JsonElement reply, int with) =>
        reply.Field("error").Field("code") is { ValueKind: JsonValueKind.Number } code && code.TryGetInt32(out var number) && number == with;
}
