using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using static Daoris.Drivers.Json;

namespace Daoris.Drivers;

/// <summary>Gemini CLI 0.72.1's ACP, where it differs from the shared shape (read from its source: `acpRpcDispatcher.ts`, `acpSessionManager.ts`, `acpSession.ts`, `acpUtils.ts`). Its key comes
/// in `authenticate` with `_meta["api-key"]`; its open names the model in `models.currentModelId` and offers no config option; its usage is snake_case, with the cached tokens inside
/// the input and no total; a retry's first chunk says `_meta.reset`; and an ask names no tool, only its kind, title and places (an MCP call its server and tool in `_meta["gemini-cli"].mcp`).</summary>
sealed class GeminiDialect : AcpDialect
{
    public static readonly GeminiDialect Instance = new();

    public override JsonObject? Authenticate(string? key) =>
        key is null ? null : new JsonObject { ["methodId"] = "gemini-api-key", ["_meta"] = new JsonObject { ["api-key"] = key } };

    public override string? OpenedModel(JsonNode? opened) => Str(opened?["models"]?["currentModelId"]);

    static long N(JsonNode? node) => (long)(Number(node) ?? 0);

    static IEnumerable<JsonObject> ByModel(JsonNode? prompted) =>
        (prompted?["_meta"]?["quota"]?["model_usage"] as JsonArray)?.OfType<JsonObject>().Where(m => Str(m["model"]) is not null) ?? [];

    // The turn's input counts its cached tokens, said apart here; its thinking is output. By model: what it names, input and output.
    public override (Tokens Turn, IReadOnlyDictionary<string, Tokens> ByModel)? TurnUsage(JsonNode? prompted)
    {
        if (prompted?["usage"] is not JsonObject usage) return null;
        var cached = N(usage["cachedReadTokens"]);
        var byModel = ByModel(prompted).GroupBy(m => Str(m["model"])!).ToDictionary(g => g.Key,
            g => g.Aggregate(new Tokens(0, 0, 0), (sum, m) => sum.Plus(new Tokens(N(m["token_count"]?["input_tokens"]), 0, N(m["token_count"]?["output_tokens"])))));
        return (new Tokens(Math.Max(0, N(usage["inputTokens"]) - cached), cached, N(usage["outputTokens"]) + N(usage["thoughtTokens"])), byModel);
    }

    // The model that ran is the one that used the most (a router or a fallback may have run another than the one asked).
    public override string? ModelThatRan(JsonNode? prompted) =>
        ByModel(prompted).MaxBy(m => N(m["token_count"]?["input_tokens"]) + N(m["token_count"]?["output_tokens"])) is { } main ? Str(main["model"]) : null;

    public override bool Resets(JsonObject update) => update["_meta"]?["reset"] is JsonValue reset && reset.TryGetValue<bool>(out var yes) && yes;

    // Kinds that only read: the only acts a read-only run allows.
    static readonly string[] Reads = ["read", "search", "think"];

    /// <summary>The act a nameless ask is, as the gate reads one: a read or a search is `Read` of its places, an edit, a delete or a move `Edit` of them, a call of an MCP server
    /// `mcp__server__tool`, any other its kind with its title and places. Answered here by the run's mode where the mode decides it: Full allows it once, Read allows a read alone.</summary>
    public override (PermissionAsk Ask, PermissionVerdict? Answer)? Lowered(JsonObject? call, RunMode mode)
    {
        var kind = Str(call?["kind"]) ?? "other";
        var title = Str(call?["title"]) ?? "";
        var places = (call?["locations"] as JsonArray)?.Select(l => Str(l?["path"])).OfType<string>().ToList() ?? [];
        var mcp = call?["_meta"]?["gemini-cli"]?["mcp"];
        var (tool, detail) = mcp is not null ? ($"mcp__{Str(mcp["server_name"])}__{Str(mcp["tool_name"])}", new JsonObject { ["title"] = title })
            : kind switch
            {
                // Lowered to one path only where there is one place: an ask over several (a move's two ends) keeps them all, so an allow for one cannot cover the rest.
                "read" or "search" when places.Count <= 1 => ("Read", Place(places)),
                "edit" or "delete" or "move" when places.Count <= 1 => ("Edit", Place(places)),
                // A shell call's title is its command, as Gemini wrote it (`ShellToolInvocation.getDisplayTitle` returns `params.command`; `acpSession.ts` titles the ask with it), run
                // by PowerShell on Windows and bash elsewhere (`shell-utils.ts`): the gate reads it as that shell's command, so a `run:` rule matches it.
                "execute" => (OperatingSystem.IsWindows() ? "PowerShell" : "Bash", new JsonObject { ["command"] = title }),
                _ => (kind, new JsonObject { ["title"] = title, ["locations"] = new JsonArray([.. places.Select(p => (JsonNode)p)]) }),
            };
        var ask = new PermissionAsk(tool, detail.ToJsonString(), title);
        return (ask, mode switch
        {
            RunMode.Full => PermissionVerdict.AllowOnce,
            RunMode.Read => mcp is null && Reads.Contains(kind) ? PermissionVerdict.AllowOnce : PermissionVerdict.Deny("a read-only run only reads"),
            _ => null,
        });
    }

    static JsonObject Place(IReadOnlyList<string> places) => new() { ["file_path"] = places.FirstOrDefault() ?? "" };
}

/// <summary>Whether Google takes a key for a model, by one request of Daoris's own before any agent starts: `generateContent` of one output token, the key in `x-goog-api-key`
/// (never in the address, and a redirect is never followed). A free key's refusal of a model past its tier arrives as a 429 like any rate limit, so the body says which: `limit: 0` is
/// the tier; another 429 a rate limit now; 401 and 403 the key; 404 the model. A 400 is read by its body: the key (`API_KEY_INVALID`, "API key not valid"), a region Google does not
/// serve ("location is not supported"), else a bad request, which says nothing of the key. An accepted check spends that one token and the key is taken; anything else, or no answer in
/// time, is no reading.</summary>
static class GeminiKeyCheck
{
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };

    public static async Task<(KeyRead Read, SignInWhy? Why)> ReadAsync(string api, string model, string key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{api.TrimEnd('/')}/v1beta/models/{Uri.EscapeDataString(model)}:generateContent")
        {
            Content = new StringContent("""{"contents":[{"parts":[{"text":"ok"}]}],"generationConfig":{"maxOutputTokens":1}}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-goog-api-key", key);
        try
        {
            using var response = await Client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            bool Says(string words) => body.Contains(words, StringComparison.OrdinalIgnoreCase);
            if (response.IsSuccessStatusCode) return (KeyRead.Taken, null);
            SignInWhy? why = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => SignInWhy.KeyRefused,
                HttpStatusCode.BadRequest => Says("API_KEY_INVALID") || Says("API key not valid") ? SignInWhy.KeyRefused : Says("location is not supported") ? SignInWhy.RegionRefused : null,
                HttpStatusCode.NotFound => SignInWhy.ModelUnknown,
                HttpStatusCode.TooManyRequests => Says("limit: 0") ? SignInWhy.ModelOutOfTier : SignInWhy.KeyLimited,
                _ => null,
            };
            return (why is null ? KeyRead.Unread : KeyRead.Refused, why);
        }
        catch (Exception e) when ((e is HttpRequestException or TaskCanceledException or InvalidOperationException) && !ct.IsCancellationRequested) { return (KeyRead.Unread, null); }
    }
}
