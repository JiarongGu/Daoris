using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Grok;

static class Login
{
    public static async Task<AccountReport> ReadAsync(AccountProcess process, bool login, Action<SignInPrompt> show, CancellationToken ct)
    {
        if (login) await SignIn.ViaLink(process, ["grok", "login", "--device-auth"], show, ct).ConfigureAwait(false);
        return process.Identified(await process.ProtocolAsync<AccountReport>(["grok", "agent", "--no-leader", "stdio"], Inspect, ct).ConfigureAwait(false));
    }

    internal static async Task<AccountReport> Inspect(TextReader input, TextWriter output, CancellationToken ct)
    {
        async Task<JsonElement> Request(int id, string method, object parameters)
        {
            var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters });
            await output.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
            while (await input.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
            {
                var frame = JsonElement.Parse(line);
                if (frame.TryGetProperty("id", out var key) && key.ValueKind == JsonValueKind.Number && key.GetInt32() == id)
                    return frame;
            }
            throw new EndOfStreamException();
        }

        var hello = (await Request(1, "initialize", new { protocolVersion = 1, clientCapabilities = new { } }).ConfigureAwait(false)).GetProperty("result");
        if (!hello.GetProperty("authMethods").EnumerateArray().Any(m => m.GetProperty("id").GetString() == "cached_token"))
            return new(AccountPhase.SignedOut);
        var auth = await Request(2, "authenticate", new { methodId = "cached_token" }).ConfigureAwait(false);
        if (auth.TryGetProperty("error", out var error))
        {
            if (error.Field("code") is { ValueKind: JsonValueKind.Number } code && code.GetInt32() == -32000)
                return new(AccountPhase.SignedOut);
            throw new IOException();
        }
        var metadata = auth.GetProperty("result").GetProperty("_meta");
        var identity = metadata.TryGetProperty("email", out var email) ? email.GetString() : null;
        var models = hello.GetProperty("_meta").GetProperty("modelState").GetProperty("availableModels");
        return new(AccountPhase.SignedIn, identity, [.. models.EnumerateArray().Select(m => m.GetProperty("modelId").GetString()!)]);
    }
}
