using System.Text.Json.Nodes;
using static Daoris.Agents.Json;

namespace Daoris.Agents;

/// <summary>What Codex's `app-server` frames mean to a run, read from the schema `codex app-server generate-json-schema --experimental` prints and the recorded turn
/// (`Recordings/codex-app-server-0.172.0.jsonl`): the sandbox and approvals a mode means, the names an ask goes by and the decision that answers it, the kind a typed error is, the
/// reset a snapshot gives, and the tokens a breakdown holds. A shape a newer CLI changes is read as absent, never thrown.</summary>
internal static class CodexShapes
{
    /// <summary>What a run's mode is on the wire: the id it reports (Codex's own), the thread's sandbox, when it asks, and who reviews what it asks (`user`, or Codex's own `auto_review`).</summary>
    public sealed record Policy(string Id, string Sandbox, string Approval, string Reviewer);

    /// <summary>Ask: read-only, asking on request (proved by the recorded turn: a write is a command asked about). Read: read-only and never asking, so nothing reaches the gate. Full: full access,
    /// no asks. Own: Codex's default, workspace-write with its own review, which asks only about what it finds unsafe.</summary>
    public static Policy PolicyOf(RunMode mode) => mode switch
    {
        RunMode.Ask => new(CodexAdapter.ReadMode, "read-only", "on-request", "user"),
        RunMode.Read => new(CodexAdapter.ReadMode, "read-only", "never", "user"),
        RunMode.Full => new(CodexAdapter.FullMode, "danger-full-access", "never", "user"),
        _ => new(CodexAdapter.ReviewMode, "workspace-write", "on-request", "auto_review"),
    };

    /// <summary>The server requests that ask about an act, v2 and the v1 two an older flow still sends.</summary>
    public static bool IsApproval(string method) => method is "item/commandExecution/requestApproval" or "item/fileChange/requestApproval" or "item/permissions/requestApproval"
        or "execCommandApproval" or "applyPatchApproval";

    /// <summary>An ask, named as ACP's are (`Bash` for a command, `Edit` for a change of files), with the act as its detail; `Permissions` where the agent asks for more than its sandbox gives. An ask of
    /// another thread (a helper's) names it as its opener, for tracing only.</summary>
    public static PermissionAsk Ask(string method, JsonObject p, string thread)
    {
        var (tool, detail) = method switch
        {
            "item/commandExecution/requestApproval" => ("Bash", new JsonObject { ["command"] = Str(p["command"]) }),
            "execCommandApproval" => ("Bash", new JsonObject { ["command"] = string.Join(' ', (p["command"] as JsonArray)?.Select(Str).OfType<string>() ?? []) }),
            "item/permissions/requestApproval" => ("Permissions", new JsonObject { ["permissions"] = p["permissions"]?.DeepClone() }),
            "applyPatchApproval" => ("Edit", new JsonObject { ["files"] = new JsonArray([.. (p["fileChanges"] as JsonObject)?.Select(f => (JsonNode)JsonValue.Create(f.Key)!) ?? []]) }),
            _ => ("Edit", new JsonObject { ["grantRoot"] = Str(p["grantRoot"]) }),
        };
        var from = Str(p["threadId"]) ?? Str(p["conversationId"]);
        return new PermissionAsk(tool, detail.ToJsonString(), Str(p["reason"]) ?? "", from is not null && from != thread ? from : null);
    }

    /// <summary>The answer to an ask, in the decision values of its own method: an allow is once (`accept`, `approved`, the permissions for the turn), never for the session; a deny declines,
    /// with the gate's reason where the method carries one.</summary>
    public static JsonObject Decision(string method, PermissionVerdict verdict, JsonObject p)
    {
        var allow = verdict.Kind == VerdictKind.AllowOnce;
        return method switch
        {
            "item/permissions/requestApproval" => new JsonObject { ["permissions"] = allow ? p["permissions"]?.DeepClone() : new JsonObject(), ["scope"] = "turn" },
            "execCommandApproval" or "applyPatchApproval" => new JsonObject
            {
                ["decision"] = allow ? "approved" : new JsonObject { ["denied"] = new JsonObject { ["rejection"] = verdict.Reason ?? "denied" } },
            },
            _ => new JsonObject { ["decision"] = allow ? "accept" : "decline" },
        };
    }

    /// <summary>The kind of end an error is, from its `codexErrorInfo` (a bare name, or a single-key object across versions, with the HTTP status in it): a usage or spend limit, a sign-out (`unauthorized`,
    /// or a 401 on a connection), an overload or a lost connection, or none of these. A snapshot that says a limit was reached makes any other error a limit.</summary>
    public static Failure Failed(JsonNode? error, JsonNode? limits, string words, DateTimeOffset now)
    {
        var info = error?["codexErrorInfo"];
        var (name, status) = Str(info) is { } bare ? (bare, null) : (info as JsonObject)?.FirstOrDefault() is { Key: { } key } one ? (key, Number(one.Value?["httpStatusCode"])) : ("", null);
        var reached = Str(limits?["rateLimitReachedType"]) is not null;
        if (name == "unauthorized" || (status == 401 && (name.StartsWith("http", StringComparison.Ordinal) || name.StartsWith("response", StringComparison.Ordinal))))
            return new(EndKind.Access, null, null, words);
        if (name is "usageLimitExceeded" or "sessionBudgetExceeded" or "apiKeySpendLimitExceeded" or "projectSpendLimitExceeded" or "organizationSpendLimitExceeded" || reached)
            return new(EndKind.Limit, null, ResetOf(limits) ?? ResetClause.LiftsAt(null, now), words);
        if (name is "serverOverloaded" or "rateLimitExceeded" or "internalServerError" or "flexUnavailable" or "policyCapacityUnavailable" or "httpConnectionFailed"
            or "responseStreamConnectionFailed" or "responseStreamDisconnected" or "responseTooManyFailedAttempts")
            return new(EndKind.Transient, null, null, words);
        return new(EndKind.Fatal, null, null, words);
    }

    /// <summary>When the limit that was reached lifts: the latest reset among the snapshot's windows that are used up; none where no window is.</summary>
    public static DateTimeOffset? ResetOf(JsonNode? limits) =>
        new[] { limits?["primary"], limits?["secondary"] }.Where(w => Number(w?["usedPercent"]) >= 100 && Number(w?["resetsAt"]) is not null)
            .Select(w => DateTimeOffset.FromUnixTimeSeconds((long)Number(w!["resetsAt"])!.Value)).DefaultIfEmpty().Max() is var latest && latest != default ? latest : null;

    /// <summary>Tokens in the run's one shape from a breakdown: Codex's input includes what it read from the cache, so new input is the rest (what was written to the cache included).</summary>
    public static Tokens TokensOf(JsonNode? breakdown)
    {
        static long N(JsonNode? node) => (long)(Number(node) ?? 0);
        return new(N(breakdown?["inputTokens"]) - N(breakdown?["cachedInputTokens"]) + N(breakdown?["cacheWriteInputTokens"]), N(breakdown?["cachedInputTokens"]), N(breakdown?["outputTokens"]));
    }
}
