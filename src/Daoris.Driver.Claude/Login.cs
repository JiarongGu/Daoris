using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

sealed class Login(TimeProvider clock)
{
    public async Task<AccountReport> ReadAsync(AccountProcess process, bool login, Action<SignInPrompt> show, CancellationToken ct)
    {
        if (login) await SignIn.ViaLink(process, ["claude", "auth", "login"], show, ct, browser: true, paste: true).ConfigureAwait(false);

        var status = await process.RunAsync(["claude", "auth", "status"], async (streams, exit, until) =>
        {
            using var reader = new StreamReader(streams.Output, leaveOpen: true);
            var error = streams.Error.CopyToAsync(Stream.Null, until);
            var data = await reader.ReadToEndAsync(until).ConfigureAwait(false);
            await error.ConfigureAwait(false);
            var code = await exit().ConfigureAwait(false);
            var reply = JsonElement.Parse(data);
            if (code != (reply.GetProperty("loggedIn").GetBoolean() ? 0 : 1)) throw new IOException();
            return reply;
        }, ct).ConfigureAwait(false);
        DateTimeOffset? expires = status.Field("loginExpiresAt") switch
        {
            { ValueKind: JsonValueKind.String } time when time.TryGetDateTimeOffset(out var end) => end,
            { ValueKind: JsonValueKind.Number } time => DateTimeOffset.FromUnixTimeMilliseconds(time.GetInt64()),
            _ => null,
        };
        var identity = status.Optional("email") ?? status.Optional("authMethod");
        if (!status.Flag("loggedIn")) return process.Identified(new(AccountPhase.SignedOut));
        var signed = process.Identified(new(AccountPhase.SignedIn, identity, Expires: expires));
        if (process.StatusOnly || expires <= clock.GetUtcNow()) return signed;

        // The SDK initialize exchange advertises the models before any user input, and the settings are the program's own to read. Neither calls a model.
        var models = await process.ProtocolAsync(["claude", "-p", "--verbose", "--input-format", "stream-json",
            "--output-format", "stream-json", "--setting-sources", "", "--strict-mcp-config", "--disable-slash-commands"],
            async (reader, writer, until) =>
            {
                async Task<JsonElement> Ask(Func<string, string> question)
                {
                    var id = Guid.NewGuid().ToString();
                    await writer.WriteLineAsync(question(id).AsMemory(), until).ConfigureAwait(false);
                    while (await reader.ReadLineAsync(until).ConfigureAwait(false) is { } line)
                        if (JsonElement.Parse(line).Field("response") is var reply && reply.Optional("request_id") == id) return reply.Field("response");
                    return default;
                }

                var listed = (await Ask(Codec.Initialize).ConfigureAwait(false)).Field("models");
                Tier? inForce = null;
                // What is in force refines the listing. A program that ends or stumbles here has listed its models all the same.
                JsonElement summary = default;
                try
                {
                    inForce = Codec.InForce(await Ask(Codec.Settings).ConfigureAwait(false));
                    if (inForce is not null) summary = await Ask(Codec.Context).ConfigureAwait(false);
                }
                catch (Exception e) when (e is IOException or JsonException or InvalidOperationException) { }
                return Catalogue.Read(listed, inForce, summary);
            }, ct).ConfigureAwait(false);
        return signed with { Catalog = models ?? throw new IOException() };
    }
}
