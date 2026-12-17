using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

/// <summary>One app-server owns a login. Its stdin and group close on cancel,
/// including while initialize or account discovery is outstanding.</summary>
static class Login
{
    public static Task<AccountReport> ReadAsync(AccountProcess process, bool login, Action<SignInPrompt> show, CancellationToken ct) =>
        process.ProtocolAsync<AccountReport>(["codex", "app-server", "--strict-config"], async (reader, writer, until) =>
        {
            var completions = new Dictionary<string, bool>();
            async Task<JsonElement> Next()
            {
                var line = await reader.ReadLineAsync(until).ConfigureAwait(false) ?? throw new EndOfStreamException();
                var frame = JsonElement.Parse(line);
                if (frame.Optional("method") == "account/login/completed" && frame.Field("params") is { } data &&
                    data.Optional("loginId") is { } id) completions[id] = data.Flag("success");
                return frame;
            }

            async Task<JsonElement> Call(string method, object? args = null, bool optional = false)
            {
                var request = method == "initialize" ? Codec.Initialize : Codec.Call(method, args ?? new { });
                await writer.WriteLineAsync(request.AsMemory(), until).ConfigureAwait(false);
                while (true)
                {
                    var frame = await Next().ConfigureAwait(false);
                    if (frame.Field("id") is not { ValueKind: JsonValueKind.String } id || id.GetString() != method) continue;
                    if (optional && frame.Has("error")) return default;
                    return frame.GetProperty("result");
                }
            }

            await Call("initialize").ConfigureAwait(false);
            await writer.WriteLineAsync("""{"method":"initialized"}""".AsMemory(), until).ConfigureAwait(false);
            if (login)
            {
                var start = await Call("account/login/start", new { type = "chatgpt" }).ConfigureAwait(false);
                var id = start.Name("loginId");
                show(new(start.Name("authUrl"), start.Optional("userCode")));
                while (!completions.ContainsKey(id)) await Next().ConfigureAwait(false);
                if (!completions[id]) throw new IOException();
                process.Authenticated();
            }
            var status = await Call("account/read", new { refreshToken = true }).ConfigureAwait(false);
            var account = status.GetProperty("account");
            if (account.ValueKind == JsonValueKind.Null) return process.Identified(new(AccountPhase.SignedOut));
            var identity = account.Optional("email") ?? status.Optional("userId") ?? account.Optional("type");
            var signed = process.Identified(new(AccountPhase.SignedIn, identity));
            if (process.StatusOnly) return signed;
            var models = new List<string>();
            var cursors = new HashSet<string>();
            string? cursor = null;
            do
            {
                var page = await Call("model/list", new { cursor }).ConfigureAwait(false);
                foreach (var item in page.GetProperty("data").EnumerateArray())
                    if (!item.Flag("hidden")) models.Add(item.Optional("model") ?? item.Name("id"));
                cursor = page.Optional("nextCursor");
                if (cursor is not null && !cursors.Add(cursor)) throw new JsonException();
            } while (cursor is not null);
            var limits = await Call("account/rateLimits/read", optional: true).ConfigureAwait(false);
            return signed with
            {
                Models = models,
                Usage = limits.Has("rateLimits") || limits.Has("rateLimitsByLimitId") ? [.. Codec.ReadLimits(limits).Select(q => q.Item3)] : null,
            };
        }, ct);
}
