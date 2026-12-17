using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

sealed class Login(TimeProvider clock)
{
    public async Task<AccountReport> ReadAsync(AccountProcess process, bool login, Action<SignInPrompt> show, CancellationToken ct)
    {
        if (login) await process.RunAsync(["claude", "auth", "login"], async (streams, exit, until) =>
        {
            async Task Follow(Stream stream)
            {
                using var reader = new StreamReader(stream, leaveOpen: true);
                while (await reader.ReadLineAsync(until).ConfigureAwait(false) is { } line)
                {
                    var link = Regex.Match(line, @"https://[^\s\x1b]+");
                    if (link.Success) show(new(link.Value));
                }
            }
            await Task.WhenAll(Follow(streams.Output), Follow(streams.Error)).ConfigureAwait(false);
            if (await exit().ConfigureAwait(false) != 0) throw new IOException();
            process.Authenticated();
            return true;
        }, ct).ConfigureAwait(false);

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

        // The SDK initialize exchange advertises model values before any user input.
        var models = await process.ProtocolAsync<string[]?>(["claude", "-p", "--verbose", "--input-format", "stream-json",
            "--output-format", "stream-json", "--setting-sources", "", "--strict-mcp-config", "--disable-slash-commands"],
            async (reader, writer, until) =>
            {
                var id = Guid.NewGuid().ToString();
                await writer.WriteLineAsync(Codec.Initialize(id).AsMemory(), until).ConfigureAwait(false);
                while (await reader.ReadLineAsync(until).ConfigureAwait(false) is { } line)
                {
                    var reply = JsonElement.Parse(line).Field("response");
                    if (reply.Optional("request_id") != id) continue;
                    var list = reply.Field("response").Field("models");
                    return list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray().Select(m => m.Name("value"))] : null;
                }
                return null;
            }, ct).ConfigureAwait(false);
        return signed with { Models = models ?? throw new IOException() };
    }
}
