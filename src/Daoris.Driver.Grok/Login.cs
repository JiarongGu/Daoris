using System.Text.Json;
using Daoris.Driver.Acp;
using Daoris.Runtime;

namespace Daoris.Driver.Grok;

static class Login
{
    static readonly GrokDialect Dialect = new();

    public static async Task<AccountReport> ReadAsync(AccountProcess process, bool login, Action<SignInPrompt> show, CancellationToken ct)
    {
        if (login) await SignIn.ViaLink(process, ["grok", "login", "--device-auth"], show, ct).ConfigureAwait(false);
        return process.Identified(await process.ProtocolAsync(["grok", "agent", "--no-leader", "stdio"],
            (input, output, until) => Inspect(input, output, until, process), ct).ConfigureAwait(false));
    }

    internal static async Task<AccountReport> Inspect(TextReader input, TextWriter output, CancellationToken ct, AccountProcess? process = null)
    {
        var acp = new AcpExchange(input, output);
        var hello = (await acp.AskAsync("initialize", new { protocolVersion = 1, clientCapabilities = new { } }, ct).ConfigureAwait(false)).GetProperty("result");
        if (!hello.GetProperty("authMethods").EnumerateArray().Any(m => m.GetProperty("id").GetString() == "cached_token"))
            return new(AccountPhase.SignedOut);
        var auth = await acp.AskAsync("authenticate", new { methodId = "cached_token" }, ct).ConfigureAwait(false);
        if (AcpExchange.NeedsSignIn(auth)) return new(AccountPhase.SignedOut);
        if (auth.Has("error")) throw new IOException();
        var metadata = auth.GetProperty("result").GetProperty("_meta");
        var identity = metadata.TryGetProperty("email", out var email) ? email.GetString() : null;
        var signed = Listed(new(AccountPhase.SignedIn, identity), hello.Field("_meta").Field("modelState"));
        process?.Identified(signed);
        if (process?.StatusOnly == true) return signed;
        // What Grok greets with need not be what this account has (note 190).
        var list = await acp.AskAsync("_x.ai/models/list", new { }, ct).ConfigureAwait(false);
        return Listed(signed, list.Field("result").Field("result"));
    }

    static AccountReport Listed(AccountReport report, JsonElement state) =>
        AcpOptions.Listed(state, Dialect) is { Length: > 0 } models ? report with { Catalog = models } : report;
}
